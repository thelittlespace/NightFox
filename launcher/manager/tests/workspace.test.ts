import {test} from "node:test";
import assert from "node:assert/strict";
import {filterTargets,navDirection,nextPollDelay,quickTargets} from "../src/lib/workspace.ts";
test("quick jump reaches all pages and graphic categories without executing actions",()=>{
 assert.equal(filterTargets("MFG winmm")[0]?.tab,"upscaling");
 assert.equal(filterTargets("auflösung")[0]?.tab,"display");
 assert.equal(filterTargets("fps")[0]?.tab,"performance");
 assert.equal(filterTargets("steuerung")[0]?.page,"controls");
 assert.equal(filterTargets("log fehler")[0]?.page,"system");
 assert.equal(filterTargets("animationen voll")[0]?.section,"appearance");
 assert.equal(filterTargets("backup config")[0]?.section,"maintenance");
 assert.deepEqual(filterTargets("not a real page"),[]);
 assert.equal(new Set(quickTargets.map(t=>t.id)).size,quickTargets.length);
});
test("navigation and polling avoid unnecessary work",()=>{
 assert.equal(navDirection("play","controls"),1);assert.equal(navDirection("controls","play"),-1);
 assert.equal(nextPollDelay(true,true),500);assert.equal(nextPollDelay(false,true),2200);assert.equal(nextPollDelay(true,false),3000);
});
