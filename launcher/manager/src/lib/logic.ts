import type { View, Progress } from "./api.ts";

export function memoryWarning(view: Pick<View,"commitMb"|"availableCommitMb">):boolean {
 return (view.commitMb>0 && view.commitMb<52*1024) ||
   (view.commitMb>0 && view.availableCommitMb<32*1024);
}
export function progressPercent(progress:Progress|null):number|null {
 if(!progress || !Number.isFinite(progress.total) || progress.total<=0 || !Number.isFinite(progress.current)) return null;
 return Math.max(0,Math.min(100,Math.round(progress.current/progress.total*100)));
}
export function resolutionLabel(value:string):string {
 return ({"1080":"1080p","1440":"1440p","3440":"3440 × 1440","4k":"4K"} as Record<string,string>)[value]||value||"—";
}
export function rtxSeries(view:View):number {return view.rtxSeries;}
export function isDlssFg(value:string):boolean{return ["1","3","4","5","6"].includes(value);}
export function usesMfg(view:View):boolean {
 return [2,3].includes(view.rtxSeries)&&view.config.mfg_unlocker==="1"&&isDlssFg(view.config.framegen)&&view.config.dlss!=="off";
}
export const graphicsTabs = [
 {id:"display",label:"Image & Display",keys:["resolution","display","water","ambient"]},
 {id:"upscaling",label:"DLSS & Frame Generation",keys:["dlss","dlss_preset","framegen"]},
 {id:"performance",label:"Performance",keys:["fps","vram","textures"]},
] as const;
export type GraphicsTab=(typeof graphicsTabs)[number]["id"];
export const runtimeKeys=["profile","priority","build","log"] as const;
export function optionDisabled(view:View,key:string,value:string):boolean{
 const c=view.config, series=rtxSeries(view), dlss=c.dlss;
 if(key==="build" && value==="diag") return !view.diagReady;
 if(key==="dlss" && value!=="off") return !view.dlssReady || (["fsr","lossless"].includes(c.framegen)&&["quality","dlaa"].includes(value));
 if(key==="dlss_preset"&&value!=="default")return dlss==="off"||!view.dlssReady;
 if(key==="display"&&c.framegen==="lossless"&&value!=="windowed")return true;
 if(key==="framegen"){
   if(isDlssFg(value)) return !view.fgReady || dlss==="off" || !(series>=5||(series===4&&value==="1")||([2,3].includes(series)&&c.mfg_unlocker==="1")) || view.hags===false;
   if(value==="fsr")return !view.fsrReady || (c.resolution!=="1080" && dlss==="off");
 }
 return false;
}
export function launchIssue(view:View):string|null {
 if(view.configError)return view.configError;
 if(!view.engineReady)return "The NightFox engine (nightfox-engine.exe or victory.exe) is missing next to NightFox.exe.";
 if(view.cacheUnavailable)return "The configured shader cache folder is unavailable. Check Library or restore the default cache.";
 if(!view.agilityReady)return "Install the Microsoft Direct3D 12 runtime in System.";
 const c=view.config;
 if(c.build==="diag"&&!view.diagReady)return "The diagnostic engine is missing. Select Release in Settings.";
 if(optionDisabled(view,"dlss",c.dlss))return "Select the NVIDIA Streamline SDK or disable DLSS in Settings.";
 if(optionDisabled(view,"framegen",c.framegen))return "The selected frame generation mode is unavailable. Review Settings and System.";
 if(c.framegen==="lossless"&&c.display!=="windowed")return "Lossless Scaling requires windowed mode.";
 if(isDlssFg(c.framegen)&&c.display!=="fullscreen")return "DLSS frame generation requires fullscreen display mode.";
 if(usesMfg(view)&&view.mfgCacheState==="invalid")return "MFG Unlocker failed integrity verification. Use Verify / Install to repair it.";
 if(usesMfg(view)&&!view.mfgCachePresent)return "Verify / Install the optional MFG Unlocker in DLSS & Frame Generation.";
 if(["fsr","lossless"].includes(c.framegen)&&["quality","dlaa"].includes(c.dlss))return "Use Balanced, Performance or Off for this frame generation mode.";
 return null;
}
