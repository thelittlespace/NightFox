// Real browser regression for the embedded desktop UI (no game or GPU).
// Run: node tests/desktop-layout-browser.js
// NIGHTFOX_BROWSER may point to a compatible Chromium/Edge executable.
const fs=require('node:fs');
const os=require('node:os');
const path=require('node:path');
const {spawnSync}=require('node:child_process');
const {pathToFileURL}=require('node:url');
const root=path.join(__dirname,'..'),ui=path.join(root,'launcher','ui');
const read=name=>fs.readFileSync(path.join(ui,name),'utf8');
const candidates=[process.env.NIGHTFOX_BROWSER,
 process.env['ProgramFiles(x86)']&&path.join(process.env['ProgramFiles(x86)'],'Microsoft','Edge','Application','msedge.exe'),
 process.env.ProgramFiles&&path.join(process.env.ProgramFiles,'Microsoft','Edge','Application','msedge.exe'),
 process.env.ProgramFiles&&path.join(process.env.ProgramFiles,'Google','Chrome','Application','chrome.exe'),
 '/usr/bin/chromium','/usr/bin/google-chrome'].filter(Boolean);
const executable=candidates.find(file=>fs.existsSync(file));
if(!executable)throw Error('Chromium/Edge not found. Set NIGHTFOX_BROWSER.');
const option=(key,section,values,selected)=>({key,label:key,section,values,selected,names:values,live:false,enabled:true,hint:'Long technical explanation. '.repeat(130)});
const fixture={version:'layout-test',engine:true,enginePath:'C:/NightFox/nightfox-engine.exe',gpu:'NVIDIA GeForce RTX 2070',vram:8,legacyRtx:true,nativeDlssFg:false,game:'C:/Games/OwnCopy',gameReady:true,streamline:'C:/SDK/Streamline/bin/x64',cache:'C:/NightFox/cache',hags:1,mfgEnabled:true,mfgRequest:'6x',mfgMissing:null,canTest:true,dlssOff:false,loader:'WinMM',resolution:'1080p',dlss:'Balanced',framegen:'6x',profile:'1',installState:'Verifiziert',testState:'Nicht geprüft',status:'Bereit',extra:'',busy:false,diagnosticBusy:false,logDir:'C:/NightFox/logs',installLog:'verified',testLog:'GPU test result\n'.repeat(120),gameLog:'<script>not executable</script>\n'.repeat(180),options:[
 option('resolution',0,['1080','1440'],'1080'),option('display',0,['fullscreen','windowed'],'fullscreen'),option('dlss',0,['off','balanced'],'balanced'),
 option('mfg_unlocker',1,['0','1'],'1'),option('mfg_loader',1,['winmm','direct'],'winmm'),option('mfg_game_unlock',1,['0','1'],'1'),option('framegen',1,['0','1','3','4','5','6','fsr','lossless'],'6'),
 option('fps',2,['title','60'],'title'),option('vram',2,['auto','8'],'auto'),option('textures',2,['auto','sharp'],'auto'),option('water',2,['light','nopatches'],'light'),option('ambient',2,['0.8','1.0'],'0.8'),
 option('profile',3,['1','2'],'1'),option('priority',3,['normal','high'],'normal'),option('build',3,['release','diag'],'release'),option('log',3,['full','warn'],'full')]};
const scripts=[];
let child=read('index.html').replace(/<link rel="stylesheet" href="\/([^"]+)">/g,(_,name)=>'<style>'+read(name)+'</style>')
 .replace(/<script src="\/([^"]+)" defer><\/script>/g,(_,name)=>{scripts.push(read(name));return '';});
