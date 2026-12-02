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
  return value==="off"?"off":value==="cinematic"?"cinematic":"balanced";
}
export function sceneBudget(mode:MotionMode,width:number,height:number,dpr:number){
  const area=Math.max(0,width)*Math.max(0,height);
  if(mode==="off"||area===0)return {fps:0,count:0,ratio:1,depth:0};
  const cinematic=mode==="cinematic";
  return {fps:cinematic?60:30,count:Math.min(cinematic?64:36,Math.max(12,Math.floor(area/(cinematic?22000:38000)))),
    ratio:clamp(dpr||1,1,cinematic?1.5:1.15),depth:cinematic?1:0.65};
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
