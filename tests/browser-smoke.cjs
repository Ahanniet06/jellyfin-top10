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
    await page.reload();
    await page.locator('#local-top10-section').waitFor({state:'visible',timeout:45000});
    await page.waitForFunction(()=>window.__localTop10Status?.stage==='rendered',{},{timeout:30000});
    console.log('PASS: section visible after reload');
  } catch(e) {
    console.log('Browser diagnostics', await page.evaluate(()=>({url:location.href,status:window.__localTop10Status,containers:document.querySelectorAll('.homeSectionsContainer').length,main:Array.from(document.querySelectorAll('main,#homeTab,#indexPage,.homePage')).map(n=>({tag:n.tagName,id:n.id,classes:n.className})),body:document.body.innerText.slice(0,1000)})).catch(()=>null));
    throw e;
  } finally { await browser.close(); }
})().catch(err=>{console.error(err.message);process.exitCode=1;});
