import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { approach, canAnimate, clamp, pointerUnit, motionMode, sceneBudget, frameStep, scrollOffset, motionFeatures, coastOffset } from "../src/lib/motion.ts";

test("pointer depth is bounded and zero-sized views remain neutral", () => {
  assert.deepEqual(pointerUnit(50, 25, 100, 50), { x: 0, y: 0 });
  assert.deepEqual(pointerUnit(-30, 200, 100, 100), { x: -1, y: 1 });
  assert.deepEqual(pointerUnit(20, 20, 0, 0), { x: 0, y: 0 });
  assert.equal(clamp(Infinity, -1, 1), 0);
});
test("damped motion is time-based and does not overshoot", () => {
  const a = Array.from({length: 30}).reduce<number>((x) => approach(x, 1, 1/30), 0);
  const b = Array.from({length: 60}).reduce<number>((x) => approach(x, 1, 1/60), 0);
  assert.ok(Math.abs(a-b) < .000001);
  assert.ok(a > .99 && a < 1);
  assert.equal(approach(0, 1, -1), 0);
});
test("ambient motion stops for user preference, runtime activity, hidden or unfocused window", () => {
  assert.equal(canAnimate(true,false,false,true), true);
  assert.equal(canAnimate(false,false,false,true), false);
  assert.equal(canAnimate(true,true,false,true), false);
  assert.equal(canAnimate(true,false,true,true), false);
  assert.equal(canAnimate(true,false,false,false), false);
});
test("coastal layers remain bundled local vector artwork", () => {
  for (const name of ["nightfox-coast.svg","coast-palms.svg"]) {
    const svg = readFileSync(new URL("../src/assets/"+name,import.meta.url),"utf8");
    assert.match(svg,/viewBox="0 0 1600 1000"/);
    assert.match(svg,/94d551915ed113dd8a8998035da0a61d1567be3b/);
    assert.doesNotMatch(svg,/<script\b|<foreignObject\b|(?:href|src)="https?:/i);
  }
  const palms = readFileSync(new URL("../src/assets/coast-palms.svg",import.meta.url),"utf8");
  assert.match(palms,/M154 1000c35-176/);
  assert.match(palms,/M1457 1000c-47-179/);
  const sky = readFileSync(new URL("../src/assets/nightfox-coast.svg",import.meta.url),"utf8");
  assert.match(sky,/id="foxglow"/);
  assert.match(sky,/M580 762v-62/);
});

test("motion modes migrate old preferences and bound GPU work",()=>{
 assert.equal(motionMode("on"),"balanced");assert.equal(motionMode("off"),"off");assert.equal(motionMode("cinematic"),"cinematic");
 assert.equal(sceneBudget("off",3840,2160,3).fps,0);
 assert.equal(sceneBudget("balanced",3840,2160,3).count,0);
 assert.equal(sceneBudget("balanced",3840,2160,3).fps,0);
 assert.equal(sceneBudget("cinematic",3840,2160,3).count,96);
 assert.ok(sceneBudget("balanced",3840,2160,3).ratio<=1.15);
 assert.equal(sceneBudget("cinematic",0,2160,2).count,0);
});
test("frame pacing caps work and discards long inactive deltas",()=>{
 assert.equal(frameStep(110,100,30).draw,false);
 assert.equal(frameStep(116,100,60).draw,true);
 assert.equal(frameStep(10000,100,60).dt,.08);
 assert.equal(frameStep(100,0,0).draw,false);
 assert.equal(scrollOffset(300,120),120);
 assert.equal(scrollOffset(-10,120),0);
});

test("full and reduced are distinct feature sets",()=>{
 assert.deepEqual(motionFeatures("cinematic",true),{ambient:true,spatial:true,transitions:true,duration:.26});
 assert.deepEqual(motionFeatures("balanced",true),{ambient:false,spatial:false,transitions:true,duration:.12});
 assert.deepEqual(motionFeatures("off",true),{ambient:false,spatial:false,transitions:false,duration:0});
 assert.deepEqual(motionFeatures("cinematic",false),motionFeatures("off",true));
 assert.equal(motionMode("full"),"cinematic");
 assert.notDeepEqual(coastOffset(0,0,0),coastOffset(6,0,0));
 assert.ok(Math.abs(coastOffset(10,100,-100).palmX)<=23);
});
