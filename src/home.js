(() => {
  'use strict';
  const KEY = '__localTop10v1';
  if (window[KEY]) return;
  window[KEY] = true;
  const diagnostics = window.__localTop10Status = { stage: 'script-loaded', version: '3.1.1.0' };
  const SECTION = 'local-top10-section', TTL = 60 * 1000, STORAGE = 'jellyfin-top10-v2', DISK_TTL = 2 * TTL;
  const css = `
    #${SECTION} { color: inherit; }
    .homeSectionsContainer > .uniflix-reserved-slot { display:none !important; }
    #${SECTION} .lt10-native-track { display:flex; flex-wrap:nowrap; }
    #${SECTION} .lt10-native-card { position:relative; flex:none; width:clamp(175px,20vw,265px); container-type:inline-size; }
    #${SECTION} .lt10-native-card .cardBox { position:relative; z-index:2; width:56%; margin-inline-start:auto; }
    #${SECTION} .lt10-native-card .lt10-rank { bottom: .1em; }
    /* Keep scrolling on the carousel, not inside the film title. Preserve native card widths. */
    #${SECTION} .lt10-native-card .cardText,
    [data-discover-row] .cardText {
      min-width:0; max-width:100%; box-sizing:border-box;
      white-space:normal !important; overflow-wrap:anywhere; word-break:normal;
      overflow:visible !important; text-overflow:clip !important;
    }
    #${SECTION} .lt10-native-card .cardText > .textActionButton,
    [data-discover-row] .cardText > .textActionButton {
      display:block; min-width:0; max-width:100%; box-sizing:border-box;
      white-space:normal !important; overflow-wrap:anywhere;
      overflow:visible !important; text-overflow:clip !important;
      animation:none !important; transform:none !important;
    }
    #${SECTION} .lt10-name { max-width:100%; box-sizing:border-box; white-space:normal; overflow-wrap:anywhere; }
    #${SECTION} .lt10-native-card:focus-within { z-index:3; }
    #${SECTION} .lt10-head { display:flex; align-items:center; justify-content:space-between; padding:0 3.3%; gap:1em; }
    #${SECTION} .lt10-head h2 { margin:0; }
    #${SECTION} .lt10-loading-card {background:var(--card-background-color,#8882);border-radius:8px;pointer-events:none;}
    #${SECTION} .lt10-track { display:flex; gap:clamp(12px,1.3vw,24px); overflow-x:auto; overflow-y:hidden; padding:8px 3.3% 12px; scroll-snap-type:x proximity; scrollbar-width:none; -ms-overflow-style:none; }
    #${SECTION} .lt10-track::-webkit-scrollbar { display:none; width:0; height:0; }
    #${SECTION} .lt10-card { position:relative; flex:0 0 clamp(175px,20vw,265px); aspect-ratio:1.20; container-type:inline-size; scroll-snap-align:start; display:block; text-decoration:none; color:inherit; border-radius:5px; }
    #${SECTION} .lt10-rank { position:absolute; right:45%; bottom:-.035em; z-index:1; font-family:Arial,Helvetica,sans-serif; font-weight:900; font-size:clamp(145px,22vw,297px); font-size:112cqw; line-height:.83; letter-spacing:-.055em; font-variant-numeric:tabular-nums; white-space:nowrap; color:transparent; -webkit-text-stroke:clamp(2px,1.05cqw,3.2px) rgba(160,160,160,.8); text-shadow:none; transform:scaleX(.82); transform-origin:right bottom; -webkit-mask-image:linear-gradient(to right,#000 0%,#000 45%,#000b 76%,#0005 100%); mask-image:linear-gradient(to right,#000 0%,#000 45%,#000b 76%,#0005 100%); pointer-events:none; }
    #${SECTION} .lt10-card[data-wide="true"] .lt10-rank { font-size:clamp(120px,16vw,217px); font-size:82cqw; right:49%; transform:scaleX(.59); letter-spacing:-.045em; -webkit-mask-image:linear-gradient(to right,#000 0%,#000 65%,#000c 88%,#0007 100%); mask-image:linear-gradient(to right,#000 0%,#000 65%,#000c 88%,#0007 100%); }
    #${SECTION} .lt10-poster { position:absolute; z-index:2; right:0; top:0; height:100%; aspect-ratio:2/3; border-radius:10px; overflow:hidden; background:#262626; box-shadow:0 3px 12px #0007; display:grid; place-items:center; transition:transform .18s ease; }
    #${SECTION} .lt10-poster img { height:100%; width:100%; object-fit:cover; position:absolute; inset:0; }
    #${SECTION} .lt10-name { padding:8px; text-align:center; font-size:.95em; color:white; }
    #${SECTION} .lt10-card:hover .lt10-poster, #${SECTION} .lt10-card:focus-within .lt10-poster { transform:scale(1.035); }
    #${SECTION} .lt10-poster:focus-visible { outline:2px solid currentColor; outline-offset:3px; }
    #${SECTION} .lt10-controls { display:flex; gap:6px; }
    #${SECTION} .lt10-controls button { cursor:pointer; }
    @media (max-width:600px) { #${SECTION} .lt10-card { flex-basis:170px; } #${SECTION} .lt10-rank { -webkit-text-stroke:2px rgba(160,160,160,.8); } #${SECTION} h2 {font-size:1.25em;} }
    @media (prefers-reduced-motion:reduce) { #${SECTION} .lt10-poster {transition:none;} }
  `;
  const style = document.createElement('style'); style.id='local-top10-style'; style.textContent=css; document.head.append(style);
  let cache=null, pending=null, retryAt=0, generation=0, currentKey='', scheduled=false;
  let lastSession = null, lastUser = null, sessionGeneration = 0;
  let storageKey=null, hydrated=false, revalidate=false, hydration=null;
  function clearStorage(){try{sessionStorage.removeItem(STORAGE);}catch{}}
  function persist(){if(!storageKey||!cache)return;try{
    // Do not store tokens, paths, or complete media DTOs.
    const items=cache.items.map(x=>({Id:x.Id,Type:x.Type,Name:x.Name,ServerId:x.ServerId,ImageTags:x.ImageTags?.Primary?{Primary:x.ImageTags.Primary}:undefined,PrimaryImageAspectRatio:x.PrimaryImageAspectRatio,ProductionYear:x.ProductionYear,MediaType:x.MediaType}));
    sessionStorage.setItem(STORAGE,JSON.stringify({key:storageKey,items,title:cache.title,empty:cache.empty,time:cache.time}));
  }catch{}}
  async function restore(ctx,g){
    try{
      if(!ctx.session||!crypto.subtle)return;
      const bytes=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(ctx.endpoint.href+'|'+ctx.session));
      if(g!==generation)return;
      storageKey=Array.from(new Uint8Array(bytes),b=>b.toString(16).padStart(2,'0')).join('');
      const saved=JSON.parse(sessionStorage.getItem(STORAGE)||'null');
      if(saved&&saved.key===storageKey&&Number.isFinite(saved.time)&&Date.now()>=saved.time&&Date.now()-saved.time<DISK_TTL&&Array.isArray(saved.items)){
        cache={...saved,items:normalize(saved.items)};revalidate=true;diagnostics.cacheHit='session-storage';
      }else if(saved)clearStorage();
    }catch{}finally{if(g===generation)hydrated=true;}
  }
  function normalize(items){const seen=new Set();return items.filter(x=>x&&x.Type==='Movie'&&/^[a-f0-9-]{32,36}$/i.test(x.Id||'')&&!seen.has(x.Id)&&seen.add(x.Id)).slice(0,50);}
  function getContext() {
    const api=window.ApiClient;
    diagnostics.client = { present: !!api, getCurrentUserId:typeof api?.getCurrentUserId, getUrl:typeof api?.getUrl, ajax:typeof api?.ajax, accessToken:typeof api?.accessToken };
    if (!api || typeof api.getUrl !== 'function') { diagnostics.context='missing-api'; return null; }
    const expected=new URL('../Top10/Items',location.href);
    const endpoint=new URL(api.getUrl('Top10/Items'),location.href);
    if(endpoint.origin!==expected.origin || endpoint.pathname!==expected.pathname) {
      diagnostics.context='api-address-mismatch';
      diagnostics.addressMatch={origin:endpoint.origin===expected.origin,path:endpoint.pathname===expected.pathname};
      return null;
    }
    const user=typeof api.getCurrentUserId==='function'?api.getCurrentUserId():null;
    const session=typeof api.accessToken==='function'?api.accessToken():null;
    diagnostics.context={hasUser:!!user,hasSession:!!session,addressMatches:true};
    if(!session && !user) return null;
    // During a profile overlay the client can temporarily omit its user id; a stable authenticated token still identifies the same session.
    const identityUser=user||(session&&session===lastSession?lastUser:null);
    if(session!==lastSession || identityUser!==lastUser) {
      lastSession=session;lastUser=identityUser;sessionGeneration++;
    }
    const key=endpoint.origin+endpoint.pathname+'|'+sessionGeneration;
    return {api,user,key,session,endpoint:expected};
  }
  async function getRanking(ctx) {
    const api=ctx.api;
    if (typeof api.accessToken === 'function') {
      const session=api.accessToken();
      if(session) {
        const url=ctx.endpoint;
        const response=await fetch(url,{headers:{Authorization:'MediaBrowser Client="Top10", Device="Browser", DeviceId="Top10-Web", Version="3.1.1", Token='+JSON.stringify(session)},cache:'no-store',redirect:'error'});
        if(!response.ok) {const error=new Error('HTTP '+response.status);error.status=response.status;throw error;}
        return response.json();
      }
    }
    if(typeof api.ajax==='function')return api.ajax({type:'GET',url:api.getUrl('Top10/Items'),dataType:'json'});
    throw new Error('No supported authenticated API method');
  }
  function isHomeRoute() {
    if(!['#/home','#/home.html'].includes(location.hash.split('?')[0]))return false;
    const q=new URLSearchParams(location.hash.split('?')[1]||'');
    return !q.has('tab')||['0','home'].includes(q.get('tab'));
  }
  function container() {
    if(!isHomeRoute())return null;
    const visible=n=>!!n&&!n.closest('.hide, [hidden], [aria-hidden="true"]')&&n.getClientRects().length>0;
    // Do not fall back to an ancestor outside homeTab while a native overlay hides home.
    // Wait for the actual sections host rather than inserting into a temporary parent.
    const home=document.getElementById('homeTab');
    if(!visible(home))return null;
    const host=home.querySelector('.homeSectionsContainer')||home.querySelector('.sections');
    return visible(host)?host:null;
  }
  function el(tag, cls, text) {
    const x=document.createElement(tag); if(cls) x.className=cls; if(text!=null)x.textContent=text; return x;
  }
  function makeRow(items,ctx,title='Top 10',empty='Le classement se remplira après les premiers visionnages.') {
    const row=el('section','verticalSection'); row.id=SECTION; row.dataset.owner=ctx.key;
    const head=el('div','lt10-head sectionTitleContainer sectionTitleContainer-cards padded-left'); head.append(el('h2','sectionTitle sectionTitle-cards', title));
    const controls=el('div','lt10-controls');
    // Do not advertise a native lifecycle on the fallback: Jellyfin calls pause() on every .itemsContainer.
    const track=el('div','lt10-track focuscontainer-x'); track.setAttribute('role','list');
    for(const [direction,label,arrow] of [[-1,'Précédent','‹'],[1,'Suivant','›']]) {
      const button=el('button','paper-icon-button-light emby-scrollbuttons-button');button.append(el('span','material-icons',direction<0?'chevron_left':'chevron_right')); button.type='button';button.setAttribute('aria-label',label);
      button.addEventListener('click',()=>track.scrollBy({left:direction*track.clientWidth*.8,behavior:window.matchMedia('(prefers-reduced-motion: reduce)').matches?'auto':'smooth'})); controls.append(button);
    }
    head.append(controls);row.append(head,track);
    if (!items.length) { controls.hidden=true; const message=el('p','',empty); message.style.padding='0 3.3%'; row.append(message); }
    items.forEach((item,index)=>{
      const n=index+1; const wrapper=el('div','lt10-card');wrapper.setAttribute('role','listitem');wrapper.dataset.rank=String(n);wrapper.dataset.wide=String(n>=10);
      const card=el('a','lt10-poster'); const name=String(item.Name||'Film');card.setAttribute('aria-label',`${n}. ${name}`);card.title=name;
      const server=typeof ctx.api.serverId==='function'?ctx.api.serverId():item.ServerId;
      card.href='#/details?id='+encodeURIComponent(item.Id)+(server?'&serverId='+encodeURIComponent(server):'');
      const rank=el('span','lt10-rank',n);rank.setAttribute('aria-hidden','true');
      card.append(el('span','lt10-name',name));
      if(item.ImageTags?.Primary){const img=el('img');img.alt='';img.loading=index<5?'eager':'lazy';img.decoding='async';img.addEventListener('error',()=>img.remove());img.src=ctx.api.getUrl('Items/'+encodeURIComponent(item.Id)+'/Images/Primary',{tag:item.ImageTags.Primary,maxWidth:420,quality:85});card.append(img);}
      wrapper.append(rank,card);track.append(wrapper);
    });
    return row;
  }
  function findNativeRenderer(target,items){
    if(!items.length)return null;
    // The existing Jellyfin movie section exposes the actual cardBuilder closure.
    for(const node of target.querySelectorAll('.itemsContainer')){
      if(node.closest('#'+SECTION+', [data-discover-row]')||typeof node.getItemsHtml!=='function'||!node.querySelector('.portraitCard'))continue;
      try{
        const html=node.getItemsHtml(items);
        if(typeof html!=='string')continue;
        const template=document.createElement('template');template.innerHTML=html;
        const cards=Array.from(template.content.children);
        if(cards.length!==items.length||!cards.every((c,i)=>c.classList.contains('card')&&c.classList.contains('portraitCard')&&c.querySelector('.cardBox')&&c.dataset.id?.replaceAll('-','').toLowerCase()===items[i].Id.replaceAll('-','').toLowerCase()))continue;
        cards.forEach((card,i)=>{
          const n=i+1;card.classList.add('lt10-native-card');card.dataset.rank=String(n);card.dataset.wide=String(n>=10);
          const rank=el('span','lt10-rank',n);rank.setAttribute('aria-hidden','true');card.prepend(rank);
        });
        return template.innerHTML;
      }catch{}
    }
    return null;
  }
  function makeNativeRow(items,ctx,title,html){
    const row=el('div','verticalSection');row.id=SECTION;row.dataset.owner=ctx.key;
    row.innerHTML='<div class="sectionTitleContainer sectionTitleContainer-cards padded-left"><h2 class="sectionTitle sectionTitle-cards"></h2></div><div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true"><div is="emby-itemscontainer" class="itemsContainer scrollSlider focuscontainer-x lt10-native-track"></div></div>';
    row.querySelector('h2').textContent=title;
    const track=row.querySelector('.itemsContainer');
    // Native refreshItems invokes Jellyfin imageLoader and wires native item actions.
    if(typeof track.refreshItems!=='function'||typeof track.pause!=='function'||typeof track.resume!=='function')return null;
    track.fetchData=()=>Promise.resolve(items);
    track.getItemsHtml=()=>html;
    return row;
  }

  const layoutChoices=[['uniflix-top10','Top 10'],['uniflix-discover1','Discover 1'],['uniflix-discover2','Discover 2'],['uniflix-discover3','Discover 3']];
  const layoutValues=new Set(layoutChoices.map(x=>x[0]));
  let layoutKey='',layout=null,layoutPending=null,layoutNext=0,layoutWasSettings=false;
  const layoutDraft=new WeakSet();
  function layoutSlot(value){return layout?.enabled?layout.slots.indexOf(value):-1;}
  function layoutAllowed(value){return !!layout&&(!layout.enabled||layoutSlot(value)>=0);}
  function layoutAnchor(target,i){
    return Array.from(target.children).find(n=>n.classList.contains('section'+i))||null;
  }
  function layoutPlace(target,row,value){
    if(!layout?.enabled)return false;
    const i=layoutSlot(value);
    if(i<0){row.remove();return true;}
    const anchor=layoutAnchor(target,i);
    if(!anchor){diagnostics.layoutMissingSlot=i;row.remove();return true;}
    // Jellyfin can leave an empty native wrapper or stale children in a None slot.
    // The slot is reserved by the authenticated preferences, so use it as an anchor.
    if(anchor.nextElementSibling!==row)anchor.after(row);
    return true;
  }
  function layoutForm(){
    const first=Array.from(document.querySelectorAll('#selectHomeSection1')).find(n=>!n.closest('.hide,[hidden],[aria-hidden="true"]')&&n.getClientRects().length);
    return first?.closest('form')||null;
  }
  function layoutSettings(form){
    if(!form||!layout)return;
    for(let i=0;i<10;i++){
      const select=form.querySelector('#selectHomeSection'+(i+1));if(!select)continue;
      for(const [value,name] of layoutChoices)if(!Array.from(select.options).some(o=>o.value===value)){
        const opt=el('option','',name);opt.value=value;select.append(opt);
      }
      const none=Array.from(select.options).find(o=>o.value==='none'||(i>=7&&o.value===''));
      if(!Array.from(select.options).some(o=>o.value==='uniflix-clear')){
        const opt=el('option','',none?.textContent||'Aucun');opt.value='uniflix-clear';opt.hidden=true;select.append(opt);
      }
      if(!layoutDraft.has(select)){
        const value=layout.slots[i]||layout.native[i];
        const option=Array.from(select.options).find(o=>o.value===value);
        const defaultTypes=['smalllibrarytiles','resume','resumeaudio','resumebook','livetv','nextup','latestmedia','none','none','none'];
        if(option){if(select.value!==value)select.value=value;}
        else if(value===defaultTypes[i]&&Array.from(select.options).some(o=>o.value===''))select.value='';
      }
    }
  }
  document.addEventListener('change',e=>{
    const s=e.target;if(!(s instanceof HTMLSelectElement)||!/^selectHomeSection(?:[1-9]|10)$/.test(s.id))return;
    if(!s.closest('form')?.querySelector('#selectHomeSection1'))return;
    layoutDraft.add(s);
    const i=Number(s.id.slice('selectHomeSection'.length))-1;
    if((s.value==='none'||(s.value===''&&i>=7))&&layoutValues.has(layout?.slots[i]))s.value='uniflix-clear';
  },true);
  document.addEventListener('submit',e=>{if(e.target?.querySelector?.('#selectHomeSection1'))layoutNext=0;},true);
  async function layoutTick(){
    const ctx=getContext(),form=layoutForm();
    if((ctx?.key||'')!==layoutKey){layoutKey=ctx?.key||'';layout=null;layoutNext=0;layoutPending=null;}
    if(!ctx?.session||!ctx.user)return;
    if(!!form!==layoutWasSettings){layoutWasSettings=!!form;layoutNext=0;}
    layoutSettings(form);
    if(layoutPending||Date.now()<layoutNext||document.hidden)return;
    const marker={};layoutPending=marker;const key=ctx.key;
    try{
      const url=new URL(ctx.endpoint.href);url.pathname=url.pathname.replace('/Top10/Items','/DisplayPreferences/usersettings');url.search='';url.searchParams.set('userId',ctx.user);url.searchParams.set('client','emby');
      if(url.origin!==ctx.endpoint.origin||url.pathname!==ctx.endpoint.pathname.replace('/Top10/Items','/DisplayPreferences/usersettings'))throw new Error('Invalid preferences address');
      const response=await fetch(url,{headers:{Authorization:'MediaBrowser Client="Uniflix Layout", Device="Browser", DeviceId="Top10-Web", Version="3.1.1", Token='+JSON.stringify(ctx.session)},cache:'no-store',redirect:'error'});
      if(!response.ok)throw new Error('Preferences HTTP '+response.status);
      const value=await response.json();if(layoutKey!==key||getContext()?.key!==key)return;
      const prefs=value.CustomPrefs||{};
      layout={enabled:prefs['uniflix-layout']==='1',native:Array.from({length:10},(_,i)=>prefs['homesection'+i]),slots:Array.from({length:10},(_,i)=>prefs['homesection'+i]==='none'&&layoutValues.has(prefs['uniflix-section-'+i])?prefs['uniflix-section-'+i]:null)};
      diagnostics.layout={enabled:layout.enabled,slots:layout.slots.slice()};delete diagnostics.layoutError;
      layoutNext=Date.now()+(form?3000:15000);layoutSettings(layoutForm());schedule();
    }catch(error){if(layoutKey===key){diagnostics.layoutError=String(error?.message||error);layoutNext=Date.now()+5000;}}
    finally{if(layoutPending===marker)layoutPending=null;}
  }

  // Ignore both injected sections when choosing an anchor. The first native
  // section is stable even if Featured arrives later or its image finishes loading.
  function placeRow(target,row){
    if(layoutPlace(target,row,'uniflix-top10'))return;
    const first=Array.from(target.children).find(x=>x.id!==SECTION&&!x.hasAttribute('data-discover-row')&&x.id!=='jellyfin-featured-banner'&&x.classList.contains('verticalSection'));
    if(first){if(first.nextElementSibling!==row)first.after(row);}
    else if(row.parentElement!==target)target.append(row);
  }
  function render(target,ctx,items,title='Top 10',empty='Aucun film classé.'){
    if(!target.isConnected || container()!==target || getContext()?.key!==ctx.key||!layoutAllowed('uniflix-top10'))return;
    const old=document.getElementById(SECTION);
    if(old?.parentElement===target)placeRow(target,old);
    const baseSignature=JSON.stringify([title,empty,items.map(x=>[x.Id,x.Name,x.ImageTags?.Primary,x.UserData?.Played,x.UserData?.IsFavorite,x.UserData?.PlaybackPositionTicks])]);
    if(old?.parentElement===target&&old.dataset.owner===ctx.key&&old.dataset.signature===baseSignature&&old.dataset.renderer==='native')return;
    // Avoid repeatedly building cards if no suitable native section is ready yet.
    const available=items.length&&Array.from(target.querySelectorAll('.itemsContainer')).some(n=>!n.closest('#'+SECTION+', [data-discover-row]')&&typeof n.getItemsHtml==='function'&&n.querySelector('.portraitCard'));
    if(old?.parentElement===target&&old.dataset.owner===ctx.key&&old.dataset.signature===baseSignature&&(!available||old.dataset.nativeAttempt==='true'))return;
    const html=available?findNativeRenderer(target,items):null;
    const native=html!==null?makeNativeRow(items,ctx,title,html):null;
    const row=native||makeRow(items,ctx,title,empty);
    row.dataset.signature=baseSignature;row.dataset.renderer=native?'native':'fallback';row.dataset.nativeAttempt=String(!!available);
    const oldTrack=old?.querySelector('.lt10-track');
    const scroll=oldTrack?.scrollLeft||0;
    // Replace at the existing position rather than removing and rediscovering it.
    if(old?.parentElement===target)old.replaceWith(row);else{old?.remove();placeRow(target,row);}
    placeRow(target,row);
    diagnostics.renderer=row.dataset.renderer;
    if(native){
      const track=row.querySelector('.itemsContainer');
      track.refreshItems().then(()=>{if(row.isConnected)row.querySelector('[is="emby-scroller"]')?.scroller?.reload();}).catch(()=>{
        if(!row.isConnected)return;
        const fallback=makeRow(items,ctx,title,empty);fallback.dataset.signature=baseSignature;fallback.dataset.renderer='fallback';fallback.dataset.nativeAttempt='true';row.replaceWith(fallback);diagnostics.renderer='fallback';
      });
    }else if(scroll)row.querySelector('.lt10-track').scrollLeft=scroll;
  }
  async function tick(){
    let ctx,target;
    try {ctx=getContext();target=container();} catch (error) { diagnostics.stage='context-error';diagnostics.error=String(error?.name||'Error');return; }
    const nextKey=ctx?.key||'';
    if(nextKey!==currentKey){const hadSession=!!currentKey;currentKey=nextKey;invalidate(hadSession);}
    // Native menus can temporarily hide the home tree with aria-hidden. Keep the existing row mounted until the actual route changes.
    if(!target&&!isHomeRoute())document.getElementById(SECTION)?.remove();
    if(!ctx){diagnostics.stage='waiting-for-api-client';return;}
    if(!layout)return;
    if(target){
      for(let i=0;i<10;i++){const anchor=layoutAnchor(target,i);if(anchor)anchor.classList.toggle('uniflix-reserved-slot',!!layout.enabled&&!!layout.slots[i]);}
      const existing=document.getElementById(SECTION);
      if(existing?.parentElement===target)placeRow(target,existing);
    }
    if(!hydrated){
      if(!hydration){const g=generation;hydration=restore(ctx,g).finally(()=>{if(g===generation){hydration=null;schedule();}});}
      return;
    }
    if(!layoutAllowed('uniflix-top10')){document.getElementById(SECTION)?.remove();return;}
    const age=cache?Date.now()-cache.time:Infinity;
    const fresh=age<TTL;
    if(target&&cache&&age<DISK_TTL){
      render(target,ctx,cache.items,cache.title,cache.empty);
      diagnostics.stage='rendered';diagnostics.count=cache.items.length;
    }else if(cache&&age>=DISK_TTL){cache=null;clearStorage();document.getElementById(SECTION)?.remove();}
    if(fresh&&!revalidate)return;
    // Prefetch while navigating, so the ranking is normally ready before the home DOM exists.
    // Avoid network requests in hidden tabs or on the login screen.
    if(document.hidden||/login|selectserver|startup/i.test(location.hash.split('?')[0]))return;
    if(target&&!document.getElementById(SECTION)){
      const loading=makeRow([],ctx,'Top 10','Chargement du classement…');
      loading.dataset.signature='loading';loading.setAttribute('aria-busy','true');
      const track=loading.querySelector('.lt10-track');
      for(let i=0;i<5;i++){const skeleton=el('div','lt10-card lt10-loading-card');skeleton.setAttribute('aria-hidden','true');track.append(skeleton);}
      loading.querySelector('p')?.remove();
      placeRow(target,loading);
    }
    if(pending||Date.now()<retryAt)return;
    const g=generation,marker={};pending=marker;revalidate=false;if(!cache)diagnostics.stage='requesting-ranking';
    const started=performance.now();
    try{
      const result=await getRanking(ctx);
      if(g!==generation||getContext()?.key!==ctx.key)return;
      if(!Array.isArray(result?.Items))throw new Error('Invalid Top10 response');
      const items=normalize(result.Items);
      cache={items,title:result.Title||'Top 10',empty:result.EmptyMessage||'Aucun film classé.',time:Date.now()};
      persist();retryAt=0;diagnostics.apiMs=Math.round(performance.now()-started);delete diagnostics.error;
      const active=container();
      if(active){render(active,ctx,items,cache.title,cache.empty);diagnostics.stage='rendered';diagnostics.count=items.length;}
      else diagnostics.stage='prefetched';
    }catch(error){
      if(g===generation){retryAt=Date.now()+15000;revalidate=true;diagnostics.stage='api-error';diagnostics.error=String(error?.status||error?.message||error);
        if([401,403].includes(Number(error?.status))||!cache||Date.now()-cache.time>=DISK_TTL){cache=null;clearStorage();const active=container();if(active)render(active,ctx,[],'Top 10','Classement momentanément indisponible.');}
        console.warn('[Local Top10] Ranking unavailable',error);}
    }finally{if(pending===marker)pending=null;}
  }
  function invalidate(purge=true){generation++;cache=null;pending=null;retryAt=0;hydrated=false;hydration=null;storageKey=null;revalidate=false;if(purge)clearStorage();document.getElementById(SECTION)?.remove();}

  // Discover shares the authenticated session and the Top 10 placement lifecycle.
  const DISC='local-discover-section', DISC_STORE='jellyfin-discover-v3', DISC_TTL=120000;
  const discStatus=window.__localDiscoverStatus={stage:'idle'};
  let discKey='',discCache=null,discPending=null,discRetry=0,discRestored=false,discRevalidate=false;
  function discClear(){try{sessionStorage.removeItem(DISC_STORE);}catch{}}
  const discId=i=>i===0?DISC:DISC+'-'+(i+1);
  function discRemove(){document.querySelectorAll('[data-discover-row]').forEach(n=>n.remove());}
  function discMark(row,i){row.id=discId(i);row.dataset.discoverRow=String(i);return row;}
  const discValue=i=>'uniflix-discover'+(i+1);
  function discPlace(target,row,i=0){
    if(layoutPlace(target,row,discValue(i)))return true;
    const anchor=target.querySelector('#'+(i===0?SECTION:discId(i-1)));
    if(!anchor||anchor.parentElement!==target)return false;
    if(anchor.nextElementSibling!==row)anchor.after(row);
    return true;
  }
  // Match Jellyfin's overflow portrait cards as well as regular portrait cards.
  // The actual latest-movies renderer commonly returns overflowPortraitCard, not portraitCard.
  const discPortrait='.card.portraitCard,.card.overflowPortraitCard,.card.mixedPortraitCard';
  function discSources(target){
    return Array.from(target.querySelectorAll('.itemsContainer')).filter(n=>!n.closest('#'+SECTION+', [data-discover-row], #jellyfin-featured-banner'));
  }
  function discShape(node){
    const sample=node?.querySelector(discPortrait);
    if(sample?.classList.contains('overflowPortraitCard'))return 'overflowPortrait';
    if(sample?.classList.contains('mixedPortraitCard'))return 'mixedPortrait';
    return node?.classList.contains('vertical-wrap')?'portrait':'overflowPortrait';
  }
  function discShell(source,title,native){
    const row=el('div','verticalSection');row.id=DISC;
    const head=el('div','sectionTitleContainer sectionTitleContainer-cards padded-left');
    head.append(el('h2','sectionTitle sectionTitle-cards',title));row.append(head);
    const wrap=source?.classList.contains('vertical-wrap');
    const track= native ? document.createElement('div',{is:'emby-itemscontainer'}) : el('div');
    if(native)track.setAttribute('is','emby-itemscontainer');
    track.className=wrap?'itemsContainer focuscontainer-x padded-left padded-right vertical-wrap':'itemsContainer scrollSlider focuscontainer-x';
    if(wrap){row.append(track);}
    else{
      const scroller=native?document.createElement('div',{is:'emby-scroller'}):el('div');
      if(native)scroller.setAttribute('is','emby-scroller');
      scroller.classList.add('emby-scroller','padded-top-focusscale','padded-bottom-focusscale');
      scroller.setAttribute('data-centerfocus','true');
      if(!native){scroller.style.overflowX='auto';scroller.style.scrollbarWidth='none';}
      scroller.append(track);row.append(scroller);
    }
    if(!native){
      // Some Jellyfin versions call pause/resume on all itemsContainer nodes.
      track.pause=()=>{};track.resume=()=>{};
    }else track.parentContainer=row;
    return {row,track};
  }
  function discFallback(target,items,ctx,title,loading=false){
    const source=discSources(target).find(n=>n.querySelector(discPortrait));
    const shape=discShape(source);
    const {row,track}=discShell(source,title,false);
    row.dataset.renderer='fallback';
    if(loading)row.setAttribute('aria-busy','true');
    const list=loading?Array.from({length:8},()=>null):items;
    for(const [index,item] of list.entries()){
      const card=el('div','card '+shape+'Card');card.dataset.type='Movie';
      const box=el('div','cardBox');const scalable=el('div','cardScalable');
      scalable.append(el('div','cardPadder cardPadder-'+shape));box.append(scalable);card.append(box);track.append(card);
      if(!item){card.setAttribute('aria-hidden','true');box.append(el('div','cardText cardText-first cardTextCentered','\u00a0'),el('div','cardText cardText-secondary cardTextCentered','\u00a0'));continue;}
      card.dataset.id=item.Id;
      const name=String(item.Name||'Film');
      const server=typeof ctx.api.serverId==='function'?ctx.api.serverId():item.ServerId;
      const href='#/details?id='+encodeURIComponent(item.Id)+(server?'&serverId='+encodeURIComponent(server):'');
      const poster=el('a','cardImageContainer coveredImage cardContent cardContent-shadow');poster.href=href;poster.setAttribute('aria-label',name);
      if(item.ImageTags?.Primary){
        const url=ctx.api.getUrl('Items/'+encodeURIComponent(item.Id)+'/Images/Primary',{tag:item.ImageTags.Primary,maxWidth:420,quality:85});
        poster.style.backgroundImage='url('+JSON.stringify(url)+')';
      }else poster.append(el('span','cardDefaultText',name));
      scalable.append(poster);
      const text=el('div','cardText cardText-first cardTextCentered');const link=el('a','textActionButton',name);link.href=href;text.append(link);
      box.append(text,el('div','cardText cardText-secondary cardTextCentered',item.ProductionYear||'\u00a0'));
    }
    return row;
  }
  function discNative(target,items,ctx,title){
    const sources=discSources(target).filter(n=>typeof n.getItemsHtml==='function');
    // Prefer a real movie row; a compatible empty latest-movie row can also generate cards.
    sources.sort((a,b)=>Number(!!b.querySelector('.card[data-type="Movie"].portraitCard,.card[data-type="Movie"].overflowPortraitCard,.card[data-type="Movie"].mixedPortraitCard'))-Number(!!a.querySelector('.card[data-type="Movie"].portraitCard,.card[data-type="Movie"].overflowPortraitCard,.card[data-type="Movie"].mixedPortraitCard')));
    for(const node of sources){
      try{
        const html=node.getItemsHtml(items),template=el('template');if(typeof html!=='string')continue;
        template.innerHTML=html;const cards=Array.from(template.content.children);
        if(cards.length!==items.length||!cards.every((c,i)=>c.matches(discPortrait)&&c.querySelector('.cardBox')&&c.dataset.id?.replaceAll('-','').toLowerCase()===items[i].Id.replaceAll('-','').toLowerCase()))continue;
        const {row,track}=discShell(node,title,true);
        if(typeof track.refreshItems!=='function'||typeof track.pause!=='function'||typeof track.resume!=='function')continue;
        track.fetchData=()=>Promise.resolve(items);
        track.getItemsHtml=()=>html;
        row.dataset.renderer='native';return row;
      }catch{}
    }
    return null;
  }
  function discRenderOne(target,ctx,selection,i){
    if(!target||container()!==target||getContext()?.key!==ctx.key||(!layout?.enabled&&!target.querySelector('#'+SECTION)))return;
    const old=document.getElementById(discId(i));
    if(!layoutAllowed(discValue(i))){old?.remove();return;}
    if(!selection.items.length){old?.remove();return;}
    const signature=JSON.stringify([selection.title,selection.items.map(x=>[x.Id,x.Name,x.ImageTags?.Primary])]);
    if(old?.dataset.signature===signature&&old.parentElement===target&&old.dataset.renderer==='native'){discPlace(target,old,i);discStatus.stage='rendered';return;}
    const same=old?.dataset.signature===signature&&old.parentElement===target;
    if(same&&Date.now()<Number(old.dataset.nativeRetry||0)){discPlace(target,old,i);return;}
    const native=discNative(target,selection.items,ctx,selection.title);
    if(same&&!native){old.dataset.nativeRetry=String(Date.now()+3000);discPlace(target,old,i);return;}
    const row=discMark(native||discFallback(target,selection.items,ctx,selection.title),i);row.dataset.signature=signature;row.dataset.nativeRetry=String(Date.now()+3000);
    if(old?.parentElement===target)old.replaceWith(row);else{old?.remove();discPlace(target,row,i);}
    discPlace(target,row,i);discStatus.stage='rendered';discStatus.count=selection.items.length;
    if(native){const track=row.querySelector('.itemsContainer');Promise.resolve().then(()=>track.refreshItems()).then(()=>{if(row.isConnected)row.querySelector('[is="emby-scroller"]')?.scroller?.reload();}).catch(()=>{if(!row.isConnected)return;const fallback=discMark(discFallback(target,selection.items,ctx,selection.title),i);fallback.dataset.signature=signature;fallback.dataset.nativeRetry=String(Date.now()+3000);row.replaceWith(fallback);});}
  }
  function discRender(target,ctx,selection){
    if(!target||container()!==target||getContext()?.key!==ctx.key||!layout||(!layout.enabled&&!target.querySelector('#'+SECTION)))return;
    const rows=selection.rows.filter(r=>r.items.length);
    rows.forEach((r,i)=>discRenderOne(target,ctx,r,i));
    target.querySelectorAll('[data-discover-row]').forEach(n=>{if(Number(n.dataset.discoverRow)>=rows.length)n.remove();});
    discStatus.stage=rows.length?'rendered':'empty';discStatus.rows=rows.length;discStatus.count=rows.reduce((n,r)=>n+r.items.length,0);
  }
  function discNormalizeRows(rows){
    const seen=new Set(),titles=new Set();
    return rows.filter(r=>r&&typeof r.title==='string'&&Array.isArray(r.items)&&!titles.has(r.title)&&titles.add(r.title)).slice(0,3).map(r=>({title:r.title,items:normalize(r.items).filter(m=>!seen.has(m.Id.toLowerCase().replaceAll('-',''))&&seen.add(m.Id.toLowerCase().replaceAll('-','')))})).filter(r=>r.items.length);
  }
  async function discTick(){
    const ctx=getContext(),target=container(),key=ctx?.key||'';
    if(key!==discKey){if(discKey)discClear();discKey=key;discCache=null;discPending=null;discRetry=0;discRestored=false;discRevalidate=false;discRemove();}
    if(!isHomeRoute())discRemove();
    if(!ctx?.session||!hydrated||!layout)return;
    if(layout.enabled&&!layout.slots.some(v=>v?.startsWith('uniflix-discover'))){discRemove();return;}
    const clock=new Date(),offset=-clock.getTimezoneOffset();
    const day=[clock.getFullYear(),String(clock.getMonth()+1).padStart(2,'0'),String(clock.getDate()).padStart(2,'0')].join('-');
    if(!discRestored){discRestored=true;try{const saved=JSON.parse(sessionStorage.getItem(DISC_STORE)||'null');
      if(storageKey&&saved?.key===storageKey&&saved.offset===offset&&saved.day===day&&Date.now()>=saved.time&&Date.now()-saved.time<DISC_TTL&&Array.isArray(saved.rows)){discCache={...saved,rows:discNormalizeRows(saved.rows)};discRevalidate=true;discStatus.cacheHit=true;}else if(saved)discClear();
    }catch{discClear();}}
    if(discCache&&(Date.now()-discCache.time>=DISC_TTL||discCache.offset!==offset||discCache.day!==day)){discCache=null;discClear();}
    if(target&&discCache)discRender(target,ctx,discCache);
    const fresh=discCache&&Date.now()-discCache.time<DISC_TTL&&discCache.offset===offset&&discCache.day===day;
    if(fresh&&!discRevalidate)return;
    if(document.hidden||/login|selectserver|startup/i.test(location.hash.split('?')[0])||discPending||Date.now()<discRetry)return;
    if(target&&!discCache&&!document.getElementById(DISC)&&(layout.enabled||target.querySelector('#'+SECTION))){for(let i=0;i<3;i++){if(!layoutAllowed(discValue(i)))continue;const loading=discMark(discFallback(target,[],ctx,'À découvrir',true),i);discPlace(target,loading,i);}}
    const marker={};discPending=marker;discRevalidate=false;
    try{
      const url=new URL(ctx.endpoint);url.pathname=url.pathname.replace(/\/Items$/,'/Discover');url.searchParams.set('offsetMinutes',String(offset));
      const response=await fetch(url,{headers:{Authorization:'MediaBrowser Client="Discover", Device="Browser", DeviceId="Top10-Web", Version="3.1.1", Token='+JSON.stringify(ctx.session)},cache:'no-store',redirect:'error'});
      if(key!==discKey||getContext()?.key!==key)return;
      if(!response.ok){const err=new Error('HTTP '+response.status);err.status=response.status;throw err;}
      const value=await response.json();if(key!==discKey||getContext()?.key!==key)return;
      if(!Array.isArray(value.Rows))throw new Error('Invalid Discover response');
      discCache={rows:discNormalizeRows(value.Rows.map(r=>({title:r.Title,items:r.Items}))),time:Date.now(),offset,day:value.Date||day};discRetry=0;
      if(storageKey)try{const rows=discCache.rows.map(r=>({title:r.title,items:r.items.map(x=>({Id:x.Id,Type:x.Type,Name:x.Name,ServerId:x.ServerId,ImageTags:x.ImageTags?.Primary?{Primary:x.ImageTags.Primary}:undefined,PrimaryImageAspectRatio:x.PrimaryImageAspectRatio,ProductionYear:x.ProductionYear,MediaType:x.MediaType}))}));sessionStorage.setItem(DISC_STORE,JSON.stringify({...discCache,rows,key:storageKey}));}catch{}
      discRender(container(),ctx,discCache);
    }catch(error){if(key===discKey){discRetry=Date.now()+15000;discRevalidate=true;discStatus.stage='api-error';if([401,403].includes(error.status)||!discCache||Date.now()-discCache.time>=DISC_TTL){discCache=null;discClear();discRemove();}}}
    finally{if(discPending===marker)discPending=null;}
  }

  // Coalesce mutations without resetting the timer: a busy native home cannot starve this callback.
  function schedule(){if(scheduled)return;scheduled=true;setTimeout(()=>{scheduled=false;layoutTick().catch(()=>{});tick();discTick().catch(()=>{});},16);}
  new MutationObserver(schedule).observe(document.body,{childList:true,subtree:true,attributes:true,attributeFilter:['class','hidden','aria-hidden']});
  window.addEventListener('hashchange',schedule);
  window.addEventListener('top10-home-layout-saved',()=>{layoutNext=0;schedule();});
  window.addEventListener('top10-settings-saved',()=>{invalidate();schedule();});
  document.addEventListener('visibilitychange',schedule);
  setInterval(schedule,1000);schedule();
})();
