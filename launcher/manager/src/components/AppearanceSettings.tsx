import {CheckCircle2,Monitor,Sparkles,Waves,Image as ImageIcon} from "lucide-react";
import {GlowCard} from "./GlowCard";
import type {MotionMode} from "../lib/motion";
import type {WorkspacePreferences} from "../lib/preferences";

const modes=[{id:"cinematic",title:"Full animation",desc:"Living coast, fox light, particles, 3D tilt, spring navigation, ripple & light sweeps.",Icon:Sparkles},
{id:"balanced",title:"Reduced animation",desc:"Static coast, short fades and subtle color feedback. No ambient loop, parallax or tilt.",Icon:Waves},
{id:"off",title:"No animations",desc:"Static artwork and immediate changes. No animated transitions, particles or progress movement.",Icon:ImageIcon}] as const;
type Props={motion:MotionMode;systemReduced:boolean;active:boolean;prefs:WorkspacePreferences;onMotion:(mode:MotionMode)=>void;onPreferences:(next:WorkspacePreferences)=>void;onReset:()=>void};
export function AppearanceSettings({motion,systemReduced,active,prefs,onMotion,onPreferences,onReset}:Props){
 function update<K extends keyof WorkspacePreferences>(key:K,value:WorkspacePreferences[K]){onPreferences({...prefs,[key]:value});}
 return <>
  <GlowCard className="panel-pad appearance-panel">
    <div className="between"><div><span className="kicker">NEBULA VICE / LEILA MOTION</span><h2><Sparkles size={20}/> Animation experience</h2><p>Select how the entire manager moves. The original palms and fox remain in every mode.</p></div><span className="inline-status">{systemReduced?"System override: Off":motion==="cinematic"?(active?"Full · active":"Full · paused"):motion==="balanced"?"Reduced":"Off"}</span></div>
    <div className="motion-choices motion-experience" role="group" aria-label="Motion mode">
      {modes.map(({id,title,desc,Icon})=><button type="button" key={id} disabled={systemReduced} aria-pressed={motion===id} onClick={()=>onMotion(id)}>
        <span className={"mode-art mode-art-"+id} aria-hidden="true"><i className="mode-art-moon"/><i className="mode-art-spark"/><Icon size={22}/></span>
        <span className="mode-title">{title}</span><small>{desc}</small>{motion===id&&<CheckCircle2 className="mode-check" size={17}/>}
      </button>)}
    </div>
    <div className="motion-comparison"><span>Ambient landscape</span><strong>{motion==="cinematic"&&!systemReduced?"Up to 60 FPS while active":"Static"}</strong><span>3D / pointer effects</span><strong>{motion==="cinematic"&&!systemReduced?"Enabled":"Off"}</strong><span>Page transitions</span><strong>{systemReduced||motion==="off"?"Instant":motion==="balanced"?"Short fades":"Directional + spring"}</strong></div>
    {systemReduced&&<p className="settings-note">Windows reduced-motion settings take precedence. Your selection is retained when the system preference changes.</p>}
    <p className="settings-note">Full effects pause automatically when the window is inactive or the runtime is preparing/running.</p>
  </GlowCard>
  <GlowCard className="panel-pad"><h2><Monitor size={18}/> Layout & readability</h2>
    <div className="setting-row"><div><strong>Interface density</strong><p>Compact mode fits more settings on screen without changing resolution.</p></div><select aria-label="Interface density" value={prefs.density} onChange={e=>update("density",e.target.value as WorkspacePreferences["density"])}><option value="comfortable">Comfortable</option><option value="compact">Compact</option></select></div>
    <div className="setting-row"><div><strong>Background visibility</strong><p>Keep the original coast or darken it for stronger text contrast.</p></div><select aria-label="Background visibility" value={prefs.scenery} onChange={e=>update("scenery",e.target.value as WorkspacePreferences["scenery"])}><option value="normal">Original</option><option value="muted">Muted</option><option value="high-contrast">High contrast</option></select></div>
  </GlowCard>
  <GlowCard className="panel-pad"><h2>Startup & navigation</h2>
    <div className="setting-row"><div><strong>Startup page</strong><p>Open the launcher or return to the last workspace.</p></div><select aria-label="Startup page" value={prefs.startup} onChange={e=>update("startup",e.target.value as WorkspacePreferences["startup"])}><option value="launcher">Launcher</option><option value="last">Last page</option></select></div>
    <div className="setting-row"><div><strong>Remember scroll position</strong><p>Restore the previous position when returning to a page during this session.</p></div><label className="switch-control"><input type="checkbox" aria-label="Remember scroll position" checked={prefs.rememberScroll} onChange={e=>update("rememberScroll",e.target.checked)}/><span aria-hidden="true"/></label></div>
    <div className="setting-row"><div><strong>Confirm before launching</strong><p>Review the active profile before starting the game. Memory warnings remain enabled either way.</p></div><label className="switch-control"><input type="checkbox" aria-label="Confirm before launching" checked={prefs.confirmLaunch} onChange={e=>update("confirmLaunch",e.target.checked)}/><span aria-hidden="true"/></label></div>
    <div className="actions"><button type="button" className="secondary-button" onClick={onReset}>Restore appearance defaults</button></div>
  </GlowCard>
 </>
}
