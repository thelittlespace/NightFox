import type { GraphicsTab } from "./logic";
export type Page="play"|"library"|"settings"|"system"|"controls";
export type SettingsSection="graphics"|"profiles"|"appearance"|"maintenance";
export const settingsSections=[{id:"graphics",label:"Graphics",description:"Image, upscaling & performance"},{id:"profiles",label:"Profiles & runtime",description:"Save folders & engine options"},{id:"appearance",label:"Appearance",description:"Motion, layout & startup"},{id:"maintenance",label:"Advanced & maintenance",description:"Overrides, backups & diagnostics"}] as const;
export type Jump={id:string;title:string;description:string;page:Page;tab?:GraphicsTab;section?:SettingsSection;keywords:string};
export const quickTargets:Jump[]=[
 {id:"home",title:"Launcher",description:"Startbildschirm · Launch readiness",page:"play",keywords:"home game play start ready starten"},
 {id:"image",title:"Image & Display",description:"Resolution, display, water and ambient lighting",page:"settings",tab:"display",keywords:"grafik bild auflösung monitor fullscreen windowed display 4k 1080p 1440p"},
 {id:"upscaling",title:"DLSS & Frame Generation",description:"Streamline, DLSS presets, MFG Unlocker and FidelityFX",page:"settings",tab:"upscaling",keywords:"mfg unlocker winmm dlss fg framegen fsr 3 amd fidelityfx lossless sdk nvidia hags rtx"},
 {id:"performance",title:"Performance",description:"Frame target, VRAM and texture loading",page:"settings",tab:"performance",keywords:"leistung fps ram speicher textur shader rebuild"},
 {id:"profiles",title:"Profiles & runtime",description:"Save profile, priority, engine build and VIP import",page:"settings",section:"profiles",keywords:"profil spielstand diagnose engine build runtime priority import"},
 {id:"appearance",title:"Appearance & motion",description:"Full, reduced or no animation; layout and startup",page:"settings",section:"appearance",keywords:"animation animationen voll reduziert off cinematic balanced appearance design optik palmen fox startseite kompakt motion"},
 {id:"maintenance",title:"Advanced & maintenance",description:"Engine overrides, settings backups and shader rebuild",page:"settings",section:"maintenance",keywords:"erweitert wartung sicherung backup config override shader neuaufbau"},
 {id:"library",title:"Library & storage",description:"Game executable, cache, save folders and releases",page:"library",keywords:"bibliothek spiel dateien ordner saves cache release update"},
 {id:"system",title:"System & diagnostics",description:"Hardware, prerequisites and runtime logs",page:"system",keywords:"system diagnose logs log fehler error gpu cpu runtime direct3d d3d12 test"},
 {id:"controls",title:"Controls",description:"Keyboard and mouse bindings",page:"controls",keywords:"steuerung tastatur maus gamepad input belegung sensitivity deadzone"}
];
export function filterTargets(query:string):Jump[]{
 const terms=query.trim().toLocaleLowerCase().split(/\s+/).filter(Boolean);
 if(!terms.length)return quickTargets;
 return quickTargets.filter(t=>{
  const hay=(t.title+" "+t.description+" "+t.keywords).toLocaleLowerCase();
  return terms.every(q=>hay.includes(q));
 });
}
export function navDirection(from:Page,to:Page):number{
 const order:Page[]=["play","library","settings","system","controls"];
 return order.indexOf(to)>=order.indexOf(from)?1:-1;
}
export function nextPollDelay(busy:boolean,focused:boolean):number{return !focused?3000:busy?500:2200;}
