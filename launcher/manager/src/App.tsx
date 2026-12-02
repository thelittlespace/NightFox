import { useCallback, useEffect, useRef, useState, type PointerEvent, type ReactNode } from "react";
import { AnimatePresence, motion, MotionConfig, useMotionValue, useSpring, type MotionStyle } from "motion/react";
import { getCurrentWindow } from "@tauri-apps/api/window";
import { listen } from "@tauri-apps/api/event";
import { open } from "@tauri-apps/plugin-dialog";
import { Play, Library, Settings, Cpu, Gamepad2, FolderOpen, Download, CheckCircle2, AlertTriangle, X, Minus, Maximize, Square, RefreshCw, ArrowUpRight, ChevronRight, ShieldCheck, Activity, HardDrive, Zap, SlidersHorizontal, Info, Monitor, Waves, CircleDot } from "lucide-react";
import { api, type View } from "./lib/api";
import { launchIssue, memoryWarning, optionDisabled, progressPercent, resolutionLabel } from "./lib/logic";
import { Backdrop } from "./components/Backdrop";
import { ButtonEffects } from "./components/ButtonEffects";
import { GlowCard } from "./components/GlowCard";
import { pointerUnit } from "./lib/motion";
import foxArtwork from "../../../branding/startup.png";

type Page="play"|"library"|"settings"|"system"|"controls";
const nav=[{id:"play",name:"Launcher",Icon:Play},{id:"library",name:"Library",Icon:Library},{id:"settings",name:"Settings",Icon:Settings},{id:"system",name:"System",Icon:Cpu},{id:"controls",name:"Controls",Icon:Gamepad2}] as const;
const opts: {key:string;label:string;desc:string;values:[string,string][]}[]=[
 {key:"resolution",label:"Resolution",desc:"1080p uses Series S; all other resolutions use Series X.",values:[["1080","1080p · Series S"],["1440","1440p · Series X"],["3440","3440 × 1440"],["4k","4K · Series X"]]},
 {key:"dlss",label:"NVIDIA DLSS",desc:"Requires a compatible NVIDIA card and the Streamline SDK.",values:[["off","Off"],["dlaa","DLAA"],["quality","Quality"],["balanced","Balanced"],["performance","Performance"]]},
 {key:"framegen",label:"Frame generation",desc:"Experimental. RTX 40+ for DLSS FG; RTX 50 for multi-frame generation.",values:[["0","Off"],["1","DLSS 2×"],["3","DLSS 3×"],["4","DLSS 4×"],["fsr","AMD FSR 3"],["lossless","Lossless Scaling"]]},
 {key:"fps",label:"Frame rate",desc:"40 and 60 fps targets are experimental.",values:[["title","30 fps"],["40","40 fps"],["60","60 fps"]]},
 {key:"display",label:"Display mode",desc:"Exclusive fullscreen is not supported.",values:[["fullscreen","Fullscreen"],["borderless","Borderless"],["windowed","Windowed"]]},
 {key:"vram",label:"VRAM budget",desc:"Limit GPU memory usage.",values:[["auto","Auto"],...["6","8","10","12","16","20","24"].map(n=>[n,n+" GB"] as [string,string])]},
 {key:"textures",label:"Texture loading",desc:"On-demand may cause blurry or missing textures.",values:[["auto","Auto"],["sharp","All detail"],["ondemand","On demand"]]},
 {key:"water",label:"Water lighting",desc:"Alternative removes dark tile artifacts but changes water lighting.",values:[["light","Original lighting"],["nopatches","No dark patches"]]},
 {key:"ambient",label:"Ambient lighting",desc:"Controls brightness in indirect lighting and shadows.",values:["0.6","0.8","1.0","1.3","1.6"].map(n=>[n,n] as [string,string])},
 {key:"profile",label:"Save profile",desc:"Separate save folders and settings for each player.",values:["1","2","3","4"].map(n=>[n,"Profile "+n] as [string,string])},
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
   pitch.set(-pos.y*3.2);yaw.set(pos.x*4);
   ref.current?.style.setProperty("--mx",((pos.x+1)*50)+"%");
   ref.current?.style.setProperty("--my",((pos.y+1)*50)+"%");
 }
 return <motion.button ref={ref} className="launch-card" type="button" aria-label={label}
   disabled={disabled} onClick={onClick} onPointerMove={move} onPointerLeave={leave} onPointerCancel={leave} onBlur={leave}
   whileTap={enabled&&!disabled?{scale:.988}:undefined}
   style={{rotateX:enabled&&!disabled?rx:0,rotateY:enabled&&!disabled?ry:0,transformPerspective:1500,"--mx":"50%","--my":"42%"} as MotionStyle}>{children}</motion.button>
}
function CheckLine({label,ok}:{label:string;ok:boolean}){
 return <div className="dashboard-row"><span className="dashboard-key">{ok?<CheckCircle2 className="good" size={15}/>:<AlertTriangle className="warn" size={15}/>} {label}</span><span className={ok?"good":"warn"}>{ok?"Found":"Required"}</span></div>
}
function ValueLine({label,value}:{label:string;value:string}){
 return <div className="dashboard-row"><span className="dashboard-key">{label}</span><strong title={value}>{value}</strong></div>
}

