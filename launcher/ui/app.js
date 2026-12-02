'use strict';
// A single local runtime. The native host is authoritative for all actions.
const bridge=window.chrome?.webview;
const pages={home:['Launcher','Deine Runtime. Ein klarer Start.','home'],setup:['Einrichtung','Spielpfad, Runtime und NVIDIA Streamline verwalten.','setup'],graphics:['Grafik','Auflösung, Darstellung und DLSS.','system'],mfg:['Frame Generation','MFG Unlocker, Ladeweg und tatsächliche Ausgabe prüfen.','profiles'],performance:['Leistung','Rendering, Videospeicher und Bildqualität.','live'],system:['System & Profile','Spielerprofile, Prozesspriorität und erweiterte Optionen.','settings'],diagnostics:['Diagnose','Lokale Protokolle, Installation und GPU-Test.','logs']};
const state={page:'home',data:null,pending:false};
const $=id=>document.getElementById(id);
function esc(v){return String(v??'').replace(/[&<>"']/g,x=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[x]));}
function btn(action,label,icon='',primary=false,disabled=false){return '<button data-action="'+esc(action)+'" class="'+(primary?'primary':'quiet')+'" '+(disabled?'disabled':'')+'>'+(icon?nebulaIcon(icon):'')+esc(label)+'</button>';}
function nav(page){state.page=Object.hasOwn(pages,page)?page:'home';document.documentElement.dataset.page=state.page;render();}
function send(action,key='',value=''){if(!bridge||state.pending)return;state.pending=true;setBusy();bridge.postMessage(JSON.stringify({action,key,value}));}
function setBusy(){document.querySelectorAll('button[data-action],select,textarea').forEach(el=>{if(state.pending){el.dataset.wasDisabled=el.disabled?'1':'0';el.disabled=true;}});}
function row(label,value,cls=''){return '<div class="checkrow"><span>'+esc(label)+'</span><span class="checkstate '+cls+'">'+esc(value)+'</span></div>';}
function metric(label,value,cls=''){return '<div class="metric"><small>'+esc(label)+'</small><strong class="'+cls+'">'+esc(value)+'</strong></div>';}
function pathCard(title,path,action,desc){return '<div class="panel"><div class="pathrow"><div><h2>'+esc(title)+'</h2><p>'+esc(desc)+'</p></div>'+btn(action,'Auswählen','setup')+'</div><div class="path">'+esc(path||'Nicht eingerichtet')+'</div></div>';}
function option(o){return '<div class="option"><div><label for="opt-'+esc(o.key)+'">'+esc(o.label)+'</label><small>'+(o.live?'Sofort wirksam':'Beim nächsten Start')+'</small><details id="detail-'+esc(o.key)+'"><summary>Details</summary><p>'+esc(o.hint)+'</p></details></div><select id="opt-'+esc(o.key)+'" data-option="'+esc(o.key)+'" '+(!o.enabled?'disabled':'')+'>'+o.values.map((v,i)=>'<option value="'+esc(v)+'" '+(v===o.selected?'selected':'')+'>'+esc(o.names[i])+'</option>').join('')+'</select></div>';}
function opts(section){return state.data.options.filter(o=>o.section===section);}
function optPanel(section,title){return '<div class="panel"><h2>'+esc(title)+'</h2>'+opts(section).map(option).join('')+'</div>';}
function readyRows(d){return row('NightFox-Engine',d.engine?'Vorhanden':'Fehlt',d.engine?'good':'warn')+row('Spiel',d.gameReady?'Eingerichtet':'Nicht eingerichtet',d.gameReady?'good':'warn')+row('Streamline',d.streamline?'Gefunden':'Optional für DLSS',d.streamline?'good':'')+row('GPU-Scheduling (HAGS)',d.hags===1?'Aktiv':d.hags===0?'Aus':'Nicht ermittelt',d.hags===1?'good':'warn');}
function render(){
 const d=state.data,root=$('page'),scope=captureRenderState(root,state), scroll=$('main').scrollTop;
 const [heading,sub]=pages[state.page];$('heading').textContent=heading;$('crumb').textContent=heading.toUpperCase();$('subtitle').textContent=sub;
 for(const n of document.querySelectorAll('#nav button')){const active=n.dataset.page===state.page;n.classList.toggle('active',active);if(active)n.setAttribute('aria-current','page');else n.removeAttribute('aria-current');}
 if(!d)return;
 $('version').textContent=d.version;$('ready').textContent=d.busy?'Vorgang läuft':d.engine&&d.gameReady?'Bereit zur Startprüfung':'Einrichtung erforderlich';$('ready').className='statusline '+(d.engine&&d.gameReady?'good':'warn');$('status').textContent=d.status||'Nur lokal · keine Spieldateien enthalten';
 $('play').disabled=!d.engine||d.busy||state.pending;$('play').innerHTML=nebulaIcon('play')+'Spielen';
 const fg=d.options.find(o=>o.key==='framegen'),mult=fg?.selected==='1'?'2':fg?.selected;
 let body='';
 if(state.page==='home'){
  body='<div class="hero panel"><div><span class="eyebrow">NIGHTFOX · EINZELNE RUNTIME</span><h2>Dein nächster<br>Spielstart.</h2><p>Lokale Engine, eigene Spieldateien, individuelle Grafikeinstellungen. Alles an einem Ort.</p><div class="actions">'+btn('play','NightFox starten','play',true,!d.engine||d.busy)+'<button data-page="setup">Einrichtung</button></div></div><img src="/logo.png" alt="NightFox"></div>'+
  '<div class="metrics">'+metric('Grafikkarte',d.gpu||'Nicht ermittelt')+metric('Videospeicher',d.vram>0?d.vram.toFixed(1)+' GB':'Unbekannt')+metric('MFG-Anforderung',d.mfgRequest||'Aus')+'</div>'+
  '<div class="grid"><div class="panel"><h2>Startprüfung</h2>'+readyRows(d)+'</div><div class="panel"><h2>Aktives Profil</h2>'+row('Auflösung',d.resolution)+row('DLSS',d.dlss)+row('Frame Generation',d.framegen)+row('Spielerprofil',d.profile)+'<div class="actions"><button data-page="graphics">Grafik anpassen</button><button data-page="mfg">MFG konfigurieren</button></div></div></div>';
 }else if(state.page==='setup'){
  body='<div class="panel"><h2>Runtime-Status</h2>'+readyRows(d)+'<div class="actions">'+btn('recommend','Empfohlene Einstellungen','settings')+'</div></div>'+pathCard('Spielordner',d.game,'game','Wähle deine eigene Kopie des Titels.')+pathCard('NVIDIA Streamline SDK',d.streamline,'streamline','Für DLSS und DLSS Frame Generation benötigt.')+pathCard('Shader- und Pipeline-Cache',d.cache,'cache','Standardpfad oder ein Laufwerk mit ausreichend Platz.')+'<div class="panel"><h2>NightFox-Engine</h2><div class="path">'+esc(d.enginePath)+'</div><p>Die Engine wird zusammen mit dem Launcher gebaut. Nur NightFox ist verfügbar.</p></div>';
 }else if(state.page==='graphics'){body=(!d.streamline?'<div class="callout warning">Für DLSS bitte zunächst Streamline unter Einrichtung auswählen.</div>':'')+optPanel(0,'Darstellung & Upscaling');}
 else if(state.page==='mfg'){
  const legacy=d.legacyRtx,active=d.mfgEnabled;
  const choices=['2','3','4','5','6'].filter(n=>fg?.values.includes(n==='2'?'1':n));
  body='<div class="panel"><span class="eyebrow">EXPERIMENTELLE FRAME GENERATION</span><h2 style="margin-top:10px">MFG Control Center</h2><p>Die Anzeige eines Multiplikators bestätigt noch keine erzeugten Bilder. Prüfe die tatsächliche Ausgabe mit dem GPU-Test.</p>'+
    '<div class="metrics">'+metric('GPU',legacy?'RTX 20/30':d.gpu||'Unbekannt')+metric('Unlocker',d.installState,d.installState==='Verifiziert'?'good':'warn')+metric('Test',d.testState||'Nicht geprüft')+'</div>'+
    (legacy?'<div class="multipliers" aria-label="MFG-Multiplikator">'+choices.map(n=>'<button data-mult="'+n+'" aria-pressed="'+(mult===n)+'" class="'+(mult===n?'selected':'')+'" '+(!active||!d.streamline||d.dlssOff?'disabled':'')+'>'+n+'×</button>').join('')+'</div>':'')+
    '<div class="actions">'+btn('install-mfg','Installieren / prüfen','download',false,!legacy||!active||d.busy)+btn('test-mfg','GPU-Test starten','live',true,!d.canTest||d.busy)+'</div></div>'+
    (legacy?'<div class="callout">WinMM nutzt den dokumentierten Proxy-Ladeweg. Direct ist als Alternative verfügbar. In der Mod-Oberfläche (Backspace) „Follow game“ auswählen; höhere Multiplikatoren sind experimentell.</div>':'<div class="callout">Die optionale Legacy-Mod ist nur für erkannte GeForce RTX 20/30 vorgesehen. Native Frame Generation und FSR bleiben GPU-abhängig verfügbar.</div>')+
    optPanel(1,'Frame Generation & Ladeweg')+'<div class="panel"><h2>Voraussetzungen</h2>'+readyRows(d)+row('DLSS',d.dlssOff?'Aus':'Aktiviert',d.dlssOff?'warn':'good')+row('MFG-Plugins',d.mfgMissing||'Vorhanden',d.mfgMissing?'warn':'good')+row('Ladeweg',d.loader)+row('Letzter GPU-Test',d.testState||'Nicht ausgeführt')+'</div>';
 }else if(state.page==='performance'){body=optPanel(2,'Rendering & Speicher');}
 else if(state.page==='system'){body=optPanel(3,'Spielerprofil & System')+'<div class="panel"><h2>Erweiterte Engine-Optionen</h2><p>Nur für erfahrene Nutzer. Änderungen gelten beim nächsten Start.</p><textarea id="extra" aria-label="Engine-Optionen">'+esc(d.extra)+'</textarea><div class="actions">'+btn('save-extra','Optionen speichern','settings')+btn('controls','Steuerung','tools')+btn('shortcut','Desktop-Verknüpfung','plus')+'</div></div>';}
 else{body='<div class="panel"><h2>Diagnose & Protokolle</h2><p>Die Protokolle werden ausschließlich lokal gespeichert. Die Prüfung führt keinen Spielstart aus.</p><div class="actions">'+btn('refresh','Aktualisieren','refresh')+btn('logs','Logs öffnen','logs')+btn('proxy-logs','WinMM-Ordner','storage')+'</div><div class="path">'+esc(d.logDir)+'</div></div><div class="panel"><h2>MFG-Installation</h2><pre class="log">'+esc(d.installLog||'Noch kein Installationsprotokoll.')+'</pre></div><div class="panel"><h2>Letzter GPU-Test</h2><pre class="log">'+esc(d.testLog||'Noch kein GPU-Test durchgeführt.')+'</pre></div><div class="panel"><h2>Letzter Spielstart</h2><pre class="log">'+esc(d.gameLog||'Noch kein Spielprotokoll.')+'</pre></div>';}
 root.innerHTML=body;
 restoreRenderState(root,state,scope);$('main').scrollTop=scope?scroll:0;
 if(state.pending)setBusy();
}
for(const el of document.querySelectorAll('#nav button')){const key=el.dataset.page;const text=el.textContent;el.setAttribute('aria-label',text);el.title=text;el.innerHTML=nebulaIcon(pages[key][2])+'<span class="navtext">'+esc(text)+'</span>';}
document.addEventListener('click',e=>{const el=e.target.closest('button');if(!el||el.disabled)return;if(el.dataset.page){nav(el.dataset.page);return;}if(el.dataset.mult){send('option','framegen',el.dataset.mult==='2'?'1':el.dataset.mult);return;}if(el.dataset.action){const action=el.dataset.action;send(action,'',action==='save-extra'?$('extra')?.value||'':'');}});
document.addEventListener('change',e=>{const el=e.target.closest('select[data-option]');if(el)send('option',el.dataset.option,el.value);});
if(bridge){bridge.addEventListener('message',e=>{try{const message=typeof e.data==='string'?JSON.parse(e.data):e.data;if(message.type==='state'){state.pending=false;state.data=message.data;render();}else if(message.type==='error'){state.pending=false;$('toast').textContent=message.message;$('toast').hidden=false;render();setTimeout(()=>$('toast').hidden=true,7000);}}catch(error){$('status').textContent='Oberflächenfehler: '+String(error);}});bridge.postMessage(JSON.stringify({action:'ready',key:'',value:''}));}
else{$('status').textContent='Nur in NightFox.exe verfügbar.';$('page').innerHTML='<div class="panel">Diese Oberfläche benötigt den lokalen NightFox-Host.</div>';}
