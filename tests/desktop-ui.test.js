// Static smoke test for the real embedded UI source. No network or browser required.
const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const root=path.join(__dirname,'..');
const read=f=>fs.readFileSync(path.join(root,f),'utf8');
test('only NightFox runtime, all seven routes and embedded resources',()=>{
 const html=read('launcher/ui/index.html'),js=read('launcher/ui/app.js'),host=read('launcher/ModernLauncher.cs'),build=read('scripts/build-launcher.ps1');
 const routes=[...html.matchAll(/data-page="([^"]+)"/g)].map(m=>m[1]).filter(x=>x!=='home');
 assert.deepEqual(routes,['setup','graphics','mfg','performance','system','diagnostics']);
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
