import {test} from "node:test";
import assert from "node:assert/strict";
import {defaultPreferences,parsePreferences,startupPage,restoreSection} from "../src/lib/preferences.ts";
test("workspace preferences recover from invalid values and storage",()=>{
 assert.deepEqual(parsePreferences("{broken"),defaultPreferences);
 assert.deepEqual(parsePreferences('{"startup":"bad","rememberScroll":false,"density":"compact","scenery":"muted","confirmLaunch":true}'),{startup:"launcher",rememberScroll:false,confirmLaunch:true,density:"compact",scenery:"muted"});
 assert.deepEqual(parsePreferences('[]'),defaultPreferences);
});
test("startup routes and sections use only known destinations",()=>{
 assert.equal(startupPage(defaultPreferences,"system"),"play");
 assert.equal(startupPage({...defaultPreferences,startup:"last"},"controls"),"controls");
 assert.equal(startupPage({...defaultPreferences,startup:"last"},"invalid"),"play");
 assert.equal(restoreSection("appearance"),"appearance");assert.equal(restoreSection("invalid"),"graphics");
});
