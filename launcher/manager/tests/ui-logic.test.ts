import {test} from "node:test";
import assert from "node:assert/strict";
import {launchIssue,memoryWarning,optionDisabled,progressPercent,resolutionLabel,graphicsTabs,runtimeKeys,usesMfg} from "../src/lib/logic.ts";
import type {View} from "../src/lib/api.ts";
function state(overrides:Partial<View>={}):View{
 return {config:{resolution:"1440",dlss:"balanced",framegen:"0",display:"fullscreen",build:"release"},specs:{cpu:"Test",threads:8,ramMb:32768,gpu:{name:"NVIDIA RTX 4070",vramMb:12288,vendor:"NVIDIA"},os:"Windows 11",osBuild:26000},engineReady:true,gameReady:true,diagReady:false,dlssReady:true,fgReady:true,streamlinePath:"C:\\sdk",streamlineMissing:[],fidelityfxPath:"C:\\fsr",mfgCachePresent:false,mfgCacheState:"missing",cacheUnavailable:false,mfgProbe:{status:"not-tested",message:""},rtxSeries:4,vipImportAvailable:false,saveDir:"C:\\saves",agilityReady:true,commitMb:60*1024,availableCommitMb:40*1024,hags:true,fsrReady:true,busy:false,run:{busy:false,status:{state:"idle",message:"Ready"},progress:null,canSkip:false,canRestart:false,stopping:false},configError:null,version:"0.8.2",cacheDir:"C:\\cache",logDir:"C:\\logs",...overrides};
}
test("progress uses real totals and clamps invalid ranges",()=>{
 assert.equal(progressPercent(null),null);
 assert.equal(progressPercent({stage:"shaders",detail:"",current:10,total:0}),null);
 assert.equal(progressPercent({stage:"warm",detail:"",current:12,total:10}),100);
 assert.equal(progressPercent({stage:"warm",detail:"",current:-1,total:10}),0);
});
test("resolution labels use actual ultrawide dimensions",()=>assert.equal(resolutionLabel("3440"),"3440 × 1440"));
test("memory warnings account for current availability",()=>{
 assert.equal(memoryWarning(state()),false);
 assert.equal(memoryWarning(state({availableCommitMb:0})),true);
 assert.equal(memoryWarning(state({commitMb:0,availableCommitMb:0})),false);
});
test("launch is blocked for missing runtime and unsupported frame generation",()=>{
 assert.equal(launchIssue(state()),null);
 assert.ok(launchIssue(state({engineReady:false})));
 assert.ok(optionDisabled(state(),"framegen","3"));
 assert.ok(optionDisabled(state({hags:false}),"framegen","1"));
 assert.ok(optionDisabled(state({fsrReady:false}),"framegen","fsr"));
 assert.ok(launchIssue(state({configError:"Permission denied"})));
 assert.ok(launchIssue(state({config:{...state().config,framegen:"1",display:"windowed"}})));
});

test("graphics tab groups cover each setting exactly once",()=>{
 const keys=graphicsTabs.flatMap(t=>[...t.keys]);assert.equal(graphicsTabs.length,3);assert.equal(new Set(keys).size,keys.length);
 assert.deepEqual([...keys,...runtimeKeys].sort(),["resolution","display","water","ambient","dlss","dlss_preset","framegen","fps","vram","textures","profile","priority","build","log"].sort());
});
test("FG matrix distinguishes RTX 20/30 mod, RTX 40 and RTX 50",()=>{
 for(const series of [0,2,3,4,5]){
  for(const enabled of ["0","1"]){
   const v=state({rtxSeries:series,config:{...state().config,mfg_unlocker:enabled}});
   assert.equal(optionDisabled(v,"framegen","1"),!(series>=4||([2,3].includes(series)&&enabled==="1")));
   for(const multiplier of ["3","4","5","6"])assert.equal(optionDisabled(v,"framegen",multiplier),!(series===5||([2,3].includes(series)&&enabled==="1")));
  }
 }
 assert.ok(optionDisabled(state({fgReady:false}),"framegen","1"));
 const legacy=state({rtxSeries:3,config:{...state().config,mfg_unlocker:"1",framegen:"1"}});
 assert.equal(usesMfg(legacy),true);assert.ok(launchIssue(legacy)?.includes("Verify"));
 assert.equal(launchIssue({...legacy,mfgCachePresent:true,mfgCacheState:"verified"}),null);
 assert.ok(launchIssue({...legacy,mfgCachePresent:true,mfgCacheState:"invalid"})?.includes("integrity"));
});
test("FSR 3 and Lossless Scaling respect dependency rules",()=>{
 assert.ok(optionDisabled(state({config:{...state().config,dlss:"off",resolution:"1440"}}),"framegen","fsr"));
 assert.equal(optionDisabled(state({config:{...state().config,dlss:"off",resolution:"1080"}}),"framegen","fsr"),false);
 assert.ok(optionDisabled(state({config:{...state().config,framegen:"lossless"}}),"display","fullscreen"));
});

test("old incompatible Lossless profile must be corrected before launch",()=>{
 assert.ok(launchIssue(state({config:{...state().config,framegen:"lossless",display:"fullscreen"}}))?.includes("windowed"));
});

test("missing configured cache is a library issue, not a silent fallback",()=>{
 assert.ok(launchIssue(state({cacheUnavailable:true}))?.includes("cache"));
});
