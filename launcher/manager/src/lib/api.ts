import { invoke } from "@tauri-apps/api/core";
export type Specs = {cpu:string;threads:number;ramMb:number;gpu:{name:string;vramMb:number;vendor:string}|null;os:string;osBuild:number};
export type View = {config:Record<string,string>;specs:Specs;engineReady:boolean;diagReady:boolean;dlssReady:boolean;gameReady:boolean;agilityReady:boolean;commitMb:number;busy:boolean;run:RunSnapshot;configError:string|null;availableCommitMb:number;hags:boolean|null;fsrReady:boolean;version:string;cacheDir:string;logDir:string};
export type Status = {state:"idle"|"preparing"|"running"|"error";message:string};
export type Progress = {stage:string;detail:string;current:number;total:number};
export type RunSnapshot = {busy:boolean;status:Status;progress:Progress|null;canSkip:boolean;canRestart:boolean;stopping:boolean};
export const api = {
 state:()=>invoke<View>("state"), set:(key:string,value:string)=>invoke<View>("save_setting",{key,value}),
 path:(kind:string,path:string)=>invoke<View>("set_path",{kind,path}),resetCache:()=>invoke<View>("reset_cache_path"),
 recommended:()=>invoke<View>("recommended"),controls:()=>invoke<string>("get_controls"),
 saveControls:(text:string)=>invoke<void>("save_controls",{text}),defaults:()=>invoke<string>("default_controls"),
 folder:(kind:string)=>invoke<void>("open_folder",{kind}),preload:()=>invoke<void>("force_preload"),
 start:(acceptMemory:boolean)=>invoke<void>("start",{acceptMemory}),stop:()=>invoke<void>("stop"),restart:()=>invoke<void>("restart"),
 agility:()=>invoke<void>("fetch_agility"),skip:()=>invoke<void>("skip_warm"),releases:()=>invoke<void>("open_releases")
};
