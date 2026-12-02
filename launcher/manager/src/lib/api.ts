import { invoke } from "@tauri-apps/api/core";
export type Specs = {cpu:string;threads:number;ramMb:number;gpu:{name:string;vramMb:number;vendor:string}|null;os:string;osBuild:number};
export type View = {config:Record<string,string>;specs:Specs;engineReady:boolean;diagReady:boolean;dlssReady:boolean;fgReady:boolean;streamlinePath:string|null;streamlineMissing:string[];fidelityfxPath:string;mfgCachePresent:boolean;mfgCacheState:"missing"|"verified"|"invalid";cacheUnavailable:boolean;mfgProbe:{status:"not-tested"|"stale"|"passed"|"failed";message:string};rtxSeries:number;vipImportAvailable:boolean;saveDir:string;gameReady:boolean;agilityReady:boolean;commitMb:number;busy:boolean;run:RunSnapshot;configError:string|null;availableCommitMb:number;hags:boolean|null;fsrReady:boolean;version:string;cacheDir:string;logDir:string};
export type Status = {state:"idle"|"preparing"|"running"|"error";message:string};
export type Progress = {stage:string;detail:string;current:number;total:number};
export type RunSnapshot = {busy:boolean;status:Status;progress:Progress|null;canSkip:boolean;canRestart:boolean;stopping:boolean};
export const api = {
 state:()=>invoke<View>("state"), set:(key:string,value:string)=>invoke<View>("save_setting",{key,value}),
 path:(kind:string,path:string)=>invoke<View>("set_path",{kind,path}),resetCache:()=>invoke<View>("reset_cache_path"),
 recommended:()=>invoke<View>("recommended"),resetGraphics:(scope:string)=>invoke<View>("reset_graphics",{scope}),backupSettings:()=>invoke<string>("backup_settings"),controls:()=>invoke<string>("get_controls"),
 saveControls:(text:string)=>invoke<void>("save_controls",{text}),defaults:()=>invoke<string>("default_controls"),
 folder:(kind:string)=>invoke<void>("open_folder",{kind}),preload:()=>invoke<void>("force_preload"),
 start:(acceptMemory:boolean)=>invoke<void>("start",{acceptMemory}),stop:()=>invoke<void>("stop"),restart:()=>invoke<void>("restart"),
 agility:()=>invoke<void>("fetch_agility"),importVip:()=>invoke<View>("import_vip",{accepted:true}),diagnosticLog:(kind:string)=>invoke<string>("diagnostic_log",{kind}),enableMfg:()=>invoke<View>("enable_mfg",{accepted:true}),installMfg:()=>invoke<void>("install_mfg",{accepted:true}),graphicsProbe:(strict:boolean)=>invoke<void>("graphics_probe",{strict}),skip:()=>invoke<void>("skip_warm"),releases:()=>invoke<void>("open_releases")
};