type DialogKind="memory"|"recommended"|"agility"|"restart"|"reloadControls"|"defaultControls"|null;
function readMotionPreference(){
 try{return localStorage.getItem("nightfox.motion")!=="off";}catch{return true;}
}
function ConfirmDialog({title,children,onCancel,onConfirm,confirmText,motionOn}:{title:string;children:ReactNode;onCancel:()=>void;onConfirm:()=>void;confirmText:string;motionOn:boolean}){
 const ref=useRef<HTMLDialogElement>(null);
 useEffect(()=>{const dialog=ref.current;if(dialog&&!dialog.open)dialog.showModal();return()=>{if(dialog?.open)dialog.close();};},[]);
 return <motion.dialog ref={ref} className="cas-dialog native-dialog" aria-labelledby="dialog-title" initial={{opacity:0,scale:motionOn ? .97 : 1}} animate={{opacity:1,scale:1}} transition={{duration:motionOn ? .18 : 0}} onCancel={e=>{e.preventDefault();onCancel();}}>
  <h2 id="dialog-title">{title}</h2><div className="dialog-content">{children}</div>
  <div className="actions"><button autoFocus className="secondary-button" onClick={onCancel}>Cancel</button><button className="primary-button" onClick={onConfirm}>{confirmText}</button></div>
 </motion.dialog>
}
const initialStatus={state:"idle",message:"Connecting to NightFox"} as const;
export default function App(){
 const [view,setView]=useState<View|null>(null),[page,setPage]=useState<Page>("play"),[notice,setNotice]=useState(""),[pending,setPending]=useState(false),[extraDraft,setExtraDraft]=useState<string|null>(null),[controls,setControls]=useState(""),[savedControls,setSavedControls]=useState<string|null>(null),[dialog,setDialog]=useState<DialogKind>(null);
 const [motionPreference,setMotionPreference]=useState(readMotionPreference),[systemReduced,setSystemReduced]=useState(()=>matchMedia("(prefers-reduced-motion: reduce)").matches);
 const motionOn=motionPreference&&!systemReduced;
 const busy=!!view?.run.busy;
 const sceneMotion=motionOn&&!busy;
 const status=view?.run.status||initialStatus;
 const progress=view?.run.progress??null;
 const stopping=!!view?.run.stopping;
 const locked=pending||busy||!!view?.configError;
 const c=view?.config||{};
 const extra=extraDraft??c.extra??"";
 const extraDirty=extraDraft!==null&&extraDraft!==(c.extra??"");
 const controlsDirty=savedControls!==null&&controls!==savedControls;
 const operation=useRef(false),requestVersion=useRef(0),refreshInFlight=useRef(false);
 const mounted=useRef(true);
 const fail=useCallback((e:unknown)=>{if(mounted.current)setNotice(String(e));},[]);
 // Poll the single authoritative Rust snapshot. No competing UI status events.
 const refresh=useCallback(async(force=false)=>{
   if(refreshInFlight.current||(!force&&operation.current))return;
   refreshInFlight.current=true;
   const ticket=++requestVersion.current;
   try{const next=await api.state();if(mounted.current&&ticket===requestVersion.current&&!operation.current)setView(next);}
   catch(e){if(mounted.current&&ticket===requestVersion.current)fail(e);}
   finally{refreshInFlight.current=false;}
 },[fail]);
 useEffect(()=>{
   mounted.current=true;
   void refresh();
   void api.controls().then(text=>{if(mounted.current){setControls(text);setSavedControls(text);}}).catch(fail);
   const offs=[listen("run-changed",()=>void refresh()),listen<string>("notice",e=>fail(e.payload)),listen<string>("game-key",()=>setPage("settings"))];
   const timer=window.setInterval(()=>{if(!document.hidden)void refresh();},700);
   const focus=()=>void refresh();
   window.addEventListener("focus",focus);document.addEventListener("visibilitychange",focus);
   return()=>{mounted.current=false;++requestVersion.current;window.clearInterval(timer);window.removeEventListener("focus",focus);document.removeEventListener("visibilitychange",focus);offs.forEach(p=>void p.then(f=>f()).catch(()=>{}));}
 },[refresh,fail]);
 useEffect(()=>{const query=matchMedia("(prefers-reduced-motion: reduce)");const change=()=>setSystemReduced(query.matches);query.addEventListener("change",change);return()=>query.removeEventListener("change",change);},[]);
 useEffect(()=>{try{localStorage.setItem("nightfox.motion",motionPreference?"on":"off");}catch{/* optional local preference */}},[motionPreference]);
 useEffect(()=>{if(!notice)return;const t=window.setTimeout(()=>setNotice(""),6500);return()=>window.clearTimeout(t);},[notice]);
 async function exclusive(fn:()=>Promise<void>){
   if(operation.current)return;
   operation.current=true;++requestVersion.current;setPending(true);
   try{await fn();}catch(e){fail(e);}finally{operation.current=false;if(mounted.current){setPending(false);void refresh(true);}}
 }
 async function mutate(fn:()=>Promise<View>,after?:()=>void){await exclusive(async()=>{setView(await fn());after?.();});}
 async function action(fn:()=>Promise<unknown>,message?:string){await exclusive(async()=>{await fn();if(message)setNotice(message);});}
 async function pick(kind:string){
   await exclusive(async()=>{const path=await open(kind==="game"?{multiple:false,filters:[{name:"Game executable",extensions:["exe"]}]}:{directory:true,multiple:false});if(typeof path==="string")setView(await api.path(kind,path));});
 }
 async function start(accepted=false){
   if(!view||locked)return;
   if(extraDirty){setPage("settings");setNotice("Save or discard advanced engine overrides before launching.");return;}
   if(!view.gameReady){await pick("game");return;}
   const issue=launchIssue(view);if(issue){setNotice(issue);setPage(!view.engineReady||!view.agilityReady?"system":"settings");return;}
   if(memoryWarning(view)&&!accepted){setDialog("memory");return;}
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
   {name:"NVIDIA Streamline (optional)",ok:view.dlssReady,detail:"Needed only for DLSS"},
   {name:"AMD FidelityFX SDK (optional)",ok:view.fsrReady,detail:"Needed only for FSR frame generation"},
   {name:"Hardware GPU scheduling",ok:view.hags===true,detail:view.hags===null?"Default / unknown":view.hags?"Enabled":"Disabled"}
 ]:[];
 const currentPage=nav.find(n=>n.id===page);
 return <MotionConfig reducedMotion={motionOn?"user":"always"} transition={{duration:motionOn ? .18 : 0}}><div className={"shell"+(!motionOn?" reduced":"")+(busy?" runtime-busy":"")+(page==="play"?" is-launcher":"")}>
  <Backdrop enabled={motionOn} busy={busy}/>{motionOn&&<ButtonEffects/>}
  <header className="titlebar" data-tauri-drag-region><div className="wordmark" data-tauri-drag-region><Fox size={23}/><b data-tauri-drag-region>Night<span>Fox</span></b><small data-tauri-drag-region> / Manager</small><span className="title-page" data-tauri-drag-region> / {currentPage?.name}</span></div><div className="window-actions"><button title="Minimize" onClick={()=>void appWindow.minimize().catch(fail)}><Minus size={16}/></button><button title="Maximize or restore" onClick={()=>void appWindow.toggleMaximize().catch(fail)}><Maximize size={14}/></button><button title="Close" onClick={()=>void appWindow.close().catch(fail)}><X size={17}/></button></div></header>
  <div className="workspace"><aside className="launcher-rail"><div className="rail-brand"><Fox size={48}/><div className="rail-brand-copy"><strong>Night<span>Fox</span></strong><small>NEBULA VICE</small></div></div><div className="nav-label">WORKSPACE</div><nav className="nav-capsule" aria-label="Workspace">{nav.map(({id,name,Icon})=><button key={id} aria-label={name} aria-current={page===id?"page":undefined} onClick={()=>setPage(id)}>{page===id&&<motion.span layoutId="active-nav" className="rail-selection" transition={motionOn?{type:"spring",stiffness:400,damping:34}:{duration:0}}/>}<Icon size={20}/><small>{name}</small></button>)}</nav><div className="rail-version"><span className="rail-coast"><Waves size={16}/> <span>NEBULA COAST</span></span><span className="rail-local"><i/>Local manager</span><span className="rail-build">NightFox · v{view?.version||"…"}</span></div></aside>
  <main><AnimatePresence mode="wait"><motion.section key={page} className="screen-stage page" initial={motionOn?{opacity:0,y:10}:false} animate={{opacity:1,y:0}} exit={motionOn?{opacity:0,y:-4}:{opacity:1}} transition={{duration:motionOn ? .20 : 0,ease:[.2,.8,.2,1]}}>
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
            <span className="hero-logo"><span className="hero-halo"/><Fox size={160}/></span>
          </span>
          <span className="launch-footer"><span className="launch-cta"><Play size={18} fill="currentColor"/>{busy?"Session active":view.gameReady?"Launch game":"Add your game"}<ChevronRight size={17}/></span><span className="launch-footer-note">LOCAL RUNTIME</span></span>
        </Tilt>
        <GlowCard className="info-card" beam>
          <div className="card-heading"><Cpu size={19}/><h2>System overview</h2><span className="card-slashes" aria-hidden="true">///</span></div>
          <div className="hardware-row"><Monitor size={17}/><div><small>GRAPHICS</small><strong>{gpu?.name||"GPU not detected"}</strong></div></div>
          <div className="hardware-row"><Cpu size={17}/><div><small>PROCESSOR</small><strong>{view.specs.cpu}</strong></div></div>
          <div className="metrics"><div><strong>{gpu?(gpu.vramMb/1024).toFixed(1):"—"}</strong><small>GB VRAM</small></div><div><strong>{view.specs.ramMb?Math.round(view.specs.ramMb/1024):"—"}</strong><small>GB RAM</small></div></div>
          <button className="text-button" onClick={()=>setPage("system")}><Activity size={15}/> System report <ChevronRight size={15}/></button>
        </GlowCard>
      </div>
      {issue&&!view.configError&&<div className="readiness-note"><AlertTriangle size={17}/><div><strong>Launch preparation required</strong><p>{issue}</p></div><button className="secondary-button" onClick={()=>setPage(!view.engineReady||!view.agilityReady?"system":"settings")}>Review <ChevronRight size={14}/></button></div>}
      <div className="dashboard-grid">
        <GlowCard className="dashboard-card">
          <div className="card-heading"><ShieldCheck size={18}/><h2>Launch readiness</h2></div>
          <CheckLine label="Victory engine" ok={view.engineReady}/><CheckLine label="Game executable" ok={view.gameReady}/><CheckLine label="Direct3D 12 runtime" ok={view.agilityReady}/>
          <button className="text-button" onClick={()=>setPage("system")}>Review prerequisites <ChevronRight size={14}/></button>
        </GlowCard>
        <GlowCard className="dashboard-card profile-card">
          <div className="card-heading"><SlidersHorizontal size={18}/><h2>Active profile</h2></div>
          <ValueLine label="Profile" value={c.profile==="1"?"Default":c.profile||"—"}/><ValueLine label="Resolution" value={resolutionLabel(c.resolution)}/><ValueLine label="Upscaling" value={(c.dlss||"off").toUpperCase()}/><ValueLine label="Frame target" value={c.fps==="title"?"30 FPS":(c.fps||"—")+" FPS"}/>
          <button className="text-button" onClick={()=>setPage("settings")}>Graphics settings <ChevronRight size={14}/></button>
        </GlowCard>
        <GlowCard className="dashboard-card local-card">
          <div className="card-heading"><Info size={18}/><h2>Local runtime</h2></div>
          <ValueLine label="Manager" value={"v"+view.version}/><ValueLine label="Engine build" value={c.build==="diag"?"Diagnostics":"Release"}/><ValueLine label="Library" value={view.gameReady?"Build selected":"No build"}/>
          <div className="dashboard-actions"><button className="text-button" onClick={()=>setPage("library")}><Library size={14}/> Library <ChevronRight size={14}/></button><button className="text-button" disabled={pending} onClick={()=>void action(()=>api.folder("logs"))}><FolderOpen size={14}/> Logs <ChevronRight size={14}/></button></div>
        </GlowCard>
      </div>
    </div>}
    {page==="library"&&<><Heading eyebrow="LOCAL LIBRARY" title="Your game build" description="NightFox never includes or downloads game files. Select your own copy."/><GlowCard className="panel-pad"><div className="between"><div><span className="kicker">BUILD 01</span><h2>{view.gameReady?"Game build installed":"No build selected"}</h2><p className="path">{c.game_exe||"Choose an executable (.exe) from your own game folder."}</p></div><Fox size={65}/></div><div className="actions"><button disabled={locked} className="primary-button" onClick={()=>void pick("game")}><FolderOpen size={16}/> {view.gameReady?"Change build":"Add build"}</button><button disabled={pending||!view.gameReady} className="secondary-button" onClick={()=>void action(()=>api.folder("game"))}>Open folder</button></div></GlowCard>
    <GlowCard className="panel-pad"><h2>Storage & files</h2><p className="path">Shader cache: {view.cacheDir}</p><p className="path">Logs: {view.logDir}</p><div className="actions"><button disabled={locked} className="secondary-button" onClick={()=>void pick("cache")}><HardDrive size={16}/> Cache location</button><button disabled={locked} className="secondary-button" onClick={()=>void mutate(api.resetCache)}>Default cache</button>{["cache","logs","saves","engine"].map(k=><button key={k} className="secondary-button" onClick={()=>void action(()=>api.folder(k))}>Open {k}</button>)}</div></GlowCard>
    <GlowCard className="panel-pad"><h2>NightFox releases</h2><p>Open the official repository releases. No automatic executable replacement.</p><button className="secondary-button" onClick={()=>void action(api.releases)}><Download size={16}/> Releases <ArrowUpRight size={14}/></button></GlowCard></>}
    {page==="settings"&&<><Heading eyebrow="ENGINE CONFIGURATION" title="Fine-tune your experience." description="Existing Foxhound configuration is retained. Launch settings take effect on restart."/><div className="actions top-actions"><button className="primary-button" disabled={locked} onClick={()=>setDialog("recommended")}><Zap size={16}/> Recommended settings</button><button className="secondary-button" disabled={locked} onClick={()=>void action(api.preload,"Shaders will be rebuilt on the next start.")}><RefreshCw size={15}/> Rebuild shaders</button><button className="secondary-button" disabled={locked} onClick={()=>void pick("streamline")}>Select Streamline SDK</button></div>
     {busy&&<p className="warning">Launch settings are locked while running. Stop the game to change them.</p>}{!busy&&<p className="settings-note">DLSS, frame generation and display choices are checked together. Options unavailable on this system are disabled.</p>}
     <GlowCard className="panel-pad settings-panel"><h2>Graphics & display</h2>{opts.map((o,index)=><div key={o.key}>{index===9&&<h2 className="settings-group-title">Profiles & runtime</h2>}<div className="setting-row"><div><strong>{o.label}</strong><p>{o.desc}</p></div><select aria-label={o.label} disabled={locked} value={c[o.key]||o.values[0][0]} onChange={e=>void mutate(()=>api.set(o.key,e.target.value))}>{o.values.map(([v,l])=><option key={v} value={v} disabled={optionDisabled(view,o.key,v)}>{l}</option>)}</select></div></div>)}</GlowCard>
     <GlowCard className="panel-pad"><h2>Advanced engine overrides</h2><p>One VICTORY_NAME=value per line. These override the engine defaults; only change them if you know their purpose.</p><textarea aria-label="Advanced engine overrides" disabled={locked} value={extra} onChange={e=>setExtraDraft(e.target.value)} rows={6}/><div className="actions"><button className="primary-button" disabled={locked||!extraDirty} onClick={()=>void mutate(()=>api.set("extra",extra),()=>setExtraDraft(null))}>Save overrides</button><button className="secondary-button" disabled={pending||!extraDirty} onClick={()=>setExtraDraft(null)}>Discard draft</button>{extraDirty&&<span className="dirty-label">Unsaved changes</span>}</div></GlowCard>
     <GlowCard className="panel-pad"><div className="between"><div><h2>Nebula motion</h2><p>Depth layers, drifting stars, pointer lighting, spring tilt, ripple and transitions. Scenic movement pauses while the runtime is active or the window is unfocused.</p></div><button className="secondary-button" aria-pressed={motionOn} disabled={systemReduced} onClick={()=>setMotionPreference(v=>!v)}>{systemReduced?"System reduced motion":motionOn?"On":"Off"}</button></div></GlowCard></>}
    {page==="system"&&<><Heading eyebrow="HARDWARE & REQUIREMENTS" title="System report" description="Detected locally. Recommendations are hardware-based, not benchmark guarantees."/><div className="mini-grid">{[["GPU",gpu?.name||"Unknown"],["CPU",view.specs.cpu],["RAM",Math.round(view.specs.ramMb/1024)+" GB"],["Windows",view.specs.os]].map(([l,v])=><GlowCard className="mini" key={l}><small>{l}</small><strong>{v}</strong></GlowCard>)}</div><GlowCard className="panel-pad"><h2><ShieldCheck size={19}/> Prerequisite check</h2>{checks.map(check=><div className="check-row" key={check.name}>{check.ok?<CheckCircle2 className="good" size={20}/>:<AlertTriangle className="warn" size={20}/>}<div><strong>{check.name}</strong><p>{check.detail}</p></div>{!check.ok&&check.name==="Direct3D 12 runtime"&&<button className="secondary-button" disabled={pending||busy||!view.engineReady} onClick={()=>setDialog("agility")}>Install runtime</button>}</div>)}<button className="secondary-button" onClick={()=>void refresh()}><RefreshCw size={15}/> Refresh</button></GlowCard></>}
    {page==="controls"&&<><Heading eyebrow="INPUT CONFIGURATION" title="Your controls" description="Edit the existing controls.txt file. Key codes are Windows virtual-key hexadecimal values."/><GlowCard className="panel-pad"><p>Two bindings per action. Mouse look, sensitivity, inverted Y and deadzone are preserved. Changes apply to the engine's shared controls file.</p><textarea aria-label="Controller and keyboard bindings" className="controls-text" value={controls} disabled={pending||savedControls===null} rows={25} onChange={e=>setControls(e.target.value)}/><div className="actions"><button className="primary-button" disabled={pending||!controlsDirty} onClick={()=>void exclusive(async()=>{await api.saveControls(controls);setSavedControls(controls);setNotice("Controls saved.");})}>Save controls</button><button className="secondary-button" disabled={pending||savedControls===null} onClick={()=>controlsDirty?setDialog("defaultControls"):void loadControls(true)}>Load defaults</button><button className="secondary-button" disabled={pending} onClick={()=>controlsDirty?setDialog("reloadControls"):void loadControls()} >Reload</button>{controlsDirty&&<span className="dirty-label">Unsaved changes</span>}</div></GlowCard></>}
   </>}
  </motion.section></AnimatePresence></main></div>
  <footer className="runtime-bar">
   <div className="runtime-identity"><Fox size={35}/><div><strong>NightFox Runtime</strong><small>LOCAL SESSION</small></div></div>
   <div className="runtime-summary" role="status" aria-live="polite">
    <span className={"runtime-state "+status.state}><i/>{stopping?"Stopping":status.state==="preparing"?"Preparing":status.state==="running"?"Running":status.state==="error"?"Error":"Idle"}</span>
    <div className="runtime-copy"><strong>{status.message}</strong>{progress&&<small>{progress.detail}{pct!==null?" · "+pct+"%":""}</small>}</div>
    {progress&&<div className="runtime-progress" role="progressbar" aria-label={progress.stage} aria-valuenow={pct??undefined} aria-valuemin={0} aria-valuemax={100}><motion.div className={pct===null?"indeterminate":"determinate"} initial={false} animate={{width:pct===null?"35%":pct+"%"}} transition={{duration:motionOn ? .30 : 0,ease:[.2,.8,.2,1]}}/></div>}
   </div>
   <div className="runtime-actions">{view?.run.canSkip&&<button className="secondary-button" disabled={pending||stopping} onClick={()=>void action(api.skip)}>Skip warm-up</button>}
    {view?.run.canRestart&&<button className="secondary-button" disabled={pending||stopping} onClick={()=>setDialog("restart")}><RefreshCw size={15}/> Restart</button>}
    {busy?<button className="secondary-button stop-button" disabled={pending||stopping} onClick={()=>void action(api.stop)}><Square size={14}/> {stopping?"Stopping…":"Stop"}</button>:page!=="play"&&<button className="primary-button" disabled={!view||locked} onClick={()=>void start()}><Play size={15}/> {view?.gameReady?"Launch":"Add build"}</button>}
   </div>
  </footer>
  <AnimatePresence>{notice&&<motion.div className="toast" role="status" initial={{opacity:0,y:12}} animate={{opacity:1,y:0}} exit={{opacity:0,y:12}}>{notice}<button onClick={()=>setNotice("")} aria-label="Dismiss"><X size={15}/></button></motion.div>}</AnimatePresence>
  {dialog&&<ConfirmDialog key={dialog} motionOn={motionOn} title={dialog==="memory"?"Memory warning":dialog==="recommended"?"Apply recommended settings?":dialog==="agility"?"Install Direct3D 12 runtime?":dialog==="restart"?"Restart the game?":dialog==="defaultControls"?"Replace the controls draft?":"Discard unsaved controls?"} confirmText={dialog==="memory"?"Launch anyway":dialog==="agility"?"Install":dialog==="restart"?"Restart":"Continue"} onCancel={()=>setDialog(null)} onConfirm={()=>{
    const next=dialog;setDialog(null);
    if(next==="memory")void start(true);
    else if(next==="recommended")void mutate(api.recommended);
    else if(next==="agility")void action(api.agility);
    else if(next==="restart")void action(api.restart);
    else void loadControls(next==="defaultControls");
  }}>
   <p>{dialog==="memory"?"The current Windows commit limit or remaining commit memory is below NightFox's recommendation. Close memory-intensive programs or review the page file. Launching may fail.":dialog==="recommended"?"Resolution is selected using detected VRAM. Experimental frame generation is disabled and the 30 fps target is used, with DLSS Balanced if available. Existing saves and paths are unchanged.":dialog==="agility"?"NightFox will ask the engine to retrieve Microsoft's signed Agility SDK from NuGet. No game files will be downloaded.":dialog==="restart"?"The current game process will stop and NightFox will start the same configuration again. Unsaved in-game progress may be lost.":dialog==="defaultControls"?"Your unsaved control edits will be replaced by the engine defaults. They will only be written when you press Save controls.":"Your unsaved control edits will be discarded and the saved controls will be loaded."}</p>
  </ConfirmDialog>}
 </div></MotionConfig>
}
