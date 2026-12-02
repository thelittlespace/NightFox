import { useCallback, useEffect, useRef, useState, type PointerEvent, type ReactNode } from "react";
import { AnimatePresence, motion, MotionConfig, useMotionValue, useSpring, type MotionStyle } from "motion/react";
import { getCurrentWindow } from "@tauri-apps/api/window";
import { listen } from "@tauri-apps/api/event";
import { open } from "@tauri-apps/plugin-dialog";
import { Sparkles, Wrench, Search, Copy, Play, Library, Settings, Cpu, Gamepad2, FolderOpen, Download, CheckCircle2, AlertTriangle, X, Minus, Maximize, Square, RefreshCw, ArrowUpRight, ChevronRight, ShieldCheck, Activity, HardDrive, Zap, SlidersHorizontal, Info, Monitor, Waves, CircleDot } from "lucide-react";
import { api, type View } from "./lib/api";
import { launchIssue, memoryWarning, optionDisabled, progressPercent, resolutionLabel, graphicsTabs, runtimeKeys, usesMfg, type GraphicsTab } from "./lib/logic";
import { Backdrop } from "./components/Backdrop";
import { ButtonEffects } from "./components/ButtonEffects";
import { GlowCard } from "./components/GlowCard";
import { pointerUnit, motionMode, motionFeatures, canAnimate, type MotionMode } from "./lib/motion";
import { QuickJump } from "./components/QuickJump";
import { WorkspaceScreen } from "./components/WorkspaceScreen";
import { navDirection, nextPollDelay, settingsSections, type SettingsSection, type Page, type Jump } from "./lib/workspace";
import { ControlsEditor } from "./components/ControlsEditor";
import { AppearanceSettings } from "./components/AppearanceSettings";
import { defaultPreferences, parsePreferences, startupPage, restoreSection, localValue, saveLocal, type WorkspacePreferences } from "./lib/preferences";
import foxArtwork from "../../../branding/startup.png";

const nav=[{id:"play",name:"Launcher",Icon:Play},{id:"library",name:"Library",Icon:Library},{id:"settings",name:"Settings",Icon:Settings},{id:"system",name:"System",Icon:Cpu},{id:"controls",name:"Controls",Icon:Gamepad2}] as const;
const opts: {key:string;label:string;desc:string;values:[string,string][]}[]=[
 {key:"resolution",label:"Resolution",desc:"1080p uses Series S; all other resolutions use Series X.",values:[["1080","1080p · Series S"],["1440","1440p · Series X"],["3440","3440 × 1440"],["4k","4K · Series X"]]},
 {key:"dlss",label:"NVIDIA DLSS",desc:"NVIDIA RTX and the complete Streamline Super Resolution SDK. Quality 67%, Balanced 58%, Performance 50%, DLAA native.",values:[["off","Off"],["dlaa","DLAA"],["quality","Quality"],["balanced","Balanced"],["performance","Performance"]]},
 {key:"dlss_preset",label:"DLSS model preset",desc:"Driver/SDK must support the requested preset. Default uses the SDK choice.",values:[["default","Default"],...["e","f","j","k","l","m"].map(n=>[n,"Preset "+n.toUpperCase()] as [string,string])]},
 {key:"framegen",label:"Frame generation",desc:"Native RTX 40: 2×. RTX 50 and opt-in RTX 20/30 MFG: requested 2–6× subject to runtime support. Higher multipliers are experimental.",values:[["0","Off"],["1","DLSS 2×"],["3","DLSS 3×"],["4","DLSS 4×"],["5","DLSS 5× (experimental)"],["6","DLSS 6× (experimental)"],["fsr","AMD FSR 3"],["lossless","Lossless Scaling (external)"]]},
 {key:"fps",label:"Frame rate",desc:"40 and 60 fps targets are experimental.",values:[["title","30 fps"],["40","40 fps"],["60","60 fps"]]},
 {key:"display",label:"Display mode",desc:"Exclusive fullscreen is not supported.",values:[["fullscreen","Fullscreen"],["borderless","Borderless"],["windowed","Windowed"]]},
 {key:"vram",label:"VRAM budget",desc:"Auto uses the Windows budget. Explicit limits cap the planned budget; they do not increase physical VRAM.",values:[["auto","Auto"],...["6","8","10","12","16","20","24"].map(n=>[n,n+" GB"] as [string,string])]},
 {key:"textures",label:"Texture loading",desc:"On-demand may cause blurry or missing textures.",values:[["auto","Auto"],["sharp","All detail"],["ondemand","On demand"]]},
 {key:"water",label:"Water lighting",desc:"Alternative removes dark tile artifacts but changes water lighting.",values:[["light","Original lighting"],["nopatches","No dark patches"]]},
 {key:"ambient",label:"Ambient lighting",desc:"Controls brightness in indirect lighting and shadows.",values:["0.6","0.8","1.0","1.3","1.6"].map(n=>[n,n] as [string,string])},
 {key:"profile",label:"Save profile",desc:"Select a separate save folder. Graphics and engine preferences are shared.",values:["1","2","3","4"].map(n=>[n,"Profile "+n] as [string,string])},
 {key:"priority",label:"Process priority",desc:"Applied on the next launch in this manager.",values:[["normal","Normal"],["above","Above normal"],["high","High"]]},
 {key:"build",label:"Engine build",desc:"Diagnostics requires nightfox-engine-diag.exe or victory-diag.exe and supports F2 captures.",values:[["release","Release"],["diag","Diagnostics"]]},
 {key:"log",label:"Logging",desc:"Full logging is useful for bug reports.",values:[["full","Full"],["warn","Warnings only"]]}
];
function Fox({size=38}:{size?:number}){return <img className="fox-mark" src={foxArtwork} width={size} height={size} alt="" draggable={false}/>}
function Heading({eyebrow,title,description}:{eyebrow:string;title:string;description:string}){return <header className="page-heading"><span className="kicker">{eyebrow}</span><h1>{title}</h1><p>{description}</p></header>}
function Tilt({children,onClick,disabled,enabled,label}:{children:ReactNode;onClick:()=>void;disabled:boolean;enabled:boolean;label:string}){
 const ref=useRef<HTMLButtonElement>(null);
 const pitch=useMotionValue(0), yaw=useMotionValue(0);
 const rx=useSpring(pitch,{stiffness:235,damping:27,mass:.8});
 const ry=useSpring(yaw,{stiffness:235,damping:27,mass:.8});
 const leave=useCallback(()=>{
   pitch.set(0);yaw.set(0);
   ref.current?.style.setProperty("--mx","50%");
   ref.current?.style.setProperty("--my","42%");
 },[pitch,yaw]);
 useEffect(()=>{if(!enabled||disabled)leave();},[enabled,disabled,leave]);
 function move(e:PointerEvent<HTMLButtonElement>){
   if(!enabled||disabled||e.pointerType==="touch")return;
   const r=e.currentTarget.getBoundingClientRect();
   const pos=pointerUnit(e.clientX-r.left,e.clientY-r.top,r.width,r.height);
   pitch.set(-pos.y*5);yaw.set(pos.x*6);
   ref.current?.style.setProperty("--mx",((pos.x+1)*50)+"%");
   ref.current?.style.setProperty("--my",((pos.y+1)*50)+"%");
 }
 return <motion.button ref={ref} className="launch-card" type="button" aria-label={label}
   disabled={disabled} onClick={onClick} onPointerMove={move} onPointerLeave={leave} onPointerCancel={leave} onBlur={leave}
   whileTap={enabled&&!disabled?{scale:.988}:undefined}
   style={{rotateX:enabled&&!disabled?rx:0,rotateY:enabled&&!disabled?ry:0,transformPerspective:1200,"--mx":"50%","--my":"42%"} as MotionStyle}>{children}</motion.button>
}
function CheckLine({label,ok}:{label:string;ok:boolean}){
 return <div className="dashboard-row"><span className="dashboard-key">{ok?<CheckCircle2 className="good" size={15}/>:<AlertTriangle className="warn" size={15}/>} {label}</span><span className={ok?"good":"warn"}>{ok?"Found":"Required"}</span></div>
}
function ValueLine({label,value}:{label:string;value:string}){
 return <div className="dashboard-row"><span className="dashboard-key">{label}</span><strong title={value}>{value}</strong></div>
}

