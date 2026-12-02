/** Small, pure motion helpers shared by the coast, tilt and tests. */
export function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, Number.isFinite(value) ? value : 0));
}

export function pointerUnit(x: number, y: number, width: number, height: number) {
  return {
    x: width > 0 ? clamp(x / width, 0, 1) * 2 - 1 : 0,
    y: height > 0 ? clamp(y / height, 0, 1) * 2 - 1 : 0,
  };
}

/** Time-based exponential easing: stable at 30, 60 or 120 Hz. */
export function approach(current: number, target: number, dt: number, speed = 7) {
  return current + (target - current) * (1 - Math.exp(-Math.max(0, speed) * clamp(dt, 0, 0.1)));
}

export function canAnimate(enabled: boolean, busy: boolean, hidden: boolean, focused: boolean) {
  return enabled && !busy && !hidden && focused;
}


export type MotionMode = "cinematic" | "balanced" | "off";
export function motionMode(value:string|null):MotionMode{
  return value==="off"?"off":value==="cinematic"||value==="full"?"cinematic":"balanced";
}
/** Separate feature gates, not just different particle densities. */
export function motionFeatures(mode:MotionMode,active:boolean){
  return {
    ambient:mode==="cinematic"&&active,
    spatial:mode==="cinematic"&&active,
    transitions:active&&mode!=="off",
    duration:active?(mode==="cinematic" ? .26 : mode==="balanced" ? .12 : 0):0,
  };
}
export function sceneBudget(mode:MotionMode,width:number,height:number,dpr:number){
  const area=Math.max(0,width)*Math.max(0,height);
  if(mode!=="cinematic"||area===0)return {fps:0,count:0,ratio:1,depth:0};
  return {fps:60,count:Math.min(96,Math.max(24,Math.floor(area/13500))),
    ratio:clamp(dpr||1,1,1.5),depth:1};
}
/** Slow continuous motion, even while the pointer is stationary. */
export function coastOffset(elapsed:number,x:number,y:number){
 const t=Number.isFinite(elapsed)?Math.max(0,elapsed):0;
 const px=clamp(x,-1,1),py=clamp(y,-1,1);
 return {
  skyX:Math.sin(t*.15)*3+px*9,skyY:Math.cos(t*.11)*2+py*5,
  palmX:Math.sin(t*.12+.8)*4+px*19,palmY:Math.sin(t*.09)*2+py*10,
  lightX:px*34,lightY:py*22,
 };
}
export function frameStep(now:number,last:number,fps:number){
  if(!Number.isFinite(now)||fps<=0)return {draw:false,dt:0};
  const interval=1000/fps;
  if(last>0&&now-last<interval-1)return {draw:false,dt:0};
  return {draw:true,dt:last>0?clamp((now-last)/1000,0,.08):0};
}
export function scrollOffset(saved:number,max:number):number{
  return clamp(saved,0,Math.max(0,max));
}
