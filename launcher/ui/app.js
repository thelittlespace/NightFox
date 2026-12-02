'use strict';
// A single local runtime. The native host is authoritative for all actions.
const bridge=window.chrome?.webview;
const pages={home:['Launcher','Deine Runtime. Ein klarer Start.','home'],setup:['Einrichtung','Spielpfad, Runtime und NVIDIA Streamline verwalten.','setup'],graphics:['Anzeige','Auflösung und Darstellung des Spielfensters.','system'],upscaling:['Upscaling','DLSS und Renderauflösung konfigurieren.','runtimes'],mfg:['Frame Generation','MFG Unlocker, Ladeweg und tatsächliche Ausgabe prüfen.','profiles'],performance:['Leistung','Rendering, Videospeicher und Bildqualität.','live'],system:['System & Profile','Spielerprofile, Prozesspriorität und erweiterte Optionen.','settings'],storage:['Speicher','Lokale Dateireste prüfen, auswählen und bereinigen.','storage'],diagnostics:['Diagnose','Lokale Protokolle, Installation und GPU-Test.','logs']};
const graphicsTabs=Object.freeze(['setup','graphics','upscaling','mfg','performance']);
const isGraphics=page=>graphicsTabs.includes(page);
const mainPage=page=>isGraphics(page)?'graphics':page;
const state={page:'home',graphicsTab:'graphics',data:null,pending:false,paintAcknowledged:false,draftExtra:null,scrollByPage:Object.create(null),presentationByPage:Object.create(null),logScroll:Object.create(null),logTab:'game',renderedPage:'',cleanerScanId:null,cleanerSelected:[],cleanerExpiredFlag:false};
const $=id=>document.getElementById(id);
function esc(v){return String(v??'').replace(/[&<>"']/g,x=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[x]));}
function btn(action,label,icon='',primary=false,disabled=false){return '<button data-action="'+esc(action)+'" class="'+(primary?'primary':'quiet')+'" '+(disabled?'disabled':'')+'>'+(icon?nebulaIcon(icon):'')+esc(label)+'</button>';}
function pageScroller(){return window.innerHeight<=300&&document.scrollingElement?document.scrollingElement:$('main');}
function saveLogScroll(){const log=$('log-view');if(state.page==='diagnostics'&&log)state.logScroll[state.logTab]=log.scrollTop;}
function nav(page){const next=Object.hasOwn(pages,page)?page:'home';if(next!==state.page){state.scrollByPage[state.page]=pageScroller().scrollTop;saveLogScroll();const presentation=captureRenderState($('page'),state);if(presentation)state.presentationByPage[state.page]={...presentation,focus:null};}state.page=next;if(isGraphics(next))state.graphicsTab=next;document.documentElement.dataset.page=mainPage(next);render();}
function openGraphics(){nav(state.graphicsTab);}
function selectGraphicsTab(key){
 if(!isGraphics(key))return;
 nav(key);
 const tab=$('graphics-tab-'+key);if(tab&&typeof tab.focus==='function')tab.focus({preventScroll:true});
}
function graphicsTabsMarkup(body){
 const current=state.page;
 return '<div class="graphics-nav"><div id="graphics-tabs" class="graphics-tabs" role="tablist" aria-label="Grafikbereiche" aria-orientation="horizontal">'+
 graphicsTabs.map(key=>'<button type="button" role="tab" id="graphics-tab-'+key+'" data-graphics-tab="'+key+'" aria-controls="graphics-content" aria-selected="'+(key===current)+'" tabindex="'+(key===current?'0':'-1')+'" class="'+(key===current?'active':'')+'">'+nebulaIcon(pages[key][2])+'<span>'+esc(pages[key][0])+'</span></button>').join('')+
 '</div></div><div class="graphics-content" id="graphics-content" role="tabpanel" aria-labelledby="graphics-tab-'+current+'">'+body+'</div>';
}
function revealGraphicsTab(){
 const bar=$('graphics-tabs'),tab=$('graphics-tab-'+state.page);
 if(!bar||!tab||typeof bar.getBoundingClientRect!=='function'||typeof tab.getBoundingClientRect!=='function')return;
 const view=bar.getBoundingClientRect(),item=tab.getBoundingClientRect();
 const left=view.left+bar.clientLeft+5,right=view.left+bar.clientLeft+bar.clientWidth-5;
 if(item.left<left)bar.scrollLeft+=item.left-left;
 else if(item.right>right)bar.scrollLeft+=item.right-right;
}
function send(action,key='',value=''){if(!bridge||state.pending)return;if((action==='play'||action==='test-mfg')&&extraDirty()){nav('system');return;}if(action==='play'&&state.data?.framegenProblem){nav('mfg');return;}state.pending=true;setBusy();try{bridge.postMessage(JSON.stringify({action,key,value}));}catch(error){state.pending=false;setBusy();$('status').textContent='Lokale Verbindung fehlgeschlagen: '+String(error);}}
function extraDirty(){return state.draftExtra!==null&&state.draftExtra!==(state.data?.extra??'');}
function discardExtra(){state.draftExtra=null;const editor=$('extra');if(editor)editor.value=state.data?.extra??'';render();}
function openLog(key){if(!['game','install','test','ui'].includes(key))return;saveLogScroll();state.logTab=key;if(state.page!=='diagnostics')nav('diagnostics');else{state.scrollByPage[state.page]=pageScroller().scrollTop;state.renderedPage='';render();}}
function setBusy(){const d=state.data,active=state.pending||d?.busy;document.querySelectorAll('#page button[data-action],#page button[data-mult],#page button[data-fg-choice],#page button[data-cleaner-select],#page input[data-cleaner-id],#page select,#page textarea').forEach(el=>{if(!Object.hasOwn(el.dataset,'baseDisabled'))el.dataset.baseDisabled=el.disabled?'1':'0';const allowed=d?.diagnosticBusy&&!state.pending&&['logs','proxy-logs','refresh','copy-log'].includes(el.dataset.action);el.disabled=el.dataset.baseDisabled==='1'||!!(active&&!allowed);});const refresh=document.querySelector('.topbar [data-action=refresh]');if(refresh)refresh.disabled=state.pending;const cancel=$('cancel-test');cancel.hidden=!d?.diagnosticBusy;cancel.disabled=state.pending;$('play').disabled=!d?.engine||!!active||extraDirty();$('play').title=extraDirty()?'Erweiterte Optionen zuerst speichern oder verwerfen':d?.framegenProblem?'Frame-Generation-Konfiguration prüfen':'';const dirty=$('draft-status');if(dirty){dirty.hidden=!extraDirty();dirty.textContent='Ungespeicherte Engine-Optionen. Vor dem Spielen speichern oder verwerfen.';}}
function row(label,value,cls=''){return '<div class="checkrow"><span>'+esc(label)+'</span><span class="checkstate '+cls+'">'+esc(value)+'</span></div>';}
function metric(label,value,cls=''){return '<div class="metric"><small>'+esc(label)+'</small><strong class="'+cls+'">'+esc(value)+'</strong></div>';}
function pathCard(title,path,action,desc){return '<div class="panel"><div class="pathrow"><div><h2>'+esc(title)+'</h2><p>'+esc(desc)+'</p></div>'+btn(action,'Auswählen','setup')+'</div><div class="path">'+esc(path||'Nicht eingerichtet')+'</div></div>';}
const labels={resolution:'Auflösung',display:'Anzeigemodus',dlss:'DLSS-Upscaling',mfg_unlocker:'MFG Unlocker',mfg_loader:'Lademethode',mfg_game_unlock:'Spiel-FG-Freigabe',framegen:'Frame Generation',fps:'Render-Bildrate',vram:'VRAM-Budget',textures:'Texturen',water:'Wasserdarstellung',ambient:'Indirektes Licht',profile:'Spielerprofil',priority:'Prozesspriorität',build:'Engine-Build',log:'Protokollierung'};
const choiceLabels={
 resolution:{1080:'1080p · Series S',1440:'1440p · Series X',3440:'3440 × 1440 · Ultrawide','4k':'4K · Series X'},
 display:{fullscreen:'Vollbild (randlos)',borderless:'Randloses Fenster',windowed:'Fenster'},
 dlss:{off:'Aus',dlaa:'DLAA · native Auflösung',quality:'Qualität',balanced:'Ausgewogen',performance:'Leistung'},
 mfg_unlocker:{'0':'Aus','1':'Aktiv (experimentell)'},mfg_loader:{winmm:'WinMM-Proxy',direct:'Direkte DLL-Ladung'},mfg_game_unlock:{'0':'Aus · echte GPU-Kennung','1':'Automatisch vor Start'},
 fps:{title:'30 FPS · nativ','40':'40 FPS · experimentell','60':'60 FPS · experimentell'},
 vram:{auto:'Automatisch'},textures:{auto:'Automatisch',sharp:'Hohe Details',ondemand:'Details bei Bedarf'},
 water:{light:'Mit Beleuchtung',nopatches:'Ohne dunkle Stellen'},
 priority:{normal:'Normal',above:'Über normal',high:'Hoch'},build:{release:'Release',diag:'Diagnose'},
 log:{full:'Vollständig',warn:'Nur Warnungen'}
};
const explanations={
 resolution:'Ausgabeauflösung und Konsolenprofil.',display:'Darstellung des Spielfensters.',dlss:'Renderauflösung und Upscaling auf NVIDIA RTX.',
 mfg_unlocker:'Optionale Mod für GeForce RTX 20/30.',mfg_loader:'WinMM oder direkte DLL-Ladung.',mfg_game_unlock:'Experimentelle GPU-Kennung für das Spiel, nicht tatsächliche FG-Unterstützung.',fps:'Zielrate vor Frame Generation.',
 vram:'Videospeicherbudget der Engine.',textures:'Texturdetails und Speicherbedarf.',water:'Beleuchtung und Leistungsbedarf des Wassers.',
 ambient:'Helligkeit des indirekten Lichts.',profile:'Separater Spielstand und Einstellungen.',priority:'Windows-Prozessplanung.',
 build:'Normaler oder optionaler Diagnose-Build.',log:'Detailgrad der lokalen Protokolle.'
};
function option(o){return '<div class="option"><div><label for="opt-'+esc(o.key)+'">'+esc(labels[o.key]||o.label)+'</label><small>'+esc(explanations[o.key]||'')+'</small></div><select id="opt-'+esc(o.key)+'" data-option="'+esc(o.key)+'" '+(!o.enabled?'disabled':'')+'>'+o.values.map((v,i)=>'<option value="'+esc(v)+'" '+(v===o.selected?'selected':'')+'>'+esc(choiceLabels[o.key]?.[v]||o.names[i])+'</option>').join('')+'</select><details id="detail-'+esc(o.key)+'"><summary>'+esc(o.live?'Sofort wirksam':'Neustart erforderlich')+' · Technische Details (EN)</summary><p>'+esc(o.hint)+'</p></details></div>';}
function opts(section){return state.data.options.filter(o=>o.section===section);}
function optPanel(section,title){return '<div class="panel"><h2>'+esc(title)+'</h2>'+opts(section).map(option).join('')+'</div>';}
function readyRows(d){return row('NightFox-Engine',d.engine?'Vorhanden':'Fehlt',d.engine?'good':'warn')+row('Spiel',d.gameReady?'Eingerichtet':'Nicht eingerichtet',d.gameReady?'good':'warn')+row('Streamline',d.streamline?'Gefunden':'Optional für DLSS',d.streamline?'good':'')+row('GPU-Scheduling (HAGS)',d.hags===1?'Aktiv':d.hags===0?'Aus':'Nicht ermittelt',d.hags===1?'good':'warn');}
// VIP-Manager-inspired cleaner; only the native scan can provide candidates.
// User selections are local IDs, never paths or file patterns.
function storageBytes(value){
 const n=Math.max(0,Number(value)||0);
 if(n>=1073741824)return (n/1073741824).toFixed(2)+' GiB';
 if(n>=1048576)return (n/1048576).toFixed(1)+' MiB';
 if(n>=1024)return (n/1024).toFixed(1)+' KiB';
 return n+' B';
}
function cleanerExpired(scan){
 if(!scan)return true;
 const start=Date.parse(scan.scannedAt),end=Date.parse(scan.expiresAt),now=Date.now();
 return !Number.isFinite(start)||!Number.isFinite(end)||now<start||now>=end;
}
function cleanerItems(scan=state.data?.cleaner?.scan){
 return scan?.complete===true&&Array.isArray(scan.items)?scan.items.filter(x=>['logs','downloads'].includes(x.category)&&typeof x.id==='string'&&Number.isSafeInteger(x.bytes)&&x.bytes>=0):[];
}
function syncCleaner(){
 const scan=state.data?.cleaner?.scan;
 if(state.cleanerScanId!==scan?.scanId){state.cleanerScanId=scan?.scanId;state.cleanerSelected=[];}
 state.cleanerExpiredFlag=cleanerExpired(scan);
}
function cleanerSelection(){
 const ids=new Set(state.cleanerSelected),items=cleanerItems().filter(x=>ids.has(x.id));
 return {items,bytes:items.reduce((sum,x)=>sum+x.bytes,0)};
}
function cleanerSelect(action,id='',checked=false){
 const d=state.data,scan=d?.cleaner?.scan;
 if(action==='none'){state.cleanerSelected=[];render();return;}
 if(state.pending||d?.busy||cleanerExpired(scan))return;
 const items=cleanerItems(),ids=new Set(state.cleanerSelected);
 if(action==='all')for(const x of items)ids.add(x.id);
 else if(action==='logs'||action==='downloads'){
  const group=items.filter(x=>x.category===action),all=group.every(x=>ids.has(x.id));
  for(const x of group){if(all)ids.delete(x.id);else ids.add(x.id);}
 }else if(action==='item'&&items.some(x=>x.id===id)){if(checked)ids.add(id);else ids.delete(id);}
 state.cleanerSelected=items.filter(x=>ids.has(x.id)).map(x=>x.id);render();
}
function cleanerDate(value){const d=new Date(value);return Number.isFinite(d.getTime())?d.toLocaleString('de-DE'):'Unbekannt';}
function cleanerVolumes(volumes){
 if(!Array.isArray(volumes)||!volumes.length)return '<p class="smallnote">Laufwerksdaten werden beim Scan ermittelt.</p>';
 const labels=['Sitzungsprotokolle','Shader- und Pipeline-Cache (geschützt)','MFG-Installer'];
 return '<div class="storage-volumes">'+volumes.map((v,i)=>{
  const percent=v.known&&v.total>0?Math.max(0,Math.min(100,100*(v.total-v.available)/v.total)):0;
  return '<div class="storage-volume"><div class="pathrow"><div><strong>'+esc(labels[i]||'Laufwerk')+'</strong><p class="smallnote">'+esc(v.drive||'')+' · '+esc(v.known?storageBytes(v.available)+' frei von '+storageBytes(v.total):'Nicht ermittelt')+'</p></div>'+(v.known?'<span class="storage-percent">'+percent.toFixed(0)+' %</span>':'')+'</div>'+
   (v.known?'<div class="storage-track" role="progressbar" aria-label="Laufwerk belegt" aria-valuemin="0" aria-valuemax="100" aria-valuenow="'+percent.toFixed(0)+'"><span style="width:'+percent.toFixed(2)+'%"></span></div>':'')+
   '<div class="path">'+esc(v.path)+'</div></div>';
 }).join('')+'</div>';
}
function cleanerPanel(d){
 const c=d.cleaner||{},scan=c.scan,items=cleanerItems(scan),selected=cleanerSelection(),chosen=new Set(state.cleanerSelected);
 const busy=state.pending||d.busy,expired=cleanerExpired(scan),locked=busy||expired,total=items.reduce((n,x)=>n+x.bytes,0);
 const usage=scan?.cacheUsage||c.result?.cacheUsage;
 const cacheOverview=usage?'<div class="callout"><strong>Geschützter Cache:</strong> '+esc(usage.known?(usage.complete?'':'Mindestens ')+storageBytes(usage.bytes)+' · '+usage.files+' erfasste Dateien':'Nicht ermittelt')+'<p class="smallnote">'+esc(usage.notice||'')+'</p></div>':'';
 const groups=[['logs','Alte Sitzungsprotokolle','Mindestens 30 Tage alt. Die acht jüngsten erkannten Sitzungslogs und aktuelle Diagnose-Logs bleiben geschützt.'],['downloads','MFG-Downloadreste','Nur bekannte, mindestens sieben Tage alte Teil-ZIPs des gepinnten MFG-Installers. Installierte DLLs und Lizenzen bleiben geschützt.']];
 let result='';
 if(c.result){const r=c.result,before=r.before?.[0],after=r.after?.[0];
  const delta=before?.known&&after?.known?after.available-before.available:null;
  result='<div class="panel"><h2 class="'+(r.ok?'good':'warn')+'">'+(r.ok?'Bereinigung abgeschlossen':'Bereinigung nicht vollständig')+'</h2><div class="metrics">'+metric('Entfernte Dateien',r.removedFiles)+metric('Logische Dateigröße',storageBytes(r.removedBytes))+
   metric('Änderung freier Platz (Logs-Laufwerk)',delta===null?'Unbekannt':(delta>=0?'+':'−')+storageBytes(Math.abs(delta)))+'</div><p class="smallnote">Die Laufwerksdifferenz ist eine unabhängige Momentaufnahme; andere Prozesse können sie beeinflussen.</p>'+
   (r.auditPath?'<p class="smallnote">Lokaler Bereinigungsbericht:</p><div class="path">'+esc(r.auditPath)+'</div><div class="actions">'+btn('cleaner-audit','Bericht im Explorer anzeigen','logs')+'</div>':'')+
   (r.errors?.length?'<div class="callout warning">'+r.errors.map(esc).join(' · ')+'</div>':'')+
   (r.removed?.length?'<details id="cleaner-result-files"><summary>Entfernte Dateien ('+r.removed.length+')</summary>'+r.removed.map(x=>'<div class="path">'+esc(x.path)+' · '+storageBytes(x.bytes)+'</div>').join('')+'</details>':'')+'</div>';
 }
 return '<div class="panel"><div class="mfg-head"><div><span class="eyebrow">NIGHTFOX / STORAGE CENTER</span><h2>Speicherbereinigung</h2><p>Geprüfte Dateiauswahl nach dem VIP-Manager-Prinzip. Keine automatische Löschung.</p></div>'+btn('cleaner-scan',scan?'Neu scannen':'Scan starten','storage',true,busy)+'</div>'+
  '<div class="metrics">'+metric('Geprüfte Kandidaten',scan?storageBytes(total):'Noch nicht geprüft')+metric('Ausgewählt',selected.items.length+' Dateien')+metric('Ausgewählte Größe',storageBytes(selected.bytes))+'</div>'+
  '<p class="smallnote">Der Scan löscht nichts. Nichts ist vorausgewählt. Shader, Pipelines, Spielstände, Profile, Backups, NVIDIA-SDK und verifizierte MFG-DLLs bleiben geschützt.</p>'+
  (c.busy?'<div class="operation" role="status"><span class="activity-dot"></span>'+esc(c.stage)+'</div>':d.busy?'<div class="callout warning">Bereinigung während Spielstart, Sitzung oder GPU-Diagnose gesperrt.</div>':'')+
  (c.error?'<div class="callout warning" role="alert">'+esc(c.error)+'</div>':'')+'</div>'+
  result+'<div class="panel"><h2>Laufwerke & geschützter Cache</h2><p>Speicherplatz auf den jeweiligen Laufwerken. Das ist keine RAM- oder VRAM-Bereinigung.</p>'+cleanerVolumes(scan?.volumes||c.result?.after)+cacheOverview+'</div>'+
  (scan?'<div class="panel"><div class="pathrow"><div><h2>Geprüfte Dateien</h2><p class="smallnote">Scan: '+esc(cleanerDate(scan.scannedAt))+' · gültig bis '+esc(cleanerDate(scan.expiresAt))+'</p></div></div><p class="smallnote">'+esc(scan.notice||'')+'</p>'+
   (expired?'<div class="callout warning">Scan abgelaufen. Bitte erneut scannen.</div>':'')+
   (items.length?'<div class="actions"><button data-cleaner-select="all" '+(locked?'disabled':'')+'>Alle auswählen</button><button data-cleaner-select="none" '+(!selected.items.length||busy?'disabled':'')+'>Auswahl aufheben</button></div>':'<p class="smallnote">Keine sicher freigegebenen Dateireste gefunden.</p>')+
   groups.map(([key,title,description])=>{
    const rows=items.filter(x=>x.category===key),all=rows.length&&rows.every(x=>chosen.has(x.id));
    return '<section class="storage-category"><div class="pathrow"><div><h2>'+esc(title)+'</h2><p class="smallnote">'+esc(description)+'</p><span class="smallnote">'+rows.length+' Dateien · '+storageBytes(rows.reduce((n,x)=>n+x.bytes,0))+'</span></div>'+
     (rows.length?'<button data-cleaner-select="'+key+'" '+(locked?'disabled':'')+'>'+(all?'Abwählen':'Auswählen')+'</button>':'')+'</div>'+
     (rows.length?'<div class="storage-files">'+rows.map(x=>'<label class="storage-file"><input type="checkbox" id="cleaner-'+esc(x.id)+'" data-cleaner-id="'+esc(x.id)+'" '+(chosen.has(x.id)?'checked':'')+' '+(locked?'disabled':'')+'><span><strong>'+esc(x.path.split(/[\\/]/).pop())+'</strong><small>'+esc(cleanerDate(x.modified))+' · '+esc(x.reason)+'</small><code>'+esc(x.path)+'</code></span><b>'+storageBytes(x.bytes)+'</b></label>').join('')+'</div>':'<p class="smallnote">Keine Kandidaten.</p>')+'</section>';
   }).join('')+
   (items.length?'<div class="storage-delete"><div><strong>'+selected.items.length+' Dateien · '+storageBytes(selected.bytes)+'</strong><p class="smallnote">Die gesamte Auswahl wird vor dem endgültigen Löschen erneut geprüft.</p></div>'+btn('cleaner-delete','Auswahl löschen …','',true,locked||!selected.items.length)+'</div>':'')+'</div>':'');
}

function gameplayPanel(d){
 const g=d.gameplay||{};
 const dlss=typeof g.dlssEvaluations==='number'?g.dlssEvaluations:null;
 const present=typeof g.presents==='number'?g.presents:null;
 const status=present===null?'Keine Messzeile':g.moreFrames?'Zusätzliche Frames gemeldet':g.status==='0x0'?'Keine zusätzlichen Frames belegt':'Streamline-Status '+(g.status||'unbekannt');
 return '<div class="panel evidence-panel"><div class="pathrow"><div><span class="eyebrow">LETZTER SPIELLAUF</span><h2>Was wurde tatsächlich beobachtet?</h2><p>Begrenzter Ausschnitt des jüngsten Spielprotokolls. Nicht der aktuelle GPU-Test und keine FPS-Messung.</p></div><button data-log-link="game">'+nebulaIcon('logs')+'Protokoll</button></div>'+
  '<div class="metrics evidence-metrics">'+metric('DLSS-Ausführungen',dlss===null?'Nicht belegt':dlss>0?dlss.toLocaleString('de-DE'):'0',dlss>0?'good':'')+metric('DLSS-FG-Ausgabe',status,g.moreFrames?'good':present!==null?'warn':'')+
  (present!==null?metric('Letztes Messintervall',present+' Presents · '+g.shown+' gemeldete Frames'):'')+'</div>'+
  (g.file?'<p class="smallnote">'+esc(g.file)+'</p>':'<p class="smallnote">Starte einen Spielversuch und öffne danach dieses Fenster. Ohne Messzeile ist weder Funktion noch Fehler nachgewiesen.</p>')+
  (g.multiplier!=null?'<p class="smallnote">Zuletzt angeforderte Ausgabe: '+esc(g.multiplier)+'× · Status '+esc(g.status)+'. Das bestätigt keinen bestimmten Multiplikator; dafür gibt es den strikten GPU-Test.</p>':'')+'</div>';
}
function render(){
 const d=state.data,root=$('page'),current=captureRenderState(root,state),same=state.renderedPage===state.page,scope=same?current:state.presentationByPage[state.page],scroll=same?pageScroller().scrollTop:(state.scrollByPage[state.page]||0);if(same)saveLogScroll();
 const [heading,sub]=pages[state.page],group=isGraphics(state.page);$('heading').textContent=group?'Grafik':heading;$('crumb').textContent=group?'GRAFIK / '+heading.toUpperCase():heading.toUpperCase();$('subtitle').textContent=sub;
 for(const n of document.querySelectorAll('#nav button')){const active=n.dataset.page===mainPage(state.page);n.classList.toggle('active',active);if(active)n.setAttribute('aria-current','page');else n.removeAttribute('aria-current');}
 if(!d)return;
 document.documentElement.dataset.motion=d.motionEnabled===false?'off':'on';
 $('version').textContent=d.version;$('ready').textContent=d.busy?'Vorgang läuft':d.engine&&d.gameReady?'Bereit zur Startprüfung':'Einrichtung erforderlich';$('ready').className='statusline '+(d.busy?'warn':d.engine&&d.gameReady?'good':'warn');$('status').textContent=d.settingsError?'Speicherfehler: '+d.settingsError:extraDirty()?'Ungespeicherte Engine-Optionen':d.status||'Nur lokal · keine Spieldateien enthalten';
 $('play').disabled=!d.engine||d.busy||state.pending;$('play').innerHTML=nebulaIcon('play')+'Spielen';
 const fg=d.options.find(o=>o.key==='framegen'),mult=fg?.selected==='1'?'2':fg?.selected;
 let body='';
 if(state.page==='home'){
  body='<div class="hero panel"><div><span class="eyebrow">NIGHTFOX · EINZELNE RUNTIME</span><h2>Bereit für NightFox.</h2><p>Lokale Engine, eigene Spieldateien, individuelle Grafikeinstellungen. Alles an einem Ort.</p><div class="actions">'+btn('play','NightFox starten','play',true,!d.engine||d.busy)+'<button data-page="setup">Einrichtung</button></div></div><img src="/logo.png" alt="NightFox"></div>'+
  '<div class="metrics">'+metric('Grafikkarte',d.gpu||'Nicht ermittelt')+metric('Videospeicher',d.vram>0?d.vram.toFixed(1)+' GB':'Unbekannt')+metric('MFG-Anforderung',d.mfgRequest||'Aus')+'</div>'+
  (d.framegenProblem?'<div class="callout warning"><strong>Frame Generation:</strong> '+esc(d.framegenProblem)+' <button data-page="mfg">Konfiguration prüfen</button></div>':'')+
  '<div class="grid"><div class="panel"><h2>Startprüfung</h2>'+readyRows(d)+'</div><div class="panel"><h2>Aktives Profil</h2>'+row('Auflösung',d.resolution)+row('DLSS',d.dlss)+row('Frame Generation',d.framegen)+row('Spielerprofil',d.profile)+'<div class="actions"><button data-page="graphics">Grafik anpassen</button><button data-page="mfg">MFG konfigurieren</button></div></div></div>';
 }else if(state.page==='setup'){
  body='<div class="panel"><h2>Runtime-Status</h2>'+readyRows(d)+'<div class="actions">'+btn('recommend','Empfohlene Einstellungen','settings')+'</div></div>'+pathCard('Spielordner',d.game,'game','Wähle deine eigene Kopie des Titels.')+pathCard('NVIDIA Streamline SDK',d.streamline,'streamline','Für DLSS und DLSS Frame Generation benötigt.')+pathCard('Shader- und Pipeline-Cache',d.cache,'cache','Standardpfad oder ein Laufwerk mit ausreichend Platz.')+'<div class="panel"><h2>NightFox-Engine</h2><div class="path">'+esc(d.enginePath)+'</div><p>Die Engine wird zusammen mit dem Launcher gebaut. Nur NightFox ist verfügbar.</p></div>';
 }else if(state.page==='graphics'){
  body='<div class="panel"><h2>Anzeige & Auflösung</h2><p>Ausgabemodus und Auflösung für NightFox einstellen.</p>'+opts(0).filter(o=>o.key!=='dlss').map(option).join('')+'</div>';
 }else if(state.page==='upscaling'){
  body='<div class="panel graphics-hero"><h2>DLSS & Upscaling</h2><p>Konfiguriere NVIDIA DLSS entsprechend deiner Grafikkarte. Verfügbare Optionen werden von der Engine-Steuerung vorgegeben.</p>'+
    '<div class="metrics">'+metric('Grafikkarte',d.gpu||'Nicht ermittelt')+metric('Streamline',d.streamline?'Gefunden':'Nicht eingerichtet',d.streamline?'good':'warn')+metric('Gespeichertes DLSS-Profil',d.dlss||'Aus')+'</div>'+
    (!d.streamline?'<div class="callout warning">Für DLSS wird das Streamline SDK benötigt.</div><div class="actions"><button data-page="setup">Streamline einrichten</button></div>':'')+
    (d.dlssMissing&&d.streamline?'<div class="callout warning">DLSS-SDK unvollständig: '+esc(d.dlssMissing)+'</div>':'')+
    opts(0).filter(o=>o.key==='dlss').map(option).join('')+
    '<div class="actions"><button data-page="mfg">Frame Generation konfigurieren</button></div></div>'+gameplayPanel(d);
 }
 else if(state.page==='mfg'){
  const legacy=d.legacyRtx,active=d.mfgEnabled;
  const eligible=legacy||d.nativeDlssFg===true;
  const choices=['2','3','4','5','6'].filter(n=>fg?.values.includes(n==='2'?'1':n));
  const setupNeeded=!d.streamline||d.dlssOff||!!d.dlssMissing;
  const blocked=!eligible||setupNeeded||!fg?.enabled;
  const pendingReasons=[];
  if(!d.engine)pendingReasons.push('Engine fehlt');
  if(!d.streamline)pendingReasons.push('Streamline auswählen');
  else if(d.dlssOff)pendingReasons.push('DLSS einschalten');
  if(d.hags===0)pendingReasons.push('HAGS einschalten und Windows neu starten');
  if(d.mfgMissing&&d.streamline&&!d.dlssOff)pendingReasons.push('SDK prüfen: '+d.mfgMissing);
  if(legacy&&!active)pendingReasons.push('Unlocker aktivieren');
  if(d.framegenProblem)pendingReasons.push(d.framegenProblem);
  if(legacy&&active&&!d.canTest&&pendingReasons.length===0)pendingReasons.push('DLSS-Multiplikator wählen');
  const requested=legacy?(d.mfgRequest||'Aus'):(d.framegen||'Aus');
  const verified=legacy&&d.testState==='Bestanden'&&requested!=='Aus';
  const alternative=[['0','Aus'],['fsr','AMD FSR 3 · 2×'],['lossless','Lossless Scaling']];
  const modOptions=opts(1).filter(o=>o.key!=='framegen'&&legacy);
  body='<div class="panel graphics-hero mfg-hero"><div class="mfg-head"><div><span class="eyebrow">NVIDIA / FRAME GENERATION</span><h2>MFG Control Center</h2><p>Ein Profil. Automatische Startvorbereitung. Nachvollziehbare GPU-Prüfung.</p></div><span class="mfg-state '+(verified?'good':'')+'">'+esc(verified?'GPU-Test bestanden':legacy?'Experimentell':'GPU-abhängig')+'</span></div>'+
    '<div class="metrics">'+metric('Gespeicherte Anforderung',requested)+metric('Mod-Datei',legacy?d.installState:'Nicht benötigt',legacy&&d.installState==='Verifiziert'?'good':'')+metric('GPU-Test',legacy?(d.testState||'Nicht geprüft'):'Nur Legacy-RTX',verified?'good':'')+'</div></div>'+
    (legacy?'<div class="panel mfg-preset"><div class="preset-icon">'+nebulaIcon('profiles')+'</div><div class="preset-copy"><h2>NightFox MFG-Profil</h2><p>WinMM, DLSS Balanced, Vollbild und vorbereitete Spiel-FG-Freigabe. Unter 10 GB VRAM: 1080p. Bereits gewählter DLSS-Multiplikator bleibt erhalten; sonst 2×.</p><div class="preset-tags"><span>Follow game</span><span>Vor dem Start</span><span>Experimentell</span></div></div>'+btn('configure-mfg',active?'Profil übernehmen':'MFG aktivieren','settings',true,d.busy)+'</div>':'')+
    '<div class="mfg-layout"><div class="panel"><h2>Konfiguration</h2><p>Das Launcher-Profil wird vor jedem neuen Prozessstart vorbereitet. Kein zusätzliches Anklicken im Mod-Menü nötig.</p>'+
    modOptions.map(option).join('')+
    '<div class="mfg-label">DLSS Frame Generation</div>'+
    (eligible?'<div class="multipliers" role="group" aria-label="DLSS-Multiplikator">'+choices.map(n=>'<button data-mult="'+n+'" aria-pressed="'+(mult===n)+'" class="'+(mult===n?'selected':'')+'" '+(blocked?'disabled':'')+'>'+n+'×</button>').join('')+'</div>':'<p class="smallnote">DLSS Frame Generation ist für diese erkannte GPU nicht verfügbar.</p>')+
    '<div class="mfg-label">Alternativen</div><div class="modebar" role="group" aria-label="Alternative Frame-Generation-Modi">'+alternative.filter(([v])=>fg?.values.includes(v)).map(([v,label])=>'<button data-fg-choice="'+v+'" class="'+(fg.selected===v?'selected':'')+'" aria-pressed="'+(fg.selected===v)+'" '+(!fg.enabled?'disabled':'')+'>'+esc(label)+'</button>').join('')+'</div>'+
    (fg?'<details id="detail-framegen"><summary>Details zu Frame Generation</summary><p>'+esc(fg.hint)+'</p></details>':'')+
    '</div><div class="panel"><h2>Installation & Prüfung</h2><p>Die Installation prüft die DLL. Der GPU-Test prüft die angeforderte Ausgabe in einer synthetischen Testszene.</p>'+
    row('Grafikkarte',d.gpu||'Nicht ermittelt')+row('Ladeweg',legacy?d.loader:'Nativ / alternativ')+
    row('Streamline',d.streamline?'Gefunden':'Fehlt',d.streamline?'good':'warn')+
    row('DLSS-Anforderung',d.dlssOff?'Aus':'Konfiguriert',d.dlssOff?'warn':'')+
    row('DLSS-FG-Anforderung',d.fgRequested?'Konfiguriert':'Aus')+
    (legacy?row('Spiel-FG-Freigabe',d.gameFgUnlock?'Beim Start vorbereitet':d.loader==='Direct'?'Nicht verwaltet (Direct)':'Aus')+row('Mod-Multiplikator','Follow game beim Start'):'')+
    row('HAGS',d.hags===1?'Aktiv':d.hags===0?'Aus':'Nicht ermittelt',d.hags===1?'good':'warn')+
    row('SDK-Plugins',!d.streamline||d.dlssOff?'Nicht geprüft':d.mfgMissing||'Vorhanden',d.streamline&&!d.dlssOff&&!d.mfgMissing?'good':'')+
    (legacy&&pendingReasons.length?'<div class="callout warning"><strong>Vor dem MFG-Test:</strong> '+esc(pendingReasons.join(' · '))+'</div>':d.framegenProblem?'<div class="callout warning">'+esc(d.framegenProblem)+'</div>':'')+
    ((!d.streamline||d.dlssOff)&&eligible?'<div class="actions"><button data-page="setup">SDK einrichten</button><button data-page="upscaling">DLSS einstellen</button></div>':'')+
    (d.diagnosticBusy?'<div class="operation" role="status"><span class="activity-dot"></span>'+esc(d.diagnosticStage||'Diagnose läuft ...')+'</div>':'')+'<div class="actions">'+(legacy?btn('install-mfg','Installieren / prüfen','download',false,!active||!d.engine||d.busy)+btn('test-mfg','GPU-Test starten','live',true,!d.canTest||d.hags===0||d.busy):'')+'<button data-page="diagnostics">Protokolle</button></div></div></div>'+
    (d.probe?'<div class="panel"><div class="mfg-head"><div><h2>Letzter GPU-Test</h2><p>Ergebnis der synthetischen Testszene für dieses Profil.</p></div><span class="mfg-state '+(verified?'good':'warn')+'">'+esc(d.testState)+'</span></div><div class="metrics probe-metrics">'+metric('Angefordert',d.probe.requested+'×')+metric('Akzeptiert',d.probe.accepted+'×')+metric('Passende Presents',d.probe.matched+' / min. 30')+metric('Streamline-Status',d.probe.status)+'</div><p class="smallnote">Die Werte stammen aus dem strikten Engine-Test. Sie sind keine gemessenen Ingame-FPS.</p><div class="actions"><button data-log-link="test">Testprotokoll öffnen</button></div></div>':'')+
    gameplayPanel(d)+
    '<div class="panel"><h2>Hinweise</h2><p>Ein ausgewählter Multiplikator ist keine FPS-Messung. Ein bestandener Test gilt nur für die Testszene und das aktuelle Profil.</p>'+
    (legacy?'<p class="smallnote">NightFox setzt Follow game vor jedem Start. Die Spiel-FG-Freigabe kann dem Spiel eine RTX-4090-Kennung zeigen, nicht dem Treiber eine andere GPU geben. Falls die Prüfung fehlschlägt, deaktiviere diese Freigabe und teste erneut; Direct bleibt eine Alternative. Die Mod ist nicht von NVIDIA unterstützt.</p>':'<p class="smallnote">Die Legacy-Mod ist ausschließlich für erkannte GeForce RTX 20/30 vorgesehen.</p>')+'</div>';
 }else if(state.page==='storage'){body=cleanerPanel(d);}
 else if(state.page==='performance'){body=optPanel(2,'Rendering & Speicher')+'<div class="panel"><h2>Lokaler Speicher</h2><p>Alte Sitzungslogs und MFG-Downloadreste prüfen, ohne Shader oder VRAM zu verändern.</p><div class="actions"><button data-page="storage">Speicherbereinigung öffnen</button></div></div>';}
 else if(state.page==='system'){body=optPanel(3,'Spielerprofil & System')+'<div class="panel"><h2>Erweiterte Engine-Optionen</h2><p>Nur für erfahrene Nutzer. Änderungen gelten beim nächsten Start.</p><p id="draft-status" class="smallnote warn" hidden></p><textarea id="extra" aria-label="Engine-Optionen">'+esc(state.draftExtra??d.extra)+'</textarea><div class="actions">'+btn('save-extra','Optionen speichern','settings')+'<button data-discard-extra="1">Verwerfen</button>'+btn('controls','Steuerung','tools')+btn('shortcut','Desktop-Verknüpfung','plus')+'</div></div>';}
 else{
  const logChoices=[['game','Spielstart',d.gameLog],['install','MFG-Installation',d.installLog],['test','GPU-Test',d.testLog],['ui','Launcher',d.uiLog]];
  const selected=logChoices.find(x=>x[0]===state.logTab)||logChoices[0];
  body='<div class="panel"><h2>Diagnose & Protokolle</h2><p>Lokale Protokolle. Hier wird jeweils ein begrenzter Ausschnitt der letzten Datei angezeigt.</p><div class="actions">'+btn('refresh','Aktualisieren','refresh')+btn('logs','Logs öffnen','logs')+btn('proxy-logs','WinMM-Ordner','storage')+'</div><div class="path">'+esc(d.logDir)+'</div></div>'+
  '<div class="panel"><div class="pathrow"><div><h2>Letzte Protokolle</h2><p class="smallnote">Bei laufender Diagnose automatisch aktualisiert.</p></div>'+btn('copy-log','Auszug kopieren','')+'</div><div class="logtabs" role="group" aria-label="Protokoll auswählen">'+logChoices.map(([key,label])=>'<button data-log="'+key+'" class="'+(key===selected[0]?'selected':'')+'" aria-pressed="'+(key===selected[0])+'">'+esc(label)+'</button>').join('')+'</div><pre id="log-view" class="log" tabindex="0" aria-label="'+esc(selected[1])+'">'+esc(selected[2]||'Noch kein Protokoll vorhanden.')+'</pre></div>';
 }

 if(group)body=graphicsTabsMarkup(body);
 if(!same||state.lastBody!==body){
  root.innerHTML=body;state.lastBody=body;restoreRenderState(root,state,scope);if(group)revealGraphicsTab();
  // Animate only route changes, never incoming diagnostic state or typing.
  // Opacity alone cannot shift focus, hitboxes or scroll geometry.
  if(!same&&d.motionEnabled!==false&&typeof root.animate==='function'&&!(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches)){
   for(const animation of root.getAnimations?.()||[])animation.cancel();
   root.animate([{opacity:.55},{opacity:1}],{duration:180,easing:'cubic-bezier(.2,.8,.2,1)'});
  }
 }
 state.renderedPage=state.page;pageScroller().scrollTop=scroll;
 if(state.page==='diagnostics'&&$('log-view'))$('log-view').scrollTop=state.logScroll[state.logTab]||0;
 setBusy();
}
for(const el of document.querySelectorAll('#nav button')){const key=el.dataset.page;const text=el.textContent;el.setAttribute('aria-label',text);el.title=text;el.innerHTML=nebulaIcon(pages[key][2])+'<span class="navtext">'+esc(text)+'</span>';}
document.addEventListener('click',e=>{const el=e.target.closest('button');if(!el||el.disabled)return;if(el.dataset.cleanerSelect){cleanerSelect(el.dataset.cleanerSelect);return;}if(el.dataset.discardExtra){discardExtra();return;}if(el.dataset.logLink){openLog(el.dataset.logLink);return;}if(el.dataset.graphicsTab){selectGraphicsTab(el.dataset.graphicsTab);return;}if(el.dataset.page){if(el.dataset.graphicsRoot==='1')openGraphics();else nav(el.dataset.page);return;}if(el.dataset.log){openLog(el.dataset.log);return;}if(el.dataset.fgChoice){send('option','framegen',el.dataset.fgChoice);return;}if(el.dataset.mult){send('option','framegen',el.dataset.mult==='2'?'1':el.dataset.mult);return;}if(el.dataset.action){const action=el.dataset.action;if(action==='cleaner-delete'){const scan=state.data?.cleaner?.scan,selection=cleanerSelection();if(!cleanerExpired(scan)&&selection.items.length)send(action,scan.scanId,JSON.stringify(selection.items.map(x=>x.id)));return;}send(action,action==='copy-log'?state.logTab:'',action==='save-extra'?$('extra')?.value||'':'');}});
document.addEventListener('keydown',e=>{
 const tab=e.target.closest('button[data-graphics-tab]');
 if(!tab||!isGraphics(tab.dataset.graphicsTab))return;
 const i=graphicsTabs.indexOf(tab.dataset.graphicsTab),last=graphicsTabs.length-1;
 const next=e.key==='ArrowRight'?(i+1)%graphicsTabs.length:e.key==='ArrowLeft'?(i+last)%graphicsTabs.length:e.key==='Home'?0:e.key==='End'?last:-1;
 if(next>=0){e.preventDefault();selectGraphicsTab(graphicsTabs[next]);}
});
document.addEventListener('input',e=>{if(e.target.id==='extra'){state.draftExtra=e.target.value;setBusy();}});
document.addEventListener('change',e=>{const input=e.target.closest('input[data-cleaner-id]');if(input){cleanerSelect('item',input.dataset.cleanerId,input.checked);return;}const el=e.target.closest('select[data-option]');if(el)send('option',el.dataset.option,el.value);});
if(bridge){bridge.addEventListener('message',e=>{try{const message=typeof e.data==='string'?JSON.parse(e.data):e.data;if(message.type==='state'){state.pending=false;state.data=message.data;syncCleaner();if(state.draftExtra===state.data.extra&&!state.data.settingsError)state.draftExtra=null;render();if(!state.paintAcknowledged){state.paintAcknowledged=true;let notified=false;const painted=()=>{if(notified)return;notified=true;bridge.postMessage(JSON.stringify({action:'ui-painted',key:'',value:''}));};if(typeof window.requestAnimationFrame==='function'){window.requestAnimationFrame(()=>window.requestAnimationFrame(painted));setTimeout(painted,500);}else painted();}}else if(message.type==='error'){state.pending=false;$('toast').textContent=message.message;$('toast').hidden=false;render();setTimeout(()=>$('toast').hidden=true,7000);}}catch(error){$('status').textContent='Oberflächenfehler: '+String(error);}});bridge.postMessage(JSON.stringify({action:'ready',key:'',value:''}));}
else{$('status').textContent='Nur in NightFox.exe verfügbar.';$('page').innerHTML='<div class="panel">Diese Oberfläche benötigt den lokalen NightFox-Host.</div>';}

if(typeof window.setInterval==='function')window.setInterval(()=>{if(state.page==='storage'&&state.data?.cleaner?.scan){const expired=cleanerExpired(state.data.cleaner.scan);if(expired!==state.cleanerExpiredFlag){state.cleanerExpiredFlag=expired;render();}}},1000);