type DialogKind="launchConfirm"|"resetGraphics"|"compatibility"|"memory"|"recommended"|"agility"|"restart"|"reloadControls"|"defaultControls"|"mfgEnable"|"mfgInstall"|"mfgTest"|"dlssTest"|"closeDrafts"|"importVip"|null;
function readMotionPreference():MotionMode{
 try{return motionMode(localStorage.getItem("nightfox.motion"));}catch{return "balanced";}
}
function ConfirmDialog({title,children,onCancel,onConfirm,confirmText,motionOn,spatial}:{title:string;children:ReactNode;onCancel:()=>void;onConfirm:()=>void;confirmText:string;motionOn:boolean;spatial:boolean}){
 const ref=useRef<HTMLDialogElement>(null);
 useEffect(()=>{const dialog=ref.current;if(dialog&&!dialog.open)dialog.showModal();return()=>{if(dialog?.open)dialog.close();};},[]);
 return <motion.dialog ref={ref} className="cas-dialog native-dialog" aria-labelledby="dialog-title" initial={motionOn?{opacity:0,scale:spatial ? .96 : 1,y:spatial?9:0}:false} animate={{opacity:1,scale:1,y:0}} transition={{duration:motionOn ? (spatial ? .22 : .12) : 0}} onCancel={e=>{e.preventDefault();onCancel();}}>
  <h2 id="dialog-title">{title}</h2><div className="dialog-content">{children}</div>
  <div className="actions"><button autoFocus className="secondary-button" onClick={onCancel}>Cancel</button><button className="primary-button" onClick={onConfirm}>{confirmText}</button></div>
 </motion.dialog>
}
const initialStatus={state:"idle",message:"Connecting to NightFox"} as const;
export default function App(){
 const [prefs,setPrefs]=useState(()=>parsePreferences(localValue("nightfox.workspace")));
 const [view,setView]=useState<View|null>(null),[page,setPage]=useState<Page>(()=>startupPage(prefs,localValue("nightfox.last-page"))),[notice,setNotice]=useState(""),[pending,setPending]=useState(false),[extraDraft,setExtraDraft]=useState<string|null>(null),[controls,setControls]=useState(""),[savedControls,setSavedControls]=useState<string|null>(null),[dialog,setDialog]=useState<DialogKind>(null);
 const [graphicsTab,setGraphicsTab]=useState<GraphicsTab>(()=>{const t=localValue("nightfox.graphics-tab");return prefs.startup==="last"&&graphicsTabs.some(x=>x.id===t)?t as GraphicsTab:"display";});
 const [settingsSection,setSettingsSection]=useState<SettingsSection>(()=>prefs.startup==="last"?restoreSection(localValue("nightfox.settings-section")):"graphics");
 const [resetScope,setResetScope]=useState<GraphicsTab>("display");
 const [backupPath,setBackupPath]=useState("");
 const [logKind,setLogKind]=useState("mfg-test"),[logText,setLogText]=useState<string|null>(null);
 const [motionPreference,setMotionPreference]=useState(readMotionPreference),[systemReduced,setSystemReduced]=useState(()=>matchMedia("(prefers-reduced-motion: reduce)").matches);
 const [focused,setFocused]=useState(()=>!document.hidden&&document.hasFocus());
 const [quickOpen,setQuickOpen]=useState(false),[direction,setDirection]=useState(1);
 const positions=useRef<Partial<Record<Page,number>>>({}),navPage=useRef<Page>(page),rememberScrollRef=useRef(prefs.rememberScroll);
 const effectiveMode:MotionMode=systemReduced?"off":motionPreference;
 const busy=!!view?.run.busy;
 const motionOn=effectiveMode!=="off";
 const features=motionFeatures(effectiveMode,canAnimate(motionOn,busy,!focused,focused));
 const sceneMotion=features.ambient;
 const uiMotion=features.transitions;
 const status=view?.run.status||initialStatus;
 const progress=view?.run.progress??null;
 const stopping=!!view?.run.stopping;
 const locked=pending||busy||!!view?.configError;
 const c=view?.config||{};
 const extra=extraDraft??c.extra??"";
 const extraDirty=extraDraft!==null&&extraDraft!==(c.extra??"");
 const controlsDirty=savedControls!==null&&controls!==savedControls;
 const operation=useRef(false),requestVersion=useRef(0),refreshInFlight=useRef(false),refreshQueued=useRef(false),pollBusy=useRef(false);
 const [noticeError,setNoticeError]=useState(false);
 const mounted=useRef(true);
 const notify=useCallback((message:string,error=false)=>{if(mounted.current){setNotice(message);setNoticeError(error);}},[]);
 const fail=useCallback((e:unknown)=>notify(String(e),true),[notify]);
 const navigate=useCallback((next:Page)=>{
   const previous=navPage.current;if(previous===next)return;
   // Capture synchronously before route replacement; a browser scroll event may still be queued.
   const active=document.querySelector<HTMLElement>(".screen-stage[data-page]");
   if(rememberScrollRef.current&&active&&active.dataset.page===previous)positions.current[previous]=active.scrollTop;
   navPage.current=next;setDirection(navDirection(previous,next));setPage(next);
 },[]);
 function top(){const el=document.querySelector<HTMLElement>(".screen-stage");if(el)el.scrollTop=0;}
 function selectSection(section:SettingsSection){setSettingsSection(section);positions.current.settings=0;top();}
 const openJump=(target:Jump)=>{
   if(target.page==="settings"){
     if(target.tab)setGraphicsTab(target.tab);
     setSettingsSection(target.section||"graphics");
   }
   if(navPage.current===target.page)top();
   navigate(target.page);positions.current[target.page]=0;setQuickOpen(false);
 };
 function updatePreferences(next:WorkspacePreferences){
   rememberScrollRef.current=next.rememberScroll;
   if(!next.rememberScroll)positions.current={};
   setPrefs(next);
   const saved=saveLocal("nightfox.workspace",JSON.stringify(next));
   notify(saved?"Workspace preference saved.":"Preference applied for this session; local storage is unavailable.",!saved);
 }
 function updateMotion(mode:MotionMode){
   setMotionPreference(mode);const saved=saveLocal("nightfox.motion",mode);
   notify(saved?"Motion preference saved.":"Motion applied for this session; local storage is unavailable.",!saved);
 }
 function dismissNotice(){notify("");}
 // Poll the single authoritative Rust snapshot. No competing UI status events.
 const refresh=useCallback(async function refreshState(force=false):Promise<void>{
   if(refreshInFlight.current||operation.current){if(force)refreshQueued.current=true;return;}
   refreshInFlight.current=true;refreshQueued.current=false;
   const ticket=++requestVersion.current;
   try{
     const next=await api.state();
     if(mounted.current&&ticket===requestVersion.current&&!operation.current){
       pollBusy.current=next.run.busy;
       setView(old=>old&&JSON.stringify(old)===JSON.stringify(next)?old:next);
     }
   }catch(e){if(mounted.current&&ticket===requestVersion.current)fail(e);}
   finally{
     refreshInFlight.current=false;
     if(refreshQueued.current&&mounted.current&&!operation.current){refreshQueued.current=false;queueMicrotask(()=>void refreshState(true));}
   }
 },[fail]);
 useEffect(()=>{
   mounted.current=true;
   void refresh(true);
   void api.controls().then(text=>{if(mounted.current){setControls(text);setSavedControls(text);}}).catch(fail);
   const offs=[listen("run-changed",()=>void refresh(true)),listen<string>("notice",e=>notify(e.payload)),listen<string>("game-key",()=>{setSettingsSection("graphics");navigate("settings");})];
   let timer=0,disposed=false;
   const schedule=()=>{if(disposed)return;timer=window.setTimeout(async()=>{if(!document.hidden)await refresh();schedule();},nextPollDelay(pollBusy.current,!document.hidden&&document.hasFocus()));};
   schedule();
   const updateFocus=()=>{const active=!document.hidden&&document.hasFocus();setFocused(active);if(active)void refresh(true);};
   window.addEventListener("focus",updateFocus);window.addEventListener("blur",updateFocus);document.addEventListener("visibilitychange",updateFocus);
   return()=>{disposed=true;mounted.current=false;++requestVersion.current;window.clearTimeout(timer);window.removeEventListener("focus",updateFocus);window.removeEventListener("blur",updateFocus);document.removeEventListener("visibilitychange",updateFocus);offs.forEach(p=>void p.then(f=>f()).catch(()=>{}));}
 },[refresh,fail,notify,navigate]);
 useEffect(()=>{const query=matchMedia("(prefers-reduced-motion: reduce)");const change=()=>setSystemReduced(query.matches);query.addEventListener("change",change);return()=>query.removeEventListener("change",change);},[]);
 useEffect(()=>{saveLocal("nightfox.last-page",page);},[page]);
 useEffect(()=>{saveLocal("nightfox.settings-section",settingsSection);},[settingsSection]);
 useEffect(()=>{saveLocal("nightfox.graphics-tab",graphicsTab);},[graphicsTab]);

 useEffect(()=>{if(!notice||noticeError)return;const t=window.setTimeout(()=>notify(""),4500);return()=>window.clearTimeout(t);},[notice,noticeError,notify]);
 useEffect(()=>{
   function key(e:KeyboardEvent){
     if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==="k"&&!dialog){e.preventDefault();setQuickOpen(v=>!v);}
   }
   window.addEventListener("keydown",key);return()=>window.removeEventListener("keydown",key);
 },[dialog]);
 async function exclusive(fn:()=>Promise<void>){
   if(operation.current)return;
   operation.current=true;++requestVersion.current;setPending(true);
   try{await fn();}catch(e){fail(e);}finally{operation.current=false;if(mounted.current){setPending(false);void refresh(true);}}
 }
 async function mutate(fn:()=>Promise<View>,after?:()=>void){await exclusive(async()=>{setView(await fn());after?.();});}
 async function action(fn:()=>Promise<unknown>,message?:string){await exclusive(async()=>{await fn();if(message)notify(message);});}
 async function changeSetting(key:string,value:string){
   await exclusive(async()=>{
      const next=await api.set(key,value);
      const adjustments=Object.keys(next.config).filter(k=>k!==key&&c[k]!==next.config[k]&&["display","dlss","framegen","mfg_unlocker"].includes(k));
      setView(next);
      if(adjustments.length)notify("Related settings adjusted: "+adjustments.map(k=>k+" = "+next.config[k]).join(", "));
      else notify("Setting saved.");
   });
 }
 function showGraphics(){setGraphicsTab("upscaling");setSettingsSection("graphics");positions.current.settings=0;if(navPage.current==="settings")top();navigate("settings");}
 async function pick(kind:string){
   await exclusive(async()=>{const path=await open(kind==="game"?{multiple:false,filters:[{name:"Game executable",extensions:["exe"]}]}:{directory:true,multiple:false});if(typeof path==="string")setView(await api.path(kind,path));});
 }
 async function start(accepted=false,confirmed=false){
   if(!view||locked)return;
   if(extraDirty){setSettingsSection("maintenance");positions.current.settings=0;if(navPage.current==="settings")top();navigate("settings");notify("Save or discard advanced engine overrides before launching.",true);return;}
   if(controlsDirty){navigate("controls");notify("Save or reload your controls before launching.",true);return;}
   if(!view.gameReady){await pick("game");return;}
   const issue=launchIssue(view);if(issue){notify(issue,true);if(view.cacheUnavailable)navigate("library");else if(!view.engineReady||!view.agilityReady)navigate("system");else showGraphics();return;}
   if(memoryWarning(view)&&!accepted){setDialog("memory");return;}
   if(prefs.confirmLaunch&&!confirmed&&!accepted){setDialog("launchConfirm");return;}
   setDialog(null);await action(()=>api.start(accepted));
 }
 async function loadControls(defaults=false){
   await exclusive(async()=>{const text=await (defaults?api.defaults():api.controls());setControls(text);if(!defaults)setSavedControls(text);});
 }
 const pct=progressPercent(progress);
 const appWindow=getCurrentWindow();
 const gpu=view?.specs.gpu;
 const issue=view?launchIssue(view):null;
 const checks=view?[
   {name:"Victory engine",ok:view.engineReady,detail:"nightfox-engine.exe or victory.exe next to NightFox.exe"},
   {name:"Game executable",ok:view.gameReady,detail:"Your own local game files"},
   {name:"Direct3D 12 runtime",ok:view.agilityReady,detail:"Windows 10 needs Microsoft Agility SDK"},
   {name:"Memory and page file",ok:view.commitMb>0&&!memoryWarning(view),detail:view.commitMb>0?((view.availableCommitMb/1024).toFixed(1)+" GB available / "+(view.commitMb/1024).toFixed(1)+" GB current limit"):"Memory information unavailable"},
   {name:"NVIDIA Streamline (optional)",ok:view.dlssReady,detail:"Super Resolution SDK files; runtime driver support is tested separately"},
   {name:"DLSS Frame Generation SDK (optional)",ok:view.fgReady,detail:"Reflex, PCL, DLSS-G and NGX plugins"},
   {name:"AMD FidelityFX SDK (optional)",ok:view.fsrReady,detail:"Needed only for FSR frame generation"},
   {name:"Hardware GPU scheduling",ok:view.hags===true,detail:view.hags===null?"Default / unknown":view.hags?"Enabled":"Disabled"}
 ]:[];
 const currentPage=nav.find(n=>n.id===page);
 return <MotionConfig reducedMotion={features.spatial?"user":"always"} transition={{duration:features.duration}}><div className={"shell"+(!motionOn?" reduced":"")+(busy?" runtime-busy":"")+(!focused?" motion-inactive":"")+(page==="play"?" is-launcher":"")+" motion-"+effectiveMode+" density-"+prefs.density+" scenery-"+prefs.scenery}>
  <Backdrop mode={effectiveMode} busy={busy}/>{sceneMotion&&<ButtonEffects/>}
  <header className="titlebar" data-tauri-drag-region><div className="wordmark" data-tauri-drag-region><Fox size={23}/><b data-tauri-drag-region>Night<span>Fox</span></b><small data-tauri-drag-region> / Manager</small><span className="title-page" data-tauri-drag-region> / {currentPage?.name}</span></div><div className="title-tools"><button className="quick-trigger" title="Quick jump (Ctrl+K)" aria-label="Quick jump" onClick={()=>setQuickOpen(true)}><Search size={15}/><span>Quick jump</span><kbd>Ctrl K</kbd></button></div><div className="window-actions"><button title="Minimize" onClick={()=>void appWindow.minimize().catch(fail)}><Minus size={16}/></button><button title="Maximize or restore" onClick={()=>void appWindow.toggleMaximize().catch(fail)}><Maximize size={14}/></button><button title="Close" onClick={()=>{if(!busy&&(extraDirty||controlsDirty))setDialog("closeDrafts");else void appWindow.close().catch(fail);}}><X size={17}/></button></div></header>
  <div className="workspace"><aside className="launcher-rail"><div className="rail-brand"><Fox size={48}/><div className="rail-brand-copy"><strong>Night<span>Fox</span></strong><small>NEBULA VICE</small></div></div><div className="nav-label">WORKSPACE</div><nav className="nav-capsule" aria-label="Workspace">{nav.map(({id,name,Icon})=><button key={id} aria-label={name} aria-current={page===id?"page":undefined} onClick={()=>navigate(id)}>{page===id&&<motion.span layoutId={features.spatial?"active-nav":undefined} className="rail-selection" transition={features.spatial?{type:"spring",stiffness:420,damping:35,mass:.78}:{duration:0}}/>}<Icon size={20}/><small>{name}</small>{((id==="settings"&&extraDirty)||(id==="controls"&&controlsDirty))&&<span className="nav-unsaved" title="Unsaved edits" aria-label="Unsaved edits"/>}</button>)}</nav><div className="rail-version"><span className="rail-coast"><Waves size={16}/> <span>NEBULA COAST</span></span><span className="rail-local"><i/>Local manager</span><span className="rail-build">NightFox · v{view?.version||"…"}</span></div></aside>
  <main><AnimatePresence mode="wait"><WorkspaceScreen key={page} page={page} direction={direction} mode={effectiveMode} animated={uiMotion} rememberScroll={prefs.rememberScroll} positions={positions}>
   {view?.configError&&<div className="readiness-note" role="alert"><AlertTriangle size={17}/><div><strong>Configuration unavailable</strong><p>{view.configError}</p></div></div>}{!view?<><Heading eyebrow="NIGHTFOX" title="Initializing manager" description={notice||"Reading your local configuration…"}/><button className="secondary-button" onClick={()=>void refresh()}>Retry</button></>:<>
    {page==="play"&&<div className="launch-workspace">
      <header className="page-heading panorama-heading">
        <div><span className="kicker"><span className="vice-slash">//</span> NIGHTFOX · WORKSPACE</span><h1>Ready for the night.</h1><p>Launcher <span className="heading-dot"/> Nebula Vice</p></div>
        <span className="edition-sign"><CircleDot size={13}/> NEBULA / VICE <span>01</span></span>
      </header>
      <div className="play-grid">
        <Tilt disabled={locked} enabled={sceneMotion} label={busy?"Game session active":view.gameReady?"Launch game":"Add your game"} onClick={()=>void start()}>
          <span className="hero-art">
            <span className="hero-grid" aria-hidden="true"/><span className="hero-ray" aria-hidden="true"/>
            <span className="hero-copy"><span className="hero-kicker">VICTORY ENGINE / PC COMPATIBILITY</span><span className="hero-title">Night<span>Fox</span></span><span className="hero-edition"><i/> NEBULA VICE <i/></span><span className="hero-description">Your own game build. Your hardware. One local runtime.</span>
            <span className={"hero-build"+(view.gameReady?" selected":"")}><i/>{view.gameReady?"Local build selected":"No build selected"}</span></span>
            <span className="hero-logo"><span className="hero-halo"/><span className="hero-orbit" aria-hidden="true"/><Fox size={160}/></span>
          </span>
          <span className="launch-footer"><span className="launch-cta"><Play size={18} fill="currentColor"/>{busy?"Session active":view.gameReady?"Launch game":"Add your game"}<ChevronRight size={17}/></span><span className="launch-footer-note">LOCAL RUNTIME</span></span>
        </Tilt>
        <GlowCard className="info-card" beam>
          <div className="card-heading"><Cpu size={19}/><h2>System overview</h2><span className="card-slashes" aria-hidden="true">///</span></div>
          <div className="hardware-row"><Monitor size={17}/><div><small>GRAPHICS</small><strong>{gpu?.name||"GPU not detected"}</strong></div></div>
          <div className="hardware-row"><Cpu size={17}/><div><small>PROCESSOR</small><strong>{view.specs.cpu}</strong></div></div>
          <div className="metrics"><div><strong>{gpu?(gpu.vramMb/1024).toFixed(1):"—"}</strong><small>GB VRAM</small></div><div><strong>{view.specs.ramMb?Math.round(view.specs.ramMb/1024):"—"}</strong><small>GB RAM</small></div></div>
          <button className="text-button" onClick={()=>navigate("system")}><Activity size={15}/> System report <ChevronRight size={15}/></button>
        </GlowCard>
      </div>
      {issue&&!view.configError&&<div className="readiness-note"><AlertTriangle size={17}/><div><strong>Launch preparation required</strong><p>{issue}</p></div><button className="secondary-button" onClick={()=>{if(view.cacheUnavailable)navigate("library");else if(!view.engineReady||!view.agilityReady)navigate("system");else showGraphics();}}>Review <ChevronRight size={14}/></button></div>}
      <div className="dashboard-grid">
        <GlowCard className="dashboard-card">
          <div className="card-heading"><ShieldCheck size={18}/><h2>Launch readiness</h2></div>
          <CheckLine label="Victory engine" ok={view.engineReady}/><CheckLine label="Game executable" ok={view.gameReady}/><CheckLine label="Direct3D 12 runtime" ok={view.agilityReady}/>
          <button className="text-button" onClick={()=>navigate("system")}>Review prerequisites <ChevronRight size={14}/></button>
        </GlowCard>
        <GlowCard className="dashboard-card profile-card">
          <div className="card-heading"><SlidersHorizontal size={18}/><h2>Active profile</h2></div>
          <ValueLine label="Profile" value={c.profile==="1"?"Default":c.profile||"—"}/><ValueLine label="Resolution" value={resolutionLabel(c.resolution)}/><ValueLine label="Upscaling" value={(c.dlss||"off").toUpperCase()}/><ValueLine label="Frame target" value={c.fps==="title"?"30 FPS":(c.fps||"—")+" FPS"}/><ValueLine label="Frame generation" value={c.framegen==="fsr"?"FSR 3":c.framegen==="lossless"?"Lossless Scaling":c.framegen==="0"?"Off":(c.framegen==="1"?"2":c.framegen)+"× requested"}/>
          <button className="text-button" onClick={()=>{setSettingsSection("graphics");positions.current.settings=0;navigate("settings");}}>Graphics settings <ChevronRight size={14}/></button>
        </GlowCard>
        <GlowCard className="dashboard-card local-card">
          <div className="card-heading"><Info size={18}/><h2>Local runtime</h2></div>
          <ValueLine label="Manager" value={"v"+view.version}/><ValueLine label="Engine build" value={c.build==="diag"?"Diagnostics":"Release"}/><ValueLine label="Library" value={view.gameReady?"Build selected":"No build"}/>
          <div className="dashboard-actions"><button className="text-button" onClick={()=>navigate("library")}><Library size={14}/> Library <ChevronRight size={14}/></button><button className="text-button" disabled={pending} onClick={()=>void action(()=>api.folder("logs"))}><FolderOpen size={14}/> Logs <ChevronRight size={14}/></button></div>
        </GlowCard>
      </div>
    </div>}
    {page==="library"&&<><Heading eyebrow="LOCAL LIBRARY" title="Your game build" description="NightFox never includes or downloads game files. Select your own copy."/><GlowCard className="panel-pad"><div className="between"><div><span className="kicker">BUILD 01</span><h2>{view.gameReady?"Game build installed":"No build selected"}</h2><p className="path">{c.game_exe||"Choose an executable (.exe) from your own game folder."}</p></div><Fox size={65}/></div><div className="actions"><button disabled={locked} className="primary-button" onClick={()=>void pick("game")}><FolderOpen size={16}/> {view.gameReady?"Change build":"Add build"}</button><button disabled={pending||!view.gameReady} className="secondary-button" onClick={()=>void action(()=>api.folder("game"))}>Open folder</button></div></GlowCard>
    <GlowCard className="panel-pad"><h2>Storage & files</h2><p className="path">Shader cache: {view.cacheDir}</p>{view.cacheUnavailable&&<p className="warning">The configured cache folder is unavailable. Reconnect its drive, select another folder or restore the default. Launch is blocked to avoid silently switching caches.</p>}<p className="path">Logs: {view.logDir}</p><div className="actions"><button disabled={locked} className="secondary-button" onClick={()=>void pick("cache")}><HardDrive size={16}/> Cache location</button><button disabled={locked} className="secondary-button" onClick={()=>void mutate(api.resetCache)}>Default cache</button>{["cache","logs","saves","engine"].map(k=><button key={k} className="secondary-button" onClick={()=>void action(()=>api.folder(k))}>Open {k}</button>)}</div></GlowCard>
    <GlowCard className="panel-pad"><h2>NightFox releases</h2><p>Open the official repository releases. No automatic executable replacement.</p><button className="secondary-button" onClick={()=>void action(api.releases)}><Download size={16}/> Releases <ArrowUpRight size={14}/></button></GlowCard></>}
    {page==="settings"&&<>
      <Heading eyebrow="NIGHTFOX / CONTROL CENTER" title="Settings" description="Graphics, runtime, interface and maintenance in one organized workspace."/>
      <div className="settings-sections" role="group" aria-label="Settings sections">
       {settingsSections.map((section,i)=>{const Icon=[Monitor,Library,Sparkles,Wrench][i];return <button type="button" key={section.id} data-section={section.id} aria-pressed={settingsSection===section.id} onClick={()=>selectSection(section.id)}>
        {settingsSection===section.id&&<motion.span className="settings-section-selection" layoutId={features.spatial?"settings-section":undefined} transition={features.spatial?{type:"spring",stiffness:390,damping:32}:{duration:0}}/>}
        <Icon size={20}/><span><strong>{section.label}</strong><small>{section.description}</small></span>{section.id==="maintenance"&&extraDirty&&<i className="nav-unsaved"/>}
       </button>;})}
      </div>
      {busy&&settingsSection!=="appearance"&&<p className="warning">Launch settings are locked while running. Stop the current session to change them.</p>}
      <div className="settings-section-content" key={settingsSection} data-settings-section={settingsSection}>
      {settingsSection==="graphics"&&<>
      <div className="settings-toolbar"><span className="profile-chip"><SlidersHorizontal size={15}/> Profile {c.profile||"1"} <span className="toolbar-divider"/> {pending?"Saving…":"Auto-save"}</span><button className="primary-button" disabled={locked} onClick={()=>setDialog("recommended")}><Zap size={16}/> Recommended settings</button></div>
      <div className="graphics-tabs" role="tablist" aria-label="Graphics categories" onKeyDown={e=>{
        if(!["ArrowLeft","ArrowRight","Home","End"].includes(e.key))return;
        e.preventDefault();const i=graphicsTabs.findIndex(t=>t.id===graphicsTab);
        const j=e.key==="Home"?0:e.key==="End"?2:(i+(e.key==="ArrowLeft"?2:1))%3;
        const tab=graphicsTabs[j];setGraphicsTab(tab.id);document.getElementById("graphics-tab-"+tab.id)?.focus();
      }}>
        {graphicsTabs.map((tab,i)=><button id={"graphics-tab-"+tab.id} role="tab" aria-selected={graphicsTab===tab.id} aria-controls={"graphics-panel-"+tab.id} tabIndex={graphicsTab===tab.id?0:-1} key={tab.id} onClick={()=>setGraphicsTab(tab.id)}>
          {graphicsTab===tab.id&&<motion.span className="graphics-tab-selection" layoutId={features.spatial?"graphics-tab-selection":undefined} transition={features.spatial?{type:"spring",stiffness:390,damping:32,mass:.8}:{duration:0}}/>}
          {i===0?<Monitor size={18}/>:i===1?<Zap size={18}/>:<Activity size={18}/>}<span>{tab.label}</span>
        </button>)}
      </div>
      <div role="tabpanel" id={"graphics-panel-"+graphicsTab} aria-labelledby={"graphics-tab-"+graphicsTab}>
        <AnimatePresence mode="wait"><motion.div key={graphicsTab} initial={uiMotion?{opacity:0,y:features.spatial?8:0}:false} animate={{opacity:1,y:0}} exit={{opacity:uiMotion?0:1}} transition={{duration:features.duration,ease:[.16,1,.3,1]}}>
          <GlowCard className="panel-pad settings-panel">
            <h2>{graphicsTabs.find(t=>t.id===graphicsTab)?.label}</h2>
            {opts.filter(o=>graphicsTabs.find(t=>t.id===graphicsTab)?.keys.some(k=>k===o.key)).map(o=><div key={o.key} className="setting-row"><div><strong>{o.label}</strong><p>{o.desc}</p></div><select aria-label={o.label} disabled={locked} value={c[o.key]||o.values[0][0]} onChange={e=>void changeSetting(o.key,e.target.value)}>{o.values.map(([v,l])=><option key={v} value={v} disabled={optionDisabled(view,o.key,v)}>{l}</option>)}</select></div>)}
            {graphicsTab==="performance"&&<p className="settings-note">Detected VRAM: {gpu?(gpu.vramMb/1024).toFixed(1)+" GB":"Unknown"} · FPS targets do not include generated frames.</p>}
            {graphicsTab==="upscaling"&&<p className="settings-note">Native feature support depends on the loaded SDK and GPU. A requested multiplier is not proof of output.</p>}
            <div className="actions settings-reset-row"><button className="secondary-button" disabled={locked} onClick={()=>{setResetScope(graphicsTab);setDialog("resetGraphics");}}><RefreshCw size={14}/> Reset this category</button></div>
            {graphicsTab==="display"&&c.framegen==="lossless"&&<p className="settings-note">Lossless Scaling uses windowed mode and is an external application you start yourself.</p>}
          </GlowCard>
          {graphicsTab==="upscaling"&&<>
            <GlowCard className="panel-pad graphics-setup"><div className="between"><div><h2><ShieldCheck size={18}/> NVIDIA Streamline SDK</h2><p>{view.dlssReady?"Super Resolution files found. Actual capability depends on driver/device initialization.":"Choose the SDK folder containing the NVIDIA DLLs. No proprietary SDK is bundled."}</p></div><span className={"inline-status "+(view.dlssReady?"good":"warn")}>{view.dlssReady?"SR files found":"Setup needed"}</span></div>
              <p className="path">{view.streamlinePath||c.streamline_dir||"No complete SDK selected"}</p>
              <div className="sdk-checks"><span className={view.dlssReady?"good":"warn"}>Super Resolution: {view.dlssReady?"files found":"not ready"}</span><span className={view.fgReady?"good":"warn"}>Frame Generation: {view.fgReady?"files found":"not ready"}</span><span className={view.hags===true?"good":"warn"}>HAGS: {view.hags===true?"Enabled":view.hags===false?"Disabled":"Unknown"}</span></div>
              {view.streamlineMissing.length>0&&<p className="small-detail">Check SDK files: {view.streamlineMissing.join(", ")}</p>}
              <div className="actions"><button className="primary-button" disabled={locked} onClick={()=>void pick("streamline")}><FolderOpen size={16}/> Select SDK</button><button className="secondary-button" disabled={locked||!view.engineReady||!view.dlssReady||c.dlss==="off"||usesMfg(view)} onClick={()=>setDialog("dlssTest")}><Activity size={16}/> Streamline diagnostics</button><button className="secondary-button" onClick={()=>{setLogKind("dlss-test");navigate("system");}}>Diagnostics</button></div>
            </GlowCard>
            <GlowCard className="panel-pad mfg-center" beam><div className="between"><div><span className="kicker">OPTIONAL · THIRD-PARTY MOD</span><h2>MFG Unlocker control center</h2><p>v1.7.2 · GeForce RTX 20/30 only. Not NVIDIA support. Higher multipliers are experimental.</p></div><span className={"inline-status "+(c.mfg_unlocker==="1"?"good":"")}>{c.mfg_unlocker==="1"?"Opted in":"Off"}</span></div>
              <div className="mfg-stats"><div><small>GPU</small><strong>{[2,3].includes(view.rtxSeries)?"RTX "+view.rtxSeries+"0 series":"Not a legacy RTX profile"}</strong></div><div><small>Installer cache</small><strong className={view.mfgCacheState==="verified"?"good":view.mfgCacheState==="invalid"?"warn":""}>{view.mfgCacheState==="verified"?"SHA-256 verified":view.mfgCacheState==="invalid"?"Integrity check failed":view.mfgCachePresent?"File present · verify before use":"Not installed"}</strong></div><div><small>Strict GPU probe</small><strong className={view.mfgProbe.status==="passed"?"good":view.mfgProbe.status==="failed"?"warn":""}>{view.mfgProbe.status.replace("-"," ")}</strong></div></div>
              {![2,3].includes(view.rtxSeries)&&<p className="settings-note">RTX 40/50 use native DLSS Frame Generation where supported. The optional unlocker is not offered on this GPU.</p>}
              {c.mfg_unlocker==="1"&&[2,3].includes(view.rtxSeries)&&<div className="setting-row"><div><strong>Loading method</strong><p>Direct loading or verified WinMM in an isolated runtime. No system DLL or game directory is changed.</p></div><select aria-label="MFG loading method" disabled={locked} value={c.mfg_loader||"direct"} onChange={e=>void changeSetting("mfg_loader",e.target.value)}><option value="direct">Direct DLL</option><option value="winmm">Managed WinMM</option></select></div>}
              {c.mfg_unlocker==="1"&&c.mfg_loader==="winmm"&&[2,3].includes(view.rtxSeries)&&<div className="setting-row"><div><strong>Game FG compatibility unlock</strong><p>Optional WinMM compatibility mode: the game-facing GPU identity may change to RTX 4090. This does not change your physical GPU or prove support.</p></div><select aria-label="Game FG compatibility unlock" disabled={locked} value={c.mfg_game_unlock||"0"} onChange={e=>void changeSetting("mfg_game_unlock",e.target.value)}><option value="0">Off (real GPU description)</option><option value="1">On (experimental)</option></select></div>}
              <p className="small-detail">{view.mfgProbe.message}</p>
              <div className="actions">{c.mfg_unlocker==="1"?<button className="secondary-button" disabled={locked} onClick={()=>void changeSetting("mfg_unlocker","0")}>Disable MFG</button>:<button className="primary-button" disabled={locked||![2,3].includes(view.rtxSeries)||!view.fgReady} onClick={()=>setDialog("mfgEnable")}><Zap size={15}/> Enable 2× profile</button>}
                <button className="secondary-button" disabled={locked||!view.engineReady||c.mfg_unlocker!=="1"||![2,3].includes(view.rtxSeries)} onClick={()=>setDialog("mfgInstall")}><Download size={15}/> Verify / Install</button>
                <button className="secondary-button" disabled={locked||!view.engineReady||!usesMfg(view)||!view.mfgCachePresent||view.mfgCacheState==="invalid"||!view.fgReady||view.hags===false} onClick={()=>setDialog("mfgTest")}><Activity size={15}/> Strict GPU test</button>
                <button className="secondary-button" onClick={()=>void action(()=>api.folder("mfg"))}>Cache folder</button>
              </div><p className="settings-note">Installation is not proof of working frame generation. A passing test confirms only the selected synthetic probe, not gameplay. An older engine needs a full package rebuild.</p>
            </GlowCard>
            <GlowCard className="panel-pad"><div className="between"><div><h2>AMD FSR 3 / Lossless Scaling</h2><p>FSR 3 uses the AMD FidelityFX SDK; Series X requires DLSS upscaling. Lossless Scaling is configured for windowed mode and must be started separately.</p></div><span className={"inline-status "+(view.fsrReady?"good":"warn")}>{view.fsrReady?"SDK files found":"FSR SDK missing"}</span></div><p className="path">{view.fidelityfxPath}</p><button className="secondary-button" disabled={locked} onClick={()=>void pick("fidelityfx")}><FolderOpen size={15}/> Select FidelityFX SDK</button></GlowCard>
          </>}
        </motion.div></AnimatePresence>
      </div>

      <GlowCard className="panel-pad"><h2><ShieldCheck size={18}/> Compatibility preset</h2><p>Switch to 1080p, 30 fps target, automatic VRAM/texture loading and no DLSS, frame generation or optional MFG. Your paths, saves, controls and expert overrides are retained.</p><div className="actions"><button className="secondary-button" disabled={locked} onClick={()=>setDialog("compatibility")}>Apply compatibility preset</button><button className="text-button" onClick={()=>selectSection("maintenance")}>Maintenance & expert overrides <ChevronRight size={14}/></button></div></GlowCard>
      </>}
      {settingsSection==="profiles"&&<>
       <GlowCard className="panel-pad settings-panel"><h2><Library size={18}/> Save profile & runtime</h2><p>Choose your local save folder, engine build and logging preferences. Changes apply on the next launch.</p>{opts.filter(o=>runtimeKeys.some(k=>k===o.key)).map(o=><div key={o.key} className="setting-row"><div><strong>{o.label}</strong><p>{o.desc}</p></div><select aria-label={o.label} disabled={locked} value={c[o.key]||o.values[0][0]} onChange={e=>void changeSetting(o.key,e.target.value)}>{o.values.map(([v,l])=><option key={v} value={v} disabled={optionDisabled(view,o.key,v)}>{l}</option>)}</select></div>)}<p className="path">Saves: {view.saveDir}</p><div className="actions"><button className="secondary-button" onClick={()=>void action(()=>api.folder("saves"))}>Open saves folder</button>{view.vipImportAvailable&&<button className="secondary-button" disabled={locked||extraDirty||controlsDirty} onClick={()=>setDialog("importVip")}>Import previous NightFox profile</button>}</div></GlowCard>
      </>}
      {settingsSection==="appearance"&&<AppearanceSettings motion={motionPreference} systemReduced={systemReduced} active={sceneMotion} prefs={prefs} onMotion={updateMotion} onPreferences={updatePreferences} onReset={()=>{const next={...defaultPreferences};rememberScrollRef.current=next.rememberScroll;positions.current={};setPrefs(next);setMotionPreference("balanced");const prefsSaved=saveLocal("nightfox.workspace",JSON.stringify(next));const motionSaved=saveLocal("nightfox.motion","balanced");notify(prefsSaved&&motionSaved?"Appearance defaults restored.":"Defaults applied for this session; local storage is unavailable.",!(prefsSaved&&motionSaved));}}/>}
      {settingsSection==="maintenance"&&<>
        <GlowCard className="panel-pad"><h2><Wrench size={18}/> Maintenance</h2><p>Rebuild preparation on the next launch, inspect local diagnostics or manage the cache. Existing game files are not changed.</p><div className="actions"><button className="secondary-button" disabled={locked} onClick={()=>void action(api.preload,"Shaders will be rebuilt on the next launch.")}><RefreshCw size={15}/> Rebuild shaders on next launch</button><button className="secondary-button" onClick={()=>navigate("library")}>Cache & storage</button><button className="secondary-button" onClick={()=>navigate("system")}>System diagnostics</button></div></GlowCard>
        <GlowCard className="panel-pad"><h2><FolderOpen size={18}/> Settings backup</h2><p>Create a new local copy of saved launcher.ini and controls.txt. This does not include game saves, SDK binaries or unsaved drafts.</p><div className="actions"><button className="primary-button" disabled={locked||extraDirty||controlsDirty} onClick={()=>void exclusive(async()=>{setBackupPath(await api.backupSettings());notify("Settings backup created.");})}>Create settings backup</button><button className="secondary-button" onClick={()=>void action(()=>api.folder("backups"))}>Open backups</button><button className="secondary-button" onClick={()=>void action(()=>api.folder("settings"))}>Open settings folder</button></div>{backupPath&&<p className="path">{backupPath}</p>}</GlowCard>
        <GlowCard className="panel-pad"><h2><SlidersHorizontal size={18}/> Advanced engine overrides {extraDirty&&<span className="dirty-label">Unsaved</span>}</h2><p>One NAME=value per line. VICTORY_ and NIGHTFOX_ aliases are accepted. Managed graphics options must be changed in the three tabs, not overridden here.</p><textarea aria-label="Advanced engine overrides" disabled={locked} value={extra} onChange={e=>setExtraDraft(e.target.value)} rows={6}/><div className="actions"><button className="primary-button" disabled={locked||!extraDirty} onClick={()=>void mutate(()=>api.set("extra",extra),()=>setExtraDraft(null))}>Save overrides</button><button className="secondary-button" disabled={pending||!extraDirty} onClick={()=>setExtraDraft(null)}>Discard draft</button></div></GlowCard>
      </>}
      </div>
    </>}
    {page==="system"&&<><Heading eyebrow="HARDWARE & REQUIREMENTS" title="System report" description="Detected locally. Recommendations are hardware-based, not benchmark guarantees."/><div className="mini-grid">{[["GPU",gpu?.name||"Unknown"],["CPU",view.specs.cpu],["RAM",Math.round(view.specs.ramMb/1024)+" GB"],["Windows",view.specs.os]].map(([l,v])=><GlowCard className="mini" key={l}><small>{l}</small><strong>{v}</strong></GlowCard>)}</div><GlowCard className="panel-pad"><h2><ShieldCheck size={19}/> Prerequisite check</h2>{checks.map(check=><div className="check-row" key={check.name}>{check.ok?<CheckCircle2 className="good" size={20}/>:<AlertTriangle className="warn" size={20}/>}<div><strong>{check.name}</strong><p>{check.detail}</p></div>{!check.ok&&check.name==="Direct3D 12 runtime"&&<button className="secondary-button" disabled={pending||busy||!view.engineReady} onClick={()=>setDialog("agility")}>Install runtime</button>}</div>)}<button className="secondary-button" onClick={()=>void refresh()}><RefreshCw size={15}/> Refresh</button></GlowCard><GlowCard className="panel-pad"><h2><Activity size={18}/> Diagnostics</h2><p>Inspect the last output of the corresponding operation. Logs are plain text and limited to the last 64 KiB.</p><div className="actions"><select className="diagnostic-select" aria-label="Diagnostic log" value={logKind} onChange={e=>{setLogKind(e.target.value);setLogText(null);}}><option value="game">Latest game session</option><option value="mfg-test">MFG strict GPU test</option><option value="mfg-install">MFG install / verify</option><option value="dlss-test">Streamline diagnostics</option><option value="prepare">Shader / pipeline preparation</option><option value="agility">Direct3D 12 runtime</option></select><button className="secondary-button" disabled={pending} onClick={()=>void exclusive(async()=>setLogText(await api.diagnosticLog(logKind)))}>Read log</button><button className="secondary-button" onClick={()=>void action(()=>api.folder("logs"))}>Open logs folder</button></div>{logText!==null&&<><div className="actions diagnostic-copy"><button className="secondary-button" onClick={()=>{if(!navigator.clipboard){notify("Clipboard unavailable. Select and copy the log text manually.",true);return;}void navigator.clipboard.writeText(logText).then(()=>notify("Log copied."),()=>notify("Clipboard unavailable. Select and copy the log text manually.",true));}}><Copy size={14}/> Copy log</button></div><pre className="diagnostic-log" tabIndex={0}>{logText}</pre></>}</GlowCard></>}
    {page==="controls"&&<><Heading eyebrow="INPUT CONFIGURATION" title="Your controls" description="Set keyboard and mouse bindings visually, or edit the raw controls.txt file."/><GlowCard className="panel-pad"><p>Two bindings per action. Mouse look, sensitivity, inverted Y and deadzone are preserved. Changes apply to the engine's shared controls file.</p><ControlsEditor text={controls} disabled={pending||savedControls===null} onChange={setControls}/><div className="actions"><button className="primary-button" disabled={pending||!controlsDirty} onClick={()=>void exclusive(async()=>{await api.saveControls(controls);setSavedControls(controls);notify("Controls saved.");})}>Save controls</button><button className="secondary-button" disabled={pending||savedControls===null} onClick={()=>controlsDirty?setDialog("defaultControls"):void loadControls(true)}>Load defaults</button><button className="secondary-button" disabled={pending} onClick={()=>controlsDirty?setDialog("reloadControls"):void loadControls()} >Reload</button>{controlsDirty&&<span className="dirty-label">Unsaved changes</span>}</div></GlowCard></>}
   </>}
  </WorkspaceScreen></AnimatePresence></main></div>
  <footer className="runtime-bar">
   <div className="runtime-identity"><Fox size={35}/><div><strong>NightFox Runtime</strong><small>LOCAL SESSION</small></div></div>
   <div className="runtime-summary" role="status" aria-live="polite">
    <span className={"runtime-state "+status.state}><i/>{stopping?"Stopping":status.state==="preparing"?"Preparing":status.state==="running"?"Running":status.state==="error"?"Error":"Idle"}</span>
    <div className="runtime-copy"><strong>{status.message}</strong>{progress&&<small>{progress.detail}{pct!==null?" · "+pct+"%":""}</small>}</div>
    {progress&&<div className="runtime-progress" role="progressbar" aria-label={progress.stage} aria-valuenow={pct??undefined} aria-valuemin={0} aria-valuemax={100}><motion.div className={pct===null?"indeterminate":"determinate"} initial={false} animate={{width:pct===null?"35%":pct+"%"}} transition={{duration:uiMotion ? features.duration : 0,ease:[.2,.8,.2,1]}}/></div>}
   </div>
   <div className="runtime-actions">{view?.run.canSkip&&<button className="secondary-button" disabled={pending||stopping} onClick={()=>void action(api.skip)}>Skip warm-up</button>}
    {view?.run.canRestart&&<button className="secondary-button" disabled={pending||stopping} onClick={()=>setDialog("restart")}><RefreshCw size={15}/> Restart</button>}
    {busy?<button className="secondary-button stop-button" disabled={pending||stopping} onClick={()=>void action(api.stop)}><Square size={14}/> {stopping?"Stopping…":"Stop"}</button>:page!=="play"&&<button className="primary-button" disabled={!view||locked} onClick={()=>void start()}><Play size={15}/> {view?.gameReady?"Launch":"Add build"}</button>}
   </div>
  </footer>
  <AnimatePresence>{notice&&<motion.div className={"toast"+(noticeError?" toast-error":"")} role={noticeError?"alert":"status"} initial={uiMotion?{opacity:0,y:features.spatial?9:0,scale:features.spatial ? .98 : 1}:false} animate={{opacity:1,y:0,scale:1}} exit={uiMotion?{opacity:0,y:features.spatial?6:0}:{opacity:1}}>{notice}<button onClick={dismissNotice} aria-label="Dismiss"><X size={15}/></button></motion.div>}</AnimatePresence>
  {quickOpen&&!dialog&&<QuickJump motionOn={uiMotion} spatial={features.spatial} onClose={()=>setQuickOpen(false)} onChoose={openJump}/>}
  {dialog&&<ConfirmDialog key={dialog} motionOn={uiMotion} spatial={features.spatial} title={dialog==="launchConfirm"?"Launch game?":dialog==="resetGraphics"?"Reset this graphics category?":dialog==="compatibility"?"Apply compatibility preset?":dialog==="memory"?"Memory warning":dialog==="recommended"?"Apply recommended settings?":dialog==="agility"?"Install Direct3D 12 runtime?":dialog==="restart"?"Restart the game?":dialog==="defaultControls"?"Replace the controls draft?":dialog==="mfgEnable"?"Enable optional MFG Unlocker?":dialog==="mfgInstall"?"Verify / install MFG Unlocker?":dialog==="mfgTest"?"Run strict MFG GPU test?":dialog==="dlssTest"?"Run Streamline diagnostics?":dialog==="closeDrafts"?"Close with unsaved drafts?":dialog==="importVip"?"Import the previous NightFox profile?":"Discard unsaved controls?"} confirmText={dialog==="launchConfirm"?"Launch":dialog==="resetGraphics"?"Reset":dialog==="compatibility"?"Apply preset":dialog==="memory"?"Launch anyway":dialog==="agility"?"Install":dialog==="restart"?"Restart":"Continue"} onCancel={()=>setDialog(null)} onConfirm={()=>{
    const next=dialog;setDialog(null);
    if(next==="memory")void start(true,true);
    else if(next==="launchConfirm")void start(false,true);
    else if(next==="resetGraphics")void mutate(()=>api.resetGraphics(resetScope),()=>notify("Graphics category reset."));
    else if(next==="compatibility")void mutate(()=>api.resetGraphics("compatibility"),()=>notify("Compatibility preset applied."));
    else if(next==="recommended")void mutate(api.recommended);
    else if(next==="agility")void action(api.agility);
    else if(next==="restart")void action(api.restart);
    else if(next==="mfgEnable")void mutate(api.enableMfg);
    else if(next==="mfgInstall")void action(api.installMfg);
    else if(next==="mfgTest")void action(()=>api.graphicsProbe(true));
    else if(next==="dlssTest")void action(()=>api.graphicsProbe(false));
    else if(next==="closeDrafts")void appWindow.close().catch(fail);
    else if(next==="importVip")void exclusive(async()=>{setView(await api.importVip());const text=await api.controls();setControls(text);setSavedControls(text);setExtraDraft(null);notify("Previous profile imported. Current settings were backed up; original saves were not moved. Review graphics before launch.");});
    else void loadControls(next==="defaultControls");
  }}>
   <p>{dialog==="launchConfirm"?("Profile "+(c.profile||"1")+" · "+resolutionLabel(c.resolution)+" · "+(c.dlss||"off").toUpperCase()+". Start this local game build with your saved settings?"):dialog==="resetGraphics"?("Reset "+(graphicsTabs.find(t=>t.id===resetScope)?.label||"this category")+" to defaults. Incompatible related options may be adjusted. No paths or game data are removed."):dialog==="compatibility"?"Apply a conservative 1080p/30 fps baseline with DLSS and all frame generation disabled. Expert overrides remain unchanged; this is not a guarantee of game compatibility.":dialog==="memory"?"The current Windows commit limit or remaining commit memory is below NightFox's recommendation. Close memory-intensive programs or review the page file. Launching may fail.":dialog==="recommended"?"Resolution is selected using detected VRAM. Experimental frame generation is disabled and the 30 fps target is used, with DLSS Balanced if available. Existing saves and paths are unchanged.":dialog==="agility"?"NightFox will ask the engine to retrieve Microsoft's signed Agility SDK from NuGet. No game files will be downloaded.":dialog==="restart"?"The current game process will stop and NightFox will start the same configuration again. Unsaved in-game progress may be lost.":dialog==="defaultControls"?"Your unsaved control edits will be replaced by the engine defaults. They will only be written when you press Save controls.":dialog==="mfgEnable"?"This enables the optional third-party mod for RTX 20/30 and selects DLSS Balanced, 2×, fullscreen and 30 fps. It is not official NVIDIA support and no installation occurs until you explicitly choose Verify / Install.":dialog==="mfgInstall"?"The engine will verify the pinned v1.7.2 DLL and, if necessary, download the pinned release from its official GitHub repository. Archive and DLL hashes are checked. No game or system files are replaced.":dialog==="mfgTest"?"A synthetic 1920×1080 GPU scene will open using the selected loader and multiplier. The test requires actual matching present samples; it does not start your game or guarantee gameplay stability.":dialog==="dlssTest"?"The engine will run a synthetic Streamline device test. A completed command is not proof of supported graphics features; inspect dlss-test.log.":dialog==="closeDrafts"?"Unsaved controls and advanced overrides will be discarded. Saved settings are retained.":dialog==="importVip"?"The previous %LOCALAPPDATA%/NightFox profile will be copied into this manager after backing up current settings and controls. Existing saves remain in place. MFG is disabled until you explicitly opt in again.":"Your unsaved control edits will be discarded and the saved controls will be loaded."}</p>
  </ConfirmDialog>}
 </div></MotionConfig>
}
