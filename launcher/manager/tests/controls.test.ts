import {test} from "node:test";
import assert from "node:assert/strict";
import {controlValue,updateControl,keyLabel,keyboardVk,mouseVk,hexKey,filteredBindings,duplicateBindings} from "../src/lib/controls.ts";
test("visual controls preserve unrelated entries and comments",()=>{
 const text="# comment\na 0D 20\nmouse 1\n";
 assert.equal(updateControl(text,"a",["41","42"]),"# comment\na 41 42\nmouse 1\n");
 assert.deepEqual(controlValue(text,"a"),["0D","20"]);
 assert.equal(updateControl(text,"deadzone",["0.2"]),text+"deadzone 0.2\n");
});
test("keyboard and mouse bindings use Windows virtual key codes",()=>{
 assert.equal(keyboardVk("a","KeyA",65),65);
 assert.equal(keyboardVk("1","Numpad1",97),97);
 assert.equal(keyboardVk("F2","F2",113),113);
 assert.equal(mouseVk(2),2);
 assert.equal(keyLabel(hexKey(32)),"Space");
});

test("control filter and duplicate warnings preserve intentional sharing",()=>{
 assert.ok(filteredBindings("move").includes("move_up"));assert.equal(filteredBindings("unknown").length,0);
 assert.deepEqual(duplicateBindings("a 41 00\nb 41 42\nx 00 00\n"),[{key:"A",actions:["A","B"]}]);
 assert.deepEqual(duplicateBindings("a 41 41\nb 00 00\n"),[]);
});
