(() => {
  'use strict';
  const KEY = '__localTop10v1';
  if (window[KEY]) return;
  window[KEY] = true;
  const diagnostics = window.__localTop10Status = { stage: 'script-loaded', version: '1.3.8.0' };
  const SECTION = 'local-top10-section', TTL = 60 * 1000;
  const css = `
    #${SECTION} { margin: 1.4em 0 2em; color: inherit; }
    #${SECTION} .lt10-head { display:flex; align-items:center; justify-content:space-between; padding:0 3.3%; gap:1em; }
    #${SECTION} h2 { margin:0 0 .45em; font-size:1.55em; font-weight:700; }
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
    #${SECTION} .lt10-controls button { border:0; border-radius:50%; width:35px; height:35px; background:#8883; color:inherit; font-size:24px; cursor:pointer; }
    @media (max-width:600px) { #${SECTION} .lt10-card { flex-basis:170px; } #${SECTION} .lt10-rank { -webkit-text-stroke:2px rgba(160,160,160,.8); } #${SECTION} h2 {font-size:1.25em;} }
    @media (prefers-reduced-motion:reduce) { #${SECTION} .lt10-poster {transition:none;} }
  `;
  const style = document.createElement('style'); style.id='local-top10-style'; style.textContent=css; document.head.append(style);
  let cache=null, pending=null, retryAt=0, generation=0, currentKey='', scheduled=false;
  let lastSession = null, lastUser = null, sessionGeneration = 0;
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
    return {api,user,key,endpoint:expected};
  }
  async function getRanking(ctx) {
    const api=ctx.api;
    if (typeof api.accessToken === 'function') {
      const session=api.accessToken();
      if(session) {
        const url=ctx.endpoint;
        const response=await fetch(url,{headers:{Authorization:'MediaBrowser Client="Top10", Device="Browser", DeviceId="Top10-Web", Version="1.3.8", Token='+JSON.stringify(session)},cache:'no-store',redirect:'error'});
        if(!response.ok) throw new Error('HTTP '+response.status);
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
    const head=el('div','lt10-head'); head.append(el('h2','', title));
    const controls=el('div','lt10-controls');
    const track=el('div','lt10-track'); track.setAttribute('role','list');
    for(const [direction,label,arrow] of [[-1,'Précédent','‹'],[1,'Suivant','›']]) {
      const button=el('button','',arrow); button.type='button';button.setAttribute('aria-label',label);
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
  function render(target,ctx,items,title='Top 10',empty='Aucun film classé.'){
    if(!target.isConnected || container()!==target || getContext()?.key!==ctx.key)return;
    const old=document.getElementById(SECTION);
    
    const signature=JSON.stringify([title,empty,items.map(x=>[x.Id,x.Name,x.ImageTags?.Primary])]);
    if(old?.parentElement===target && old.dataset.owner===ctx.key && old.dataset.signature===signature)return;
    old?.remove();const row=makeRow(items,ctx,title,empty);row.dataset.signature=signature;
    // As a separate row between the first native section and the rest, without changing native content.
    const first=Array.from(target.children).find(x=>x.classList.contains('verticalSection') && x.getClientRects().length && x.children.length);
    if(first)first.after(row);else target.prepend(row);
  }
  async function tick(){
    let ctx,target;
    try {ctx=getContext();target=container();} catch (error) { diagnostics.stage='context-error';diagnostics.error=String(error?.name||'Error');return; }
    const nextKey=ctx?.key||'';
    if(nextKey!==currentKey){currentKey=nextKey;invalidate();}
    // Native menus can temporarily hide the home tree with aria-hidden. Keep the existing row mounted until the actual route changes.
    if(!target&&!isHomeRoute())document.getElementById(SECTION)?.remove();
    if(!ctx){diagnostics.stage='waiting-for-api-client';return;}
    // Cache belongs only to the current authenticated session, never to persistent browser storage.
    const fresh=cache && Date.now()-cache.time<TTL;
    if(target&&fresh){
      render(target,ctx,cache.items,cache.title,cache.empty);
      diagnostics.stage='rendered';diagnostics.count=cache.items.length;
      return;
    }
    // Prefetch while navigating, so the ranking is normally ready before the home DOM exists.
    // Avoid network requests in hidden tabs or on the login screen.
    if(document.hidden||/login|selectserver|startup/i.test(location.hash.split('?')[0]))return;
    if(fresh)return;
    if(target&&!document.getElementById(SECTION)){
      const loading=makeRow([],ctx,'Top 10','Chargement du classement…');
      loading.dataset.signature='loading';target.prepend(loading);
    }
    if(pending||Date.now()<retryAt)return;
    const g=generation,marker={};pending=marker;diagnostics.stage='requesting-ranking';
    const started=performance.now();
    try{
      const result=await getRanking(ctx);
      if(g!==generation||getContext()?.key!==ctx.key)return;
      if(!Array.isArray(result?.Items))throw new Error('Invalid Top10 response');
      const seen=new Set();const items=result.Items.filter(x=>x.Type==='Movie'&&/^[a-f0-9-]{32,36}$/i.test(x.Id||'')&&!seen.has(x.Id)&&seen.add(x.Id)).slice(0,50);
      cache={items,title:result.Title||'Top 10',empty:result.EmptyMessage||'Aucun film classé.',time:Date.now()};
      retryAt=0;diagnostics.apiMs=Math.round(performance.now()-started);delete diagnostics.error;
      const active=container();
      if(active){render(active,ctx,items,cache.title,cache.empty);diagnostics.stage='rendered';diagnostics.count=items.length;}
      else diagnostics.stage='prefetched';
    }catch(error){
      if(g===generation){retryAt=Date.now()+30000;cache=null;diagnostics.stage='api-error';diagnostics.error=String(error?.status||error?.message||error);
        const active=container();if(active)render(active,ctx,[],'Top 10','Classement momentanément indisponible.');
        console.warn('[Local Top10] Ranking unavailable',error);}
    }finally{if(pending===marker)pending=null;}
  }
  function invalidate(){generation++;cache=null;pending=null;retryAt=0;document.getElementById(SECTION)?.remove();}
  // Coalesce mutations without resetting the timer: a busy native home cannot starve this callback.
  function schedule(){if(scheduled)return;scheduled=true;setTimeout(()=>{scheduled=false;tick();},16);}
  new MutationObserver(schedule).observe(document.body,{childList:true,subtree:true,attributes:true,attributeFilter:['class','hidden','aria-hidden']});
  window.addEventListener('hashchange',schedule);
  window.addEventListener('top10-settings-saved',()=>{invalidate();schedule();});
  document.addEventListener('visibilitychange',schedule);
  setInterval(schedule,1000);schedule();
})();
