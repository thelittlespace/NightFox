import type {Page,SettingsSection} from "./workspace";
export type WorkspacePreferences={startup:"launcher"|"last";rememberScroll:boolean;confirmLaunch:boolean;density:"comfortable"|"compact";scenery:"normal"|"muted"|"high-contrast"};
export const defaultPreferences:WorkspacePreferences={startup:"launcher",rememberScroll:true,confirmLaunch:false,density:"comfortable",scenery:"normal"};
export function parsePreferences(raw:string|null):WorkspacePreferences{
 try{
  const v=JSON.parse(raw||"null");
  if(!v||typeof v!=="object"||Array.isArray(v))return {...defaultPreferences};
  return {startup:v.startup==="last"?"last":"launcher",
   rememberScroll:typeof v.rememberScroll==="boolean"?v.rememberScroll:true,
   confirmLaunch:v.confirmLaunch===true,
   density:v.density==="compact"?"compact":"comfortable",
   scenery:v.scenery==="muted"||v.scenery==="high-contrast"?v.scenery:"normal"};
 }catch{return {...defaultPreferences};}
}
export function startupPage(prefs:WorkspacePreferences,last:string|null):Page{
 return prefs.startup==="last"&&["play","library","settings","system","controls"].includes(last||"")?last as Page:"play";
}
export function restoreSection(last:string|null):SettingsSection{
 return ["graphics","profiles","appearance","maintenance"].includes(last||"")?last as SettingsSection:"graphics";
}
export function localValue(key:string):string|null{try{return localStorage.getItem(key);}catch{return null;}}
export function saveLocal(key:string,value:string):boolean{try{localStorage.setItem(key,value);return true;}catch{return false;}}