const mock="let listener;window.__posted=[];window.chrome=window.chrome||{};Object.defineProperty(window.chrome,'webview',{value:{postMessage(msg){window.__posted.push(JSON.parse(msg));},addEventListener(name,fn){listener=fn;}}});window.__deliver=data=>listener({data:JSON.stringify({type:'state',data})});";
child=child.replace('</body>','<script>'+mock+'</script>'+scripts.map(s=>'<script>'+s+'</script>').join('')+'</body>');
// Use real branding files without contacting any external host.
for(const [url,file] of [['/icon.png','icon.png'],['/logo.png','nightfox.png'],['/favicon.ico','favicon.ico']]){
 const asset=pathToFileURL(path.join(root,'branding',file)).href;
 child=child.split('"'+url+'"').join('"'+asset+'"');
}
const literal=v=>JSON.stringify(v).replace(/</g,'\\u003c');
async function browserTest(child,fixture){
 const assert=(value,message)=>{if(!value)throw Error(message);};
 const sizes=[[1280,800],[1024,640],[800,500],[640,420],[480,340],[360,280]];
 const routes=['home','setup','graphics','upscaling','mfg','performance','system','storage','diagnostics'];
 async function check(width,height){
  const frame=document.createElement('iframe');frame.style.cssText='position:absolute;left:0;top:0;border:0;width:'+width+'px;height:'+height+'px';
  const loaded=new Promise(resolve=>frame.onload=resolve);frame.srcdoc=child;document.body.append(frame);await loaded;
  try{
   const w=frame.contentWindow,d=w.document,main=d.getElementById('main'),footer=d.querySelector('.launchbar'),header=d.querySelector('.topbar');
   const label=width+'x'+height;w.__deliver(fixture);
   for(const route of routes){w.nav(route);assert(d.getElementById('page').innerHTML.length>100,label+' empty '+route);}
   assert(d.querySelectorAll('#nav button').length===5,label+' main navigation not consolidated');
   w.nav('graphics');const tabs=d.getElementById('graphics-tabs');
   assert(tabs&&tabs.querySelectorAll('[role=tab]').length===5,label+' missing graphics tabs');
   assert(d.querySelector('#nav [data-page=graphics]').getAttribute('aria-current')==='page',label+' graphics parent not active');
   assert(d.querySelector('[data-option=resolution]')&&!d.querySelector('[data-option=dlss]'),label+' display/upscaling not separated');
   const displayTab=d.getElementById('graphics-tab-graphics');
   displayTab.focus({preventScroll:true});displayTab.dispatchEvent(new w.KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}));
   assert(d.querySelector('[data-option=dlss]')&&!d.querySelector('[data-option=resolution]'),label+' keyboard tab navigation failed');
   assert(d.activeElement.id==='graphics-tab-upscaling',label+' active tab lost focus');
   d.getElementById('graphics-tab-performance').click();
   assert(d.querySelector('[data-option=fps]')&&!d.querySelector('[data-option=dlss]'),label+' inactive tab content leaked');
   const rail=d.getElementById('graphics-tabs'),last=d.getElementById('graphics-tab-performance');
   assert(last.getBoundingClientRect().right<=rail.getBoundingClientRect().right+1,label+' selected tab not visible');
   w.nav('home');d.querySelector('#nav [data-page=graphics]').click();
   assert(d.querySelector('[data-option=fps]'),label+' graphics tab selection not remembered');
   d.getElementById('graphics-tab-mfg').click();const detail=d.getElementById('detail-framegen');assert(detail,label+' missing details');detail.open=true;
   assert(d.querySelector('[data-action=configure-mfg]'),label+' missing quick MFG profile');
   assert(d.querySelector('[data-option=mfg_game_unlock]'),label+' missing FG compatibility setting');
   assert(d.querySelector('.evidence-panel'),label+' missing gameplay evidence');
   const page=d.getElementById('page'),end=page.lastElementChild;
   if(height>300){
    assert(main.clientHeight>0,label+' zero main height');
    assert(main.getBoundingClientRect().top>=header.getBoundingClientRect().bottom-1,label+' header overlap');
    assert(main.getBoundingClientRect().bottom<=footer.getBoundingClientRect().top+1,label+' footer overlap');
    assert(main.scrollHeight>main.clientHeight,label+' main is not scrollable');
    assert(main.scrollWidth<=main.clientWidth+1,label+' horizontal overflow');
    const footerBefore=footer.getBoundingClientRect().top,headerBefore=header.getBoundingClientRect().top;
    main.scrollTop=main.scrollHeight;
    const bottom=main.scrollTop;
    assert(bottom>0,label+' scrollTop not moving');
    assert(end.getBoundingClientRect().bottom<=main.getBoundingClientRect().bottom+1,label+' bottom content clipped');
    assert(Math.abs(footer.getBoundingClientRect().top-footerBefore)<1,label+' moving footer');
    assert(Math.abs(header.getBoundingClientRect().top-headerBefore)<1,label+' moving header');
    assert(footer.getBoundingClientRect().bottom<=height+1,label+' play footer offscreen');
    main.focus({preventScroll:true});assert(d.activeElement===main,label+' scroller not keyboard focusable');
    w.nav('home');w.nav('mfg');assert(d.getElementById('detail-framegen').open,label+' lost expanded detail');
    assert(Math.abs(main.scrollTop-bottom)<=2,label+' lost scroll on navigation');
    w.__deliver({...fixture,status:'Updated'});assert(Math.abs(main.scrollTop-bottom)<=2,label+' lost scroll on refresh');
   }else{
    const doc=d.scrollingElement;assert(doc.scrollHeight>doc.clientHeight,label+' fallback not scrollable');
    doc.scrollTop=doc.scrollHeight;assert(doc.scrollTop>0,label+' document did not scroll');
    assert(footer.getBoundingClientRect().bottom<=height+1,label+' fallback footer inaccessible');
   }
   w.nav('system');const editor=d.getElementById('extra');editor.value='UNSAVED=1';editor.dispatchEvent(new w.Event('input',{bubbles:true}));d.querySelector('[data-discard-extra]').click();assert(d.getElementById('extra').value==='',label+' discard left stale text');
   w.nav('storage');
   const now=Date.now(),scan={complete:true,scanId:'browser-fixture',scannedAt:new Date(now-1000).toISOString(),expiresAt:new Date(now+300000).toISOString(),items:[
    {id:'old-log',category:'logs',path:'C:/NightFox/logs/nightfox-20261001-120000.log',bytes:4096,modified:'2026-10-01',reason:'old'},
    {id:'old-part',category:'downloads',path:'C:/NightFox/mfg-unlocker/v1.7.2/.mfg-123/MFGUnlocker-v1.7.2.zip.part',bytes:8192,modified:'2026-10-01',reason:'partial'}],
    volumes:[{known:true,total:107374182400,available:53687091200,drive:'C:',path:'C:/NightFox/logs'}]};
   w.__deliver({...fixture,cleaner:{scan}});
   assert(d.querySelectorAll('[data-cleaner-id]').length===2,label+' missing cleaner rows');
   assert(!d.querySelector('[data-cleaner-id]:checked'),label+' unsafe default selection');
   assert(d.querySelector('[data-action=cleaner-delete]').disabled,label+' empty selection delete enabled');
   d.querySelector('[data-cleaner-id=old-part]').click();
   assert(d.querySelector('[data-cleaner-id=old-part]').checked,label+' checkbox lost after render');
   assert(!d.querySelector('[data-action=cleaner-delete]').disabled,label+' valid selection disabled');
   if(height>300){
    main.scrollTop=main.scrollHeight;
    assert(d.querySelector('[data-action=cleaner-delete]').getBoundingClientRect().bottom<=main.getBoundingClientRect().bottom+1,label+' cleaner delete unreachable');
    assert(main.scrollWidth<=main.clientWidth+1,label+' cleaner horizontal overflow');
   }
   d.querySelector('[data-action=cleaner-delete]').click();
   const request=w.__posted[w.__posted.length-1];
   assert(request.action==='cleaner-delete'&&request.key==='browser-fixture'&&request.value==='["old-part"]',label+' cleaner request is not ID-scoped');
   w.__deliver({...fixture,cleaner:{scan:{...scan,scanId:'new-fixture'}}});
   assert(!d.querySelector('[data-cleaner-id]:checked'),label+' stale selection survived new scan');
   w.__deliver({...fixture,cleaner:{scan:{...scan,expiresAt:new Date(now-1).toISOString()}}});
   assert(d.querySelector('[data-action=cleaner-delete]').disabled&&d.querySelector('[data-cleaner-id=old-part]').disabled,label+' expired scan still actionable');
   w.__deliver(fixture);
   w.nav('diagnostics');const log=d.getElementById('log-view');
   assert(log.textContent.includes('<script>not executable</'+'script>'),label+' log text missing');
   assert(!log.querySelector('script'),label+' unescaped log');
   d.querySelector('[data-log=test]').click();assert(d.getElementById('log-view').textContent.includes('GPU test result'),label+' log selection failed');
  }finally{frame.remove();}
 }
 try{
  for(const [w,h] of sizes)await check(w,h);
  document.body.dataset.result='pass';document.getElementById('result').textContent='Six real Chromium viewport cases passed.';
 }catch(error){document.body.dataset.result='fail';document.getElementById('result').textContent=String(error.stack||error);}
}
const testPage='<!doctype html><meta charset="utf-8"><body data-result="running"><pre id="result">running</pre><script>('+
 browserTest.toString()+')('+literal(child)+','+literal(fixture)+');</script></body>';
const temp=fs.mkdtempSync(path.join(os.tmpdir(),'nightfox-browser-'));
try{
 const file=path.join(temp,'test.html');
 fs.writeFileSync(file,testPage);
 const args=['--headless=new','--disable-gpu','--disable-background-networking','--disable-extensions','--no-first-run','--no-default-browser-check','--user-data-dir='+path.join(temp,'profile'),'--virtual-time-budget=20000','--dump-dom',pathToFileURL(file).href];
 if(process.platform!=='win32'&&process.getuid?.()===0)args.unshift('--no-sandbox');
 const result=spawnSync(executable,args,{encoding:'utf8',timeout:60000,maxBuffer:16*1024*1024});
 if(result.error||result.status!==0)throw Error('Browser test could not run: '+(result.error||result.stderr.slice(-1000)));
 if(!result.stdout.includes('data-result="pass"'))throw Error('Browser layout failed: '+(result.stdout.match(/<pre id="result">([\s\S]*?)<\/pre>/)?.[1]||result.stdout.slice(-600)));
 console.log('NightFox browser layout passed at all six viewport sizes.');
}finally{fs.rmSync(temp,{recursive:true,force:true,maxRetries:5,retryDelay:200});}
