const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const base = process.argv[2];
const username = 'Top10Test';
const password = require('node:crypto').randomUUID();
const authorization = 'MediaBrowser Client="Top10 CI", Device="CI", DeviceId="top10-ci", Version="1.0"';
async function req(path, method='GET', body, token) {
  const headers = {Authorization: authorization + (token ? ', Token=' + JSON.stringify(token) : '')};
  if(body) headers['Content-Type']='application/json';
  const r=await fetch(base+path,{method,headers,body:body?JSON.stringify(body):undefined});
  const text=await r.text();
  assert(r.ok, path+' returned '+r.status+' '+text);
  return text?JSON.parse(text):null;
}
(async()=>{
  await req('/Startup/User');
  await req('/Startup/User','POST',{Name:username,Password:password});
  await req('/Startup/Complete','POST');
  const login=await req('/Users/AuthenticateByName','POST',{Username:username,Pw:password});
  await req('/Library/VirtualFolders?name=Top10%20Movies&collectionType=movies&refreshLibrary=false','POST',{LibraryOptions:{PathInfos:[{Path:'/media'}]}},login.AccessToken);
  const ranking=await req('/Top10/Items','GET',undefined,login.AccessToken);
  assert(Array.isArray(ranking.Items),'Authenticated ranking endpoint returns Items');
  const discover=await req('/Top10/Discover?offsetMinutes=60','GET',undefined,login.AccessToken);
  assert(Array.isArray(discover.Rows)&&Array.isArray(discover.Items)&&typeof discover.Title==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(discover.Date),'Authenticated daily Discover endpoint');
  const forbidden=await fetch(base+'/Top10/Discover');assert([401,403].includes(forbidden.status),'Discover must require authentication');
  const configPath='/Plugins/f605f532-27bf-47b6-899b-5ca54c160a02/Configuration';
  const cfg=await req(configPath,'GET',undefined,login.AccessToken);
  assert.equal(cfg.MovieCount,10);
  assert.equal(cfg.Source,'TMDB');
  await req('/Top10/Settings','POST',{...cfg,AutoRefresh:false},login.AccessToken);
  assert.equal((await req('/Top10/Settings','GET',undefined,login.AccessToken)).AutoRefresh,false);
  await req('/Top10/Status','GET',undefined,login.AccessToken);
  const admin={Authorization:authorization+', Token='+JSON.stringify(login.AccessToken),'Content-Type':'application/json'};
  const missing=await fetch(base+'/Top10/Settings',{method:'POST',headers:admin,body:JSON.stringify({...cfg,Source:'TrendingDay',AutoRefresh:false})});
  assert.equal(missing.status,400,'Trending needs a token');
  for(const source of ['TrendingDay','TrendingWeek','Local','TMDB']){
    const saved=await req('/Top10/Settings','POST',{...cfg,Source:source,AutoRefresh:false,TmdbToken:source==='TrendingDay'?'fixture-token':undefined},login.AccessToken);
    assert.equal(saved.Source,source);assert.equal(saved.HasTmdbToken,true);
    assert(!JSON.stringify(saved).includes('fixture-token'),'Secret not returned by settings endpoint');
    const actual=await req('/Top10/Items','GET',undefined,login.AccessToken);
    assert(Array.isArray(actual.Items));assert(actual.Title.includes(source==='TrendingDay'?'jour':source==='TrendingWeek'?'semaine':source==='Local'?'serveur':'populaires'));
    assert.equal((await req('/Top10/Status','GET',undefined,login.AccessToken)).Source,source);
  }
  await req('/Top10/Settings','POST',{...cfg,AutoRefresh:false,ClearTmdbToken:true},login.AccessToken);
  assert.equal((await req('/Top10/Settings','GET',undefined,login.AccessToken)).HasTmdbToken,false);
  assert(!JSON.stringify(await req(configPath,'GET',undefined,login.AccessToken)).includes('fixture-token'),'Secret not in generic plugin configuration');
  const browser=await chromium.launch({headless:true});
  const page=await browser.newPage();
  page.on('pageerror',err=>console.log('Page error:',err.message));
  try {
    await page.goto(base+'/web/index.html');
    const manual=page.getByRole('button',{name:/manual login|manual sign in/i});
    if(await manual.isVisible().catch(()=>false))await manual.click();
    const pass=page.locator('input[type=password]:visible').first();
    const user=page.locator('input[autocomplete=username]:visible, input[type=text]:visible, input:not([type]):visible').first();
    await user.waitFor({timeout:30000});
    await user.fill(username);
    await pass.fill(password);
    await pass.press('Enter');
    await page.locator('#local-top10-section').waitFor({state:'visible',timeout:45000});
    await page.waitForFunction(()=>window.__localTop10Status?.stage==='rendered',{},{timeout:30000});
    assert.equal(await page.locator('#local-top10-section').count(),1);
    console.log('PASS: authenticated API and visible home Top 10 section',await page.evaluate(()=>window.__localTop10Status));
    // Hold the API response after reload: the section must use session storage first.
    await page.waitForFunction(()=>sessionStorage.getItem('jellyfin-top10-v2')!==null);
    let releaseRanking, intercepted=false;
    const held=new Promise(resolve=>{releaseRanking=resolve;});
    // Delay the response in Playwright, not by removing a live route handler.
    // The one-shot route removes itself and is fulfilled exactly once.
    await page.route('**/Top10/Items',async route=>{
      intercepted=true;
      const response=await route.fetch();
      await held;
      await route.fulfill({response});
    },{times:1});
    try{
      await page.reload();
      await page.locator('#local-top10-section').waitFor({state:'visible',timeout:45000});
      await page.waitForFunction(()=>window.__localTop10Status?.cacheHit==='session-storage'&&window.__localTop10Status?.stage==='rendered',{},{timeout:10000});
      assert.equal(await page.locator('#local-top10-section h2').textContent(),ranking.Title);
      assert.equal(await page.locator('#local-top10-section .sectionTitleContainer-cards').count(),1);
      assert.equal(await page.evaluate(()=>window.__localTop10Status?.apiMs),undefined,'Cached row must render before network response');
      for(let attempt=0;!intercepted&&attempt<100;attempt++)await page.waitForTimeout(100);
      assert(intercepted,'Reload must revalidate the cached ranking');
    }finally{releaseRanking();}
    await page.waitForFunction(()=>Number.isFinite(window.__localTop10Status?.apiMs),{},{timeout:30000});
    console.log('PASS: session cache visible before reload API response; then revalidated');
    await page.goto(base+'/web/index.html#/configurationpage?name=Top10Settings');
    await page.locator('#top10Count').waitFor({state:'visible',timeout:45000});
    await page.waitForFunction(()=>document.querySelector('#top10Count')?.value==='10'&&!document.querySelector('#top10Count')?.disabled,{},{timeout:20000});
    assert.deepEqual(await page.locator('#top10Source option').evaluateAll(nodes=>nodes.map(n=>n.value)),['TMDB','TrendingDay','TrendingWeek','Local']);
    await page.locator('#top10Count').fill('15');
    await page.locator('#top10Title').fill('Test TMDB');
    await page.locator('#top10SettingsForm button[type=submit]').click();
    await page.waitForFunction(()=>document.querySelector('#top10SettingsMessage')?.textContent==='Paramètres enregistrés.',{},{timeout:20000});
    const updated=await req('/Top10/Settings','GET',undefined,login.AccessToken);
    const nativeConfig=await req(configPath,'GET',undefined,login.AccessToken);
    assert.equal(nativeConfig.MovieCount,15);
    assert.equal(updated.MovieCount,15);assert.equal(updated.Title,'Test TMDB');
    const afterSave=await req('/Top10/Items','GET',undefined,login.AccessToken);
    assert.equal(afterSave.Title,'Test TMDB');
    console.log('PASS: persisted configuration and ranking API use new title');
    await page.locator('#top10Refresh').waitFor({state:'visible'});
    await page.waitForFunction(()=>!document.querySelector('#top10Refresh')?.disabled,{},{timeout:45000});
    await page.locator('#top10Refresh').click();
    await page.waitForFunction(()=>document.querySelector('#top10SettingsMessage')?.textContent==='Actualisation demandée.',{},{timeout:20000});
    await page.goto(base+'/web/index.html#/home');
    await page.locator('#local-top10-section').waitFor({state:'visible',timeout:45000});
    await page.waitForFunction(()=>document.querySelector('#local-top10-section h2')?.textContent==='Test TMDB',{},{timeout:30000});
    console.log('PASS: admin settings saved, refresh requested, configured title visible');
    await page.waitForFunction(()=>document.querySelector('#homeTab .homeSectionsContainer #local-top10-section, #homeTab .sections #local-top10-section')!==null,{},{timeout:10000});
    // Reproduce a native overlay making the home content temporarily inaccessible without navigating away.
    await page.evaluate(()=>{
      const home=document.getElementById('homeTab');
      window.__top10OverlayRow=document.getElementById('local-top10-section');
      window.__top10OverlayParent=window.__top10OverlayRow.parentElement;
      home.setAttribute('aria-hidden','true');
    });
    await page.waitForTimeout(1200);
    assert(await page.evaluate(()=>window.__top10OverlayRow?.isConnected&&window.__top10OverlayRow.parentElement===window.__top10OverlayParent),'Temporary home overlay must not detach or move the ranking');
    await page.evaluate(()=>document.getElementById('homeTab').removeAttribute('aria-hidden'));
    await page.locator('#local-top10-section').waitFor({state:'visible',timeout:5000});
    assert(await page.evaluate(()=>window.__top10OverlayRow===document.getElementById('local-top10-section')),'Overlay dismissal must retain the same ranking row');
    console.log('PASS: temporarily hidden home retains ranking across overlay');
    // Simulate Featured arriving before native home sections, including after reload.
    const ordered=()=>page.evaluate(()=>{
      const row=document.getElementById('local-top10-section'),host=row?.parentElement;
      const native=host?.querySelector(':scope > .section1');
      return !!native&&native.nextElementSibling===row;
    });
    assert(await ordered(),'Top 10 must follow the first native section');
    await page.evaluate(()=>{
      const row=document.getElementById('local-top10-section');
      const hero=document.createElement('section');hero.id='jellyfin-featured-banner';hero.className='verticalSection';hero.textContent='Synthetic Featured';
      row.parentElement.prepend(hero);
    });
    await page.waitForTimeout(300);
    assert(await ordered(),'Featured insertion must not change the Top 10 anchor');
    await page.evaluate(()=>document.getElementById('jellyfin-featured-banner').remove());
    assert(await ordered(),'Removing Featured must not change the Top 10 anchor');
    console.log('PASS: stable section order with late Featured insertion');
    // Feed the real shipped browser renderer an authorized synthetic selection.
    await page.route('**/Top10/Discover?*',async route=>{
      const items=Array.from({length:8},(_,i)=>({Id:(i+1).toString(16).padStart(32,'0'),Type:'Movie',Name:'Discover fixture '+i,MediaType:'Video'}));
      const Rows=Array.from({length:3},(_,j)=>({Title:j===0?'Découverte de test':'Découverte '+j,Items:items.map((x,i)=>({...x,Id:(j*8+i+1).toString(16).padStart(32,'0')}))}));
      await route.fulfill({json:{Rows}});
    });
    await page.reload();
    await page.locator('#local-discover-section .card[data-id]').first().waitFor({state:'visible',timeout:45000});
    assert(await page.evaluate(()=>document.querySelector('#homeTab .homeSectionsContainer > .section2')?.nextElementSibling?.id==='local-discover-section'),'Discover immediately follows Top 10');
    assert.equal(await page.locator('[data-discover-row]').count(),3);
    assert(await page.evaluate(()=>{return document.querySelector('#homeTab .homeSectionsContainer > .section3')?.nextElementSibling?.id==='local-discover-section-2'&&document.querySelector('#homeTab .homeSectionsContainer > .section4')?.nextElementSibling?.id==='local-discover-section-3';}),'Discover rows are consecutive');
    assert.equal(await page.locator('#local-discover-section h2').textContent(),'Découverte de test');
    await page.waitForFunction(()=>window.__localTop10Status?.stage==='rendered'&&Number.isFinite(window.__localTop10Status?.apiMs),{},{timeout:30000});
    const gutter=await page.evaluate(()=>{
      const row=document.getElementById('local-discover-section');
      const heading=row.querySelector('.sectionTitleContainer');
      const track=row.querySelector('.itemsContainer');
      const scroll=track.closest('.emby-scroller');
      const host=scroll||track;
      const style=getComputedStyle(host),titleStyle=getComputedStyle(heading);
      return {scroll:!!scroll,wrap:track.classList.contains('vertical-wrap'),left:parseFloat(style.paddingLeft),right:parseFloat(style.paddingRight),titleLeft:parseFloat(titleStyle.paddingLeft)};
    });
    assert(gutter.scroll||gutter.wrap,'Discover must use native scroller or wrapped row');
    assert(gutter.left>0&&gutter.right>0,'Discover must retain native horizontal gutters: '+JSON.stringify(gutter));
    assert(Math.abs(gutter.left-gutter.titleLeft)<3,'Discover scroller left gutter must match section heading: '+JSON.stringify(gutter));
    console.log('PASS: native Discover horizontal gutters',gutter);
    // Assert the actual card DOM responds to generic Jellyfin CSS without Discover selectors.
    const cardGeometry=await page.evaluate(()=>{
      const row=document.getElementById('local-discover-section'),card=row.querySelector('.card[data-id]');
      const nativeClass=card.classList.contains('overflowPortraitCard')?'overflowPortraitCard':card.classList.contains('portraitCard')?'portraitCard':'mixedPortraitCard';
      const style=document.createElement('style');style.textContent='.itemsContainer .'+nativeClass+'{width:137px!important}.cardBox .cardScalable .cardPadder{padding-bottom:125%!important}.cardBox .cardImageContainer{border-radius:17px!important}';
      document.head.append(style);
      try{return {width:card.getBoundingClientRect().width,padder:!!card.querySelector('.cardBox .cardScalable .cardPadder'),image:!!card.querySelector('.cardImageContainer'),radius:getComputedStyle(card.querySelector('.cardImageContainer')).borderTopLeftRadius,legacy:!!row.querySelector('.discover-card,.discover-poster')};}finally{style.remove();}
    });
    assert.equal(cardGeometry.width,137,'Discover must inherit generic card width overrides');
    assert(cardGeometry.padder&&cardGeometry.image&&!cardGeometry.legacy,'Discover must use Jellyfin card structure');
    assert.equal(cardGeometry.radius,'17px','Discover must inherit generic image styling');
    console.log('PASS: Discover row directly below Top 10 and responds to global native-card CSS',cardGeometry);
    const titleWrap=await page.evaluate(()=>{
      const card=document.querySelector('[data-discover-row] .card[data-id]');
      const text=card.querySelector('.cardText-first');
      const link=text.querySelector('.textActionButton')||text;
      const previous=link.textContent;
      link.textContent='Un titre de film particulièrement long qui doit rester lisible sans défilement horizontal';
      try{
        const style=getComputedStyle(text),inner=getComputedStyle(link);
        return {whiteSpace:style.whiteSpace,innerWhiteSpace:inner.whiteSpace,overflow:style.overflowX,innerOverflow:inner.overflowX,width:text.clientWidth,scrollWidth:text.scrollWidth,height:text.clientHeight,lineHeight:parseFloat(style.lineHeight)||parseFloat(style.fontSize)*1.2};
      }finally{link.textContent=previous;}
    });
    assert(titleWrap.whiteSpace==='normal'&&titleWrap.innerWhiteSpace==='normal','Titles must wrap instead of scrolling');
    assert(titleWrap.overflow==='visible'&&titleWrap.innerOverflow==='visible','Film title must not be a scroll container');
    assert(titleWrap.scrollWidth<=titleWrap.width+2&&titleWrap.height>titleWrap.lineHeight*1.5,'Long titles must wrap within the card');
    console.log('PASS: long title wraps without horizontal overflow',titleWrap);

    const prefPath='/DisplayPreferences/usersettings?client=emby&userId='+encodeURIComponent(login.User.Id);
    const prefs=await req(prefPath,'GET',undefined,login.AccessToken);
    Object.assign(prefs.CustomPrefs,{homesection0:'smalllibrarytiles',homesection1:'uniflix-discover2',homesection2:'resume',homesection3:'uniflix-top10',homesection4:'uniflix-discover1',homesection5:'uniflix-discover3'});
    await req(prefPath,'POST',prefs,login.AccessToken);
    const savedLayout=await req(prefPath,'GET',undefined,login.AccessToken);
    assert.equal(savedLayout.CustomPrefs.homesection1,'none');
    assert.equal(savedLayout.CustomPrefs['uniflix-section-1'],'uniflix-discover2');
    assert.equal(savedLayout.CustomPrefs['uniflix-layout'],'1');
    await page.reload();
    await page.waitForFunction(()=>document.querySelector('#homeTab .homeSectionsContainer > .section1')?.nextElementSibling?.id==='local-discover-section-2'&&document.querySelector('#homeTab .homeSectionsContainer > .section3')?.nextElementSibling?.id==='local-top10-section'&&document.querySelector('#homeTab .homeSectionsContainer > .section4')?.nextElementSibling?.id==='local-discover-section'&&document.querySelector('#homeTab .homeSectionsContainer > .section5')?.nextElementSibling?.id==='local-discover-section-3',{},{timeout:45000});
    console.log('PASS: independent placement in native home slots');
    savedLayout.CustomPrefs.homesection1='uniflix-clear';
    await req(prefPath,'POST',savedLayout,login.AccessToken);
    assert.equal((await req(prefPath,'GET',undefined,login.AccessToken)).CustomPrefs['uniflix-section-1'],undefined);
    await page.reload();
    await page.waitForFunction(()=>document.querySelector('#homeTab .homeSectionsContainer > .section3')?.nextElementSibling?.id==='local-top10-section'&&document.querySelector('#local-discover-section')?.querySelector('.card[data-id]'),{},{timeout:45000});
    assert.equal(await page.locator('#local-discover-section-2').count(),0);
    console.log('PASS: individual Discover row disabled via native preferences');
    const customOrder=['smalllibrarytiles','uniflix-top10','resume','uniflix-discover3','uniflix-discover1','uniflix-discover2','latestmedia','nextup','none','none'];
    const previousLayout=await req(prefPath,'GET',undefined,login.AccessToken);
    assert.equal(previousLayout.CustomPrefs['uniflix-mode'],'personal');
    const original=await req('/Top10/HomeLayout','GET',undefined,login.AccessToken);
    await req('/Top10/HomeLayout','POST',{Slots:customOrder,ApplyToAll:false},login.AccessToken);
    assert.equal((await req(prefPath,'GET',undefined,login.AccessToken)).CustomPrefs['uniflix-section-3'],'uniflix-top10','Personalized account unaffected by default edit');
    const applied=await req('/Top10/HomeLayout','POST',{Slots:customOrder,ApplyToAll:true},login.AccessToken);
    assert.equal(applied.Revision,original.Revision+1);
    const reset=await req(prefPath,'GET',undefined,login.AccessToken);
    assert.equal(reset.CustomPrefs['uniflix-mode'],'default');assert.equal(reset.CustomPrefs['uniflix-section-1'],'uniflix-top10');
    assert.equal(reset.CustomPrefs.homesection2,'resume');
    await req(prefPath,'POST',previousLayout,login.AccessToken);
    assert.equal((await req(prefPath,'GET',undefined,login.AccessToken)).CustomPrefs['uniflix-section-1'],'uniflix-top10','Stale preferences cannot undo global reset');
    await page.reload();
    await page.waitForFunction(()=>document.querySelector('#homeTab .homeSectionsContainer > .section1')?.nextElementSibling?.id==='local-top10-section'&&document.querySelector('#homeTab .homeSectionsContainer > .section3')?.nextElementSibling?.id==='local-discover-section-3',{},{timeout:45000});
    console.log('PASS: global reset replaces personal order; default edit does not');

    let rankingRequests=0;
    const countRankingRequest=r=>{if(new URL(r.url()).pathname.endsWith('/Top10/Items'))rankingRequests++;};
    page.on('request',countRankingRequest);
    await page.evaluate(()=>location.hash='/configurationpage?name=Top10Settings');
    await page.locator('#top10Count').waitFor({state:'visible',timeout:15000});
    await page.locator('#local-top10-section').waitFor({state:'detached',timeout:10000});
    await page.evaluate(()=>location.hash='/home');
    await page.locator('#homeTab').waitFor({state:'visible',timeout:15000});
    const start=Date.now();
    await page.waitForFunction(()=>document.querySelector('#local-top10-section h2')?.textContent==='Test TMDB',{},{timeout:2000});
    assert.equal(rankingRequests,0,'Returning home with a fresh session cache must not request ranking again');
    page.off('request',countRankingRequest);
    console.log('PASS: home navigation reused ranking cache without API call; visible within',Date.now()-start,'ms of native home');
    // The scrollbar must be hidden without disabling native horizontal scrolling.
    const scrollTest=await page.evaluate(()=>{
      const track=document.createElement('div');track.className='lt10-track';
      const host=document.getElementById('local-top10-section');
      host.append(track);
      try {
        for(let i=0;i<20;i++){const card=document.createElement('div');card.className='lt10-card';track.append(card);}
        const style=getComputedStyle(track);
        const pseudo=getComputedStyle(track,'::-webkit-scrollbar');
        track.style.scrollSnapType='none';track.scrollLeft=200;
        return {overflow:style.overflowX,hidden:style.scrollbarWidth==='none',webkitHidden:pseudo.display==='none',scrollLeft:track.scrollLeft,scrollable:track.scrollWidth>track.clientWidth};
      }finally{track.remove();}
    });
    assert(scrollTest.hidden&&scrollTest.webkitHidden,'Top 10 scrollbar must be hidden');
    assert(scrollTest.overflow==='auto'&&scrollTest.scrollable&&scrollTest.scrollLeft>0,'Hidden scrollbar must not disable scrolling');
    console.log('PASS: hidden scrollbar and working horizontal scroll',scrollTest);
    // Render synthetic cards using the actual shipped stylesheet, without modifying the ranking API.
    for(const width of [390,768,1440]){
      await page.setViewportSize({width,height:900});
      const geometry=await page.evaluate(()=>{
        const host=document.getElementById('local-top10-section');
        const fixture=document.createElement('div');fixture.className='lt10-track';
        host.append(fixture);
        try {
          for(const n of Array.from({length:50},(_,i)=>i+1)){
            const card=document.createElement('div');card.className='lt10-card';card.dataset.wide=String(n>=10);
            const rank=document.createElement('span');rank.className='lt10-rank';rank.textContent=n;
            const poster=document.createElement('a');poster.className='lt10-poster';
            card.append(rank,poster);fixture.append(card);
          }
          return Array.from(fixture.children).map(card=>{
            const rank=card.firstElementChild,poster=card.lastElementChild;
            const c=card.getBoundingClientRect(),r=rank.getBoundingClientRect(),p=poster.getBoundingClientRect();
            return {rank:rank.textContent,left:r.left-c.left,overlap:r.right-p.left,posterHeightRatio:p.height/c.width,posterAspect:p.width/p.height,rankWidth:r.width,cardWidth:c.width,fontHeightRatio:parseFloat(getComputedStyle(rank).fontSize)/p.height,transparent:getComputedStyle(rank).color==='rgba(0, 0, 0, 0)',strokeWidth:parseFloat(getComputedStyle(rank).webkitTextStrokeWidth),posterAbove:Number(getComputedStyle(poster).zIndex)>Number(getComputedStyle(rank).zIndex),masked:getComputedStyle(rank).maskImage!=='none'};
          });
        }finally{fixture.remove();}
      });
      for(const g of geometry){
        assert(g.left>=-2,'Rank exceeds card left edge at '+width+': '+JSON.stringify(g));
        const wide=Number(g.rank)>=10;
        assert(g.overlap/g.cardWidth>(wide?.05:.09)&&g.overlap/g.cardWidth<(wide?.08:.12),'Rank overlap must match its digit count at '+width+': '+JSON.stringify(g));
        assert(g.overlap/g.rankWidth<(wide?.20:.30),'Poster must not obscure too much of the rank: '+JSON.stringify(g));
        assert(g.posterAbove&&g.masked,'Poster must cover the rank, not the reverse');
        assert(g.transparent&&g.strokeWidth>=1.9,'Rank must be hollow with a visible outline');
        assert(g.fontHeightRatio>(wide?.96:1.30)&&g.fontHeightRatio<(wide?1.02:1.38),'Rank typography must match the new tall outline style');
        assert(g.posterHeightRatio>0.82&&g.posterHeightRatio<0.85,'Poster should be about 8% taller than the original');
        assert(Math.abs(g.posterAspect-2/3)<0.02,'Poster must preserve the original aspect ratio');
      }
      console.log('PASS: overlapping ranks 1–50 at viewport',width,geometry);
    }
  } catch(e) {
    console.log('Browser diagnostics', await page.evaluate(()=>({url:location.href,status:window.__localTop10Status,containers:document.querySelectorAll('.homeSectionsContainer').length,slots:Array.from(document.querySelector('#homeTab .homeSectionsContainer')?.children||[]).map(n=>({id:n.id,classes:n.className,children:n.childElementCount})),discover:window.__localDiscoverStatus,main:Array.from(document.querySelectorAll('main,#homeTab,#indexPage,.homePage')).map(n=>({tag:n.tagName,id:n.id,classes:n.className})),body:document.body.innerText.slice(0,1000)})).catch(()=>null));
    throw e;
  } finally { await browser.close(); }
})().catch(err=>{console.error(err.message);process.exitCode=1;});
