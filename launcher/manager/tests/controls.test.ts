import {test} from "node:test";
import assert from "node:assert/strict";
import {controlValue,updateControl,keyLabel,keyboardVk,mouseVk,hexKey} from "../src/lib/controls.ts";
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
