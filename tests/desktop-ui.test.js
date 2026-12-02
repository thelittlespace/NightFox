// Static smoke test for the real embedded UI source. No network or browser required.
const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const root=path.join(__dirname,'..');
const read=f=>fs.readFileSync(path.join(root,f),'utf8');
test('only NightFox runtime, five main routes and embedded resources',()=>{
 const html=read('launcher/ui/index.html'),js=read('launcher/ui/app.js'),host=read('launcher/ModernLauncher.cs'),build=read('scripts/build-launcher.ps1');
 const routes=[...html.matchAll(/data-page="([^"]+)"/g)].map(m=>m[1]).filter(x=>x!=='home');
 assert.deepEqual(routes,['graphics','storage','diagnostics','system']);
 assert.ok(!html.includes('VIP-Manager')&&!html.includes('Bibliothek'));
 for(const name of ['index.html','nebula.css','nightfox.css','icons.js','render-state.js','app.js']){
  assert.ok(host.includes('NightFox.Web.'+name));
  assert.ok(build.includes(name));
 }
 assert.ok(js.includes("btn('test-mfg'"));
 assert.ok(host.includes('upscaler-check --require-mfg --output 1920x1080'));
 assert.ok(host.includes("connect-src 'none'"));
 assert.ok(host.includes('core.NewWindowRequested'));
 assert.ok(host.includes('MfgProxy.Prepare(engine, here)'));
 assert.ok(host.includes('case "install-mfg"'));
});
test('frontend contains no remote URLs or arbitrary command endpoint',()=>{
 for(const file of ['index.html','nebula.css','nightfox.css','icons.js','render-state.js','app.js']){
  const content=read('launcher/ui/'+file);
  assert.ok(!/https?:\/\//.test(content),file);
 }
 const host=read('launcher/ModernLauncher.cs');
 assert.ok(host.includes('Unknown launcher action'));
 assert.ok(host.includes('!LocalPage(e.Source)'));
});

test('bridge requires explicit UI actions and an exact MFG test identity',()=>{
 const js=read('launcher/ui/app.js'),host=read('launcher/ModernLauncher.cs'),html=read('launcher/ui/index.html');
 assert.ok(html.includes('id="cancel-test"'));
 assert.ok(js.includes("send('option','framegen',el.dataset.mult==='2'?'1':el.dataset.mult)"));
 assert.ok(host.includes('testKey == TestIdentity(env)'));
 assert.ok(host.includes('File.GetLastWriteTimeUtc(Victory).Ticks'));
 assert.ok(host.includes('info.LastWriteTimeUtc.Ticks'));
 assert.ok(host.includes('diagnosticCancelled = true'));
 assert.ok(host.includes('Settings.Environment_(store, card, false)'));
});

test('all logical views render with a synthetic NightFox profile and escape log text',()=>{
 const elements=new Map();
 function el(id){if(!elements.has(id))elements.set(id,{id,innerHTML:'',textContent:'',className:'',hidden:false,disabled:false,scrollTop:0,dataset:{},classList:{toggle(){}},querySelectorAll(){return[]},contains(){return false},setAttribute(){},removeAttribute(){}});return elements.get(id);}
 const routes=['home','setup','graphics','upscaling','mfg','performance','system','storage','diagnostics'];
 const navs=['home','graphics','storage','diagnostics','system'].map(page=>({...el('nav-'+page),dataset:{page},textContent:page}));
 let received,posted=[];
 const document={getElementById:el,querySelectorAll:q=>q==='#nav button'?navs:[],querySelector:()=>el('refresh'),documentElement:{dataset:{}},addEventListener(){},activeElement:null};
 const window={chrome:{webview:{addEventListener:(name,fn)=>received=fn,postMessage:msg=>posted.push(JSON.parse(msg))}}};
 const code=['icons.js','render-state.js','app.js'].map(name=>read('launcher/ui/'+name)).join('\n')+'\nreturn {state,nav,render,send,discardExtra,openLog,cleanerSelect,cleanerSelection,openGraphics,selectGraphicsTab};';
 const ui=new Function('document','window','setTimeout',code)(document,window,()=>0);
 const option=(key,section,values,selected)=>({key,label:key,section,values,selected,names:values,live:false,hint:'test',enabled:true});
 const fixture={version:'test',engine:true,enginePath:'nightfox-engine.exe',gpu:'RTX 2070',vram:8,legacyRtx:true,game:'D:/game',gameReady:true,streamline:'D:/streamline',cache:'D:/cache',hags:1,mfgEnabled:true,mfgRequest:'6x',mfgMissing:null,canTest:true,dlssOff:false,loader:'WinMM',resolution:'1080p',dlss:'Balanced',framegen:'6x',profile:'1',installState:'Verifiziert',testState:'Nicht geprüft',status:'Ready',extra:'',busy:false,diagnosticBusy:false,logDir:'D:/logs',installLog:'OK',testLog:'not run',gameLog:'<script>test</script>',options:[option('resolution',0,['1080','1440'],'1080'),option('display',0,['fullscreen','windowed'],'fullscreen'),option('framegen',1,['0','1','3','4','5','6'],'6'),option('mfg_game_unlock',1,['0','1'],'1'),option('dlss',0,['off','balanced'],'balanced'),option('fps',2,['title','60'],'title'),option('profile',3,['1','2'],'1')]};
 received({data:JSON.stringify({type:'state',data:fixture})});
 for(const page of routes){ui.nav(page);assert.ok(el('page').innerHTML.length>100,page);assert.ok(!el('page').innerHTML.includes('<script>test</script>'),page);}
 ui.nav('graphics');assert.ok(el('page').innerHTML.includes('data-option="resolution"'));assert.ok(!el('page').innerHTML.includes('data-option="dlss"'));assert.ok(el('page').innerHTML.includes('role="tablist"'));
 ui.selectGraphicsTab('upscaling');assert.ok(el('page').innerHTML.includes('data-option="dlss"'));assert.ok(!el('page').innerHTML.includes('data-option="resolution"'));assert.ok(el('heading').textContent==='Grafik');
 ui.nav('mfg');el('main').scrollTop=123;ui.selectGraphicsTab('performance');assert.ok(el('page').innerHTML.includes('data-option="fps"'));ui.selectGraphicsTab('mfg');assert.ok(el('main').scrollTop===123);
 ui.nav('home');ui.openGraphics();assert.ok(ui.state.page==='mfg');assert.ok(el('page').innerHTML.includes('aria-labelledby="graphics-tab-mfg"'));
 ui.nav('diagnostics');assert.ok(el('page').innerHTML.includes('&lt;script&gt;test&lt;/script&gt;'));
 ui.nav('mfg');assert.ok(el('page').innerHTML.includes('data-mult="6"'));assert.ok(el('page').innerHTML.includes('GPU-Test starten'));
 ui.send('option','framegen','6');assert.deepEqual(posted.at(-1),{action:'option',key:'framegen',value:'6'});
 received({data:JSON.stringify({type:'state',data:{...fixture,busy:true,diagnosticBusy:true}})});assert.ok(!el('cancel-test').hidden);
 received({data:JSON.stringify({type:'state',data:fixture})});assert.ok(el('cancel-test').hidden);
 ui.nav('mfg');assert.ok(el('page').innerHTML.includes('data-action="configure-mfg"'));
 assert.ok(el('page').innerHTML.includes('Spiel-FG-Freigabe'));assert.ok(el('page').innerHTML.includes('Nicht belegt'));
 ui.send('configure-mfg');assert.deepEqual(posted.at(-1),{action:'configure-mfg',key:'',value:''});
 received({data:JSON.stringify({type:'state',data:{...fixture,gameFgUnlock:true,fgRequested:true,gameplay:{file:'nightfox-test.log',dlssEvaluations:200,presents:30,shown:60,multiplier:2,status:'0x0',moreFrames:true},motionEnabled:false}})});
 assert.ok(el('page').innerHTML.includes('Zusätzliche Frames gemeldet'));assert.ok(el('page').innerHTML.includes('Beim Start vorbereitet'));assert.ok(document.documentElement.dataset.motion==='off');
 ui.nav('system');el('extra').value='UNSAVED=1';ui.state.draftExtra='UNSAVED=1';ui.discardExtra();
 assert.ok(el('extra').value==='');assert.ok(ui.state.draftExtra===null);
 received({data:JSON.stringify({type:'state',data:{...fixture,probe:{requested:6,accepted:6,matched:38,status:'0x0'},testState:'Bestanden'}})});
 ui.nav('mfg');assert.ok(el('page').innerHTML.includes('38 / min. 30'));assert.ok(el('page').innerHTML.includes('data-log-link="test"'));
 ui.openLog('test');assert.ok(ui.state.page==='diagnostics'&&ui.state.logTab==='test');assert.ok(el('page').innerHTML.includes('not run'));
 received({data:JSON.stringify({type:'state',data:{...fixture,framegenProblem:'Missing SDK'}})});
 ui.nav('home');const before=posted.length;ui.send('play');assert.ok(ui.state.page==='mfg'&&posted.length===before);
 const scan={complete:true,scanId:'fixture-scan',scannedAt:new Date(Date.now()-1000).toISOString(),expiresAt:new Date(Date.now()+300000).toISOString(),items:[{id:'one',path:'D:/logs/old.log',category:'logs',bytes:4096,modified:'2026-01-01',reason:'old'},{id:'two',path:'D:/mfg/old.part',category:'downloads',bytes:8192,modified:'2026-01-01',reason:'old'}]};
 received({data:JSON.stringify({type:'state',data:{...fixture,cleaner:{scan}}})});
 ui.nav('storage');assert.ok(el('page').innerHTML.includes('data-cleaner-id="one"'));assert.ok(ui.cleanerSelection().items.length===0);
 ui.cleanerSelect('all');assert.ok(ui.cleanerSelection().bytes===12288);
 ui.cleanerSelect('none');assert.ok(ui.cleanerSelection().items.length===0);
 ui.cleanerSelect('item','two',true);assert.ok(ui.cleanerSelection().bytes===8192);
 received({data:JSON.stringify({type:'state',data:{...fixture,cleaner:{scan:{...scan,scanId:'new'}}}})});
 assert.ok(ui.cleanerSelection().items.length===0);
});

test('page scroller is bounded and navigation restores scroll position',()=>{
 const html=read('launcher/ui/index.html'),css=read('launcher/ui/nightfox.css'),nebula=read('launcher/ui/nebula.css'),js=read('launcher/ui/app.js');
 assert.ok(html.includes('id="main" tabindex="0"'));
 assert.ok(/\.workspace\s*\{[^}]*height:100%[^}]*overflow:hidden/.test(css));
 assert.ok(/#main\s*\{[^}]*flex:1 1 0px[^}]*height:0[^}]*min-height:0[^}]*overflow-y:scroll/.test(css));
 assert.ok(!nebula.includes('align-self:start'));
 assert.ok(js.includes('state.scrollByPage[state.page]'));
 assert.ok(js.includes('state.lastBody!==body'));
});

test('native startup hides legacy controls and waits for a painted desktop',()=>{
 const launcher=read('launcher/Launcher.cs'),host=read('launcher/ModernLauncher.cs'),js=read('launcher/ui/app.js');
 assert.ok(launcher.includes('shell.Visible = nativeOnly || playAtOnce'));
 assert.ok(launcher.includes('PrepareStartupSurface();'));
 assert.ok(host.includes('class StartupSurface'));
 const motion=read('launcher/LogoMotion.cs'),css=read('launcher/ui/nightfox.css'),build=read('scripts/build-launcher.ps1');
 assert.ok(host.includes('animatedLogo.Frame(clock.Elapsed.TotalSeconds, true)'));
 assert.ok(!host.includes('g.RotateTransform'));
 assert.ok(!css.includes('nightfox-turn'));
 assert.ok(motion.includes('p.tip')&&motion.includes('p.tail')&&motion.includes('blink'));
 assert.ok(motion.includes('starA')&&motion.includes('starB'));
 assert.ok(motion.includes('u < .08f || u > .92f'));
 assert.ok(motion.includes('if (!animate)'));
 assert.ok(build.includes('LogoMotion.cs'));
 assert.ok(launcher.includes('SystemParametersInfo(0x1042'));
 assert.ok(host.includes('!modernPainted'));
 assert.ok(host.includes('startup.Visible = false;'));
 assert.ok(host.includes('startup.ShowFailure'));
 assert.ok(js.includes("action:'ui-painted'"));
 assert.ok(js.includes('window.requestAnimationFrame(()=>window.requestAnimationFrame(painted))'));
});

test('QoL: verified cache invalidation, bounded diagnostic cancellation and unsaved edits',()=>{
 const launcher=read('launcher/Launcher.cs'),host=read('launcher/ModernLauncher.cs'),js=read('launcher/ui/app.js');
 assert.ok(launcher.includes('File.Replace(temp, path, null)'));
 assert.ok(launcher.includes('stopRequested != null && stopRequested()'));
 assert.ok(host.includes('verifiedCacheStamp != CacheStamp()'));
 assert.ok(host.includes('diagnosticRefresh.Interval = 900'));
 assert.ok(host.includes('identity = TestIdentity(env)'));
 assert.ok(host.includes('case "ui": file = Path.Combine(Store.LogDir, "launcher-ui.log")'));
 assert.ok(host.includes('Clipboard.SetText(excerpt)'));
 assert.ok(js.includes('extraDirty()'));
 assert.ok(js.includes('data-discard-extra'));
 assert.ok(js.includes("action==='copy-log'?state.logTab"));
});

test('preparation window has real measured progress and cancellable scrollable details',()=>{
 const launcher=read('launcher/Launcher.cs');
 assert.ok(launcher.includes('class LoadingForm : ResponsiveForm'));
 assert.ok(launcher.includes('class LaunchProgress : Control'));
 assert.ok(launcher.includes('100L * Math.Min(done, total) / total'));
 assert.ok(launcher.includes('detail.ReadOnly = true; detail.ScrollBars = ScrollBars.Vertical'));
 assert.ok(launcher.includes('cancellationSent'));
 assert.ok(launcher.includes('p.CancelOutputRead(); p.CancelErrorRead()'));
});

test('GPU readiness uses the native classification and exposes invalid stored requests',()=>{
 const launcher=read('launcher/Launcher.cs'),host=read('launcher/ModernLauncher.cs'),js=read('launcher/ui/app.js');
 assert.ok(launcher.includes('public int ConsumerRtxSeries'));
 assert.ok(launcher.includes('bool nativeTwo = fg == "1" && card.NativeDlssFg'));
 assert.ok(launcher.includes('env.Remove("VICTORY_MFG_WINMM_PROXY")'));
 assert.ok(launcher.includes('string fgProblem = prepareOnly ? null : Settings.FrameGenerationProblem'));
 assert.ok(host.includes('nativeDlssFg = card.NativeDlssFg'));
 assert.ok(host.includes('framegenProblem = fgProblem'));
 assert.ok(js.includes('if(d.framegenProblem)pendingReasons.push(d.framegenProblem)'));
});

test('preparation cancellation and strict probe evidence are bounded and honest',()=>{
 const launcher=read('launcher/Launcher.cs'),host=read('launcher/ModernLauncher.cs'),js=read('launcher/ui/app.js');
 assert.ok(launcher.includes('loading.Skipped += delegate { skipWarm = true; }'));
 assert.ok(launcher.includes('delegate { return cancelled || skipWarm; }'));
 assert.ok(launcher.includes('drain.ElapsedMilliseconds < 5000'));
 assert.ok(launcher.includes('class MfgProbeReport'));
 assert.ok(host.includes('tested == 0 && report != null && report.Evidence && identity == TestIdentity(env)'));
 assert.ok(js.includes("metric('Akzeptiert',d.probe.accepted+'×')"));
});

test('storage cleaner uses only native scan IDs, scoped file handles and idle guard',()=>{
 const launcher=read('launcher/Launcher.cs'),host=read('launcher/ModernLauncher.cs'),cleaner=read('launcher/StorageCleaner.cs'),js=read('launcher/ui/app.js');
 assert.ok(host.includes('StorageCleaner.EngineRunning()'));
 assert.ok(host.includes('BeginCleaner(action == "cleaner-delete", key, selected)'));
 assert.ok(host.includes('cleanerBusy || diagnosticBusy'));
 assert.ok(launcher.includes('if (diagnosticBusy || cleanerBusy) return'));
 assert.ok(!launcher.includes('old.Length - 7'));
 assert.ok(cleaner.includes('fresh.digest != original.digest'));
 assert.ok(cleaner.includes('fresh.parents != original.parents'));
 assert.ok(cleaner.includes('SetFileInformationByHandle(handle, 4, ref yes, 1)'));
 assert.ok(!cleaner.includes('File.Delete('));
 assert.ok(cleaner.includes('auditFile.Flush(true)'));
 assert.ok(cleaner.includes('drive.DriveFormat'));
 assert.ok(js.includes('r.auditPath'));
 assert.ok(cleaner.includes('CacheUsage InspectCache()'));
 assert.ok(cleaner.includes('timer.ElapsedMilliseconds >= 2500'));
 assert.ok(js.includes('scan?.cacheUsage||c.result?.cacheUsage'));
 assert.ok(js.includes('JSON.stringify(selection.items.map(x=>x.id))'));
});

test('graphics tabs use a single horizontal accessible tab list and keep the main scroll area',()=>{
 const html=read('launcher/ui/index.html'),js=read('launcher/ui/app.js'),css=read('launcher/ui/nightfox.css');
 assert.ok(html.includes('data-page="graphics" data-graphics-root="1"'));
 assert.ok(js.includes("Object.freeze(['setup','graphics','upscaling','mfg','performance'])"));
 assert.ok(js.includes('role="tablist"')&&js.includes('aria-orientation="horizontal"')&&js.includes('role="tabpanel"'));
 assert.ok(js.includes("e.key==='ArrowRight'")&&js.includes("e.key==='ArrowLeft'"));
 assert.ok(/\.graphics-tabs\s*\{[^}]*flex-wrap:nowrap[^}]*overflow-x:auto[^}]*overflow-y:hidden/.test(css));
 assert.ok(js.includes('state.graphicsTab=next'));
});

test('MFG configuration is shared by gameplay and probe, and visuals distinguish actual log evidence',()=>{
 const launcher=read('launcher/Launcher.cs'),host=read('launcher/ModernLauncher.cs'),js=read('launcher/ui/app.js'),css=read('launcher/ui/nightfox.css');
 assert.ok(launcher.includes('WritePrivateProfileStringW("Compatibility", "GpuNameOverride"'));
 assert.ok(launcher.includes('RTX_MFG_CONFIG_PATH')&&launcher.includes('MfgProxy.ConfigureLaunch(store, card, launchEnv'));
 assert.ok(host.includes('MfgProxy.ConfigureLaunch(store, card, probeEnv'));
 assert.ok(host.includes('case "configure-mfg"')&&host.includes('Settings.GameFgUnlock(store, card)'));
 assert.ok(js.includes("btn('configure-mfg'")&&js.includes('function gameplayPanel(d)'));
 assert.ok(js.includes("root.animate([{opacity:.55},{opacity:1}]")&&js.includes('!same&&d.motionEnabled!==false'));
 assert.ok(css.includes('html[data-motion=off]'));
});
