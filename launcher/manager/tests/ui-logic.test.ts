import {test} from "node:test";
import assert from "node:assert/strict";
import {launchIssue,memoryWarning,optionDisabled,progressPercent,resolutionLabel} from "../src/lib/logic.ts";
import type {View} from "../src/lib/api.ts";
function state(overrides:Partial<View>={}):View{
 return {config:{resolution:"1440",dlss:"balanced",framegen:"0",display:"fullscreen",build:"release"},specs:{cpu:"Test",threads:8,ramMb:32768,gpu:{name:"NVIDIA RTX 4070",vramMb:12288,vendor:"NVIDIA"},os:"Windows 11",osBuild:26000},engineReady:true,gameReady:true,diagReady:false,dlssReady:true,agilityReady:true,commitMb:60*1024,availableCommitMb:40*1024,hags:true,fsrReady:true,busy:false,run:{busy:false,status:{state:"idle",message:"Ready"},progress:null,canSkip:false,canRestart:false,stopping:false},configError:null,version:"0.8.2",cacheDir:"C:\\cache",logDir:"C:\\logs",...overrides};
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
