// Local VIP coast artwork and Leila-inspired depth/motion. No external assets.
import { useEffect, useRef } from "react";
import { approach, canAnimate, pointerUnit, sceneBudget, frameStep, type MotionMode } from "../lib/motion";

type Star={x:number;y:number;size:number;phase:number;speed:number;color:string};
const COLORS=["#bd9aff","#77dfec","#ef91d1"] as const;

export function Backdrop({mode,busy}:{mode:MotionMode;busy:boolean}){
 const root=useRef<HTMLDivElement>(null),sky=useRef<HTMLDivElement>(null),foreground=useRef<HTMLDivElement>(null),glow=useRef<HTMLDivElement>(null),canvas=useRef<HTMLCanvasElement>(null);
 useEffect(()=>{
  const element=root.current,far=sky.current,near=foreground.current,halo=glow.current,el=canvas.current;
  const ctx=el?.getContext("2d");if(!element||!far||!near||!halo||!el||!ctx)return;
  let width=0,height=0,frame=0,last=0,elapsed=0,focused=document.hasFocus();
  let budget=sceneBudget(mode,0,0,1),stars:Star[]=[];
  let tx=0,ty=0,px=0,py=0;
  let pointerActive=false;
  const allowed=()=>canAnimate(mode!=="off",busy,document.hidden,focused);
  function paint(dt:number){
   elapsed+=dt;
   px=approach(px,tx,dt,7);py=approach(py,ty,dt,7);
   const d=budget.depth;
   far!.style.transform="translate3d("+(px*7*d).toFixed(2)+"px,"+(py*4*d).toFixed(2)+"px,0) scale(1.035)";
   near!.style.transform="translate3d("+(px*16*d).toFixed(2)+"px,"+(py*9*d).toFixed(2)+"px,0) scale(1.055)";
   halo!.style.transform="translate3d("+(px*18*d).toFixed(2)+"px,"+(py*13*d).toFixed(2)+"px,0)";
   ctx!.clearRect(0,0,width,height);
   for(const star of stars){
    const x=(star.x+Math.sin(elapsed*.16+star.phase)*11+width)%width;
    const y=((star.y-elapsed*star.speed)%height+height)%height;
    const twinkle=.23+(.5+.5*Math.sin(elapsed*.78+star.phase))*.46;
    // A soft halo on only the brightest particles, with no expensive blur filter.
    ctx!.fillStyle=star.color;
    if(mode==="cinematic"&&star.size>1.3){ctx!.globalAlpha=twinkle*.12;ctx!.beginPath();ctx!.arc(x,y,star.size*3,0,Math.PI*2);ctx!.fill();}
    ctx!.globalAlpha=twinkle;ctx!.beginPath();ctx!.arc(x,y,star.size,0,Math.PI*2);ctx!.fill();
   }
   ctx!.globalAlpha=1;
  }
  function stop(){
   if(frame)cancelAnimationFrame(frame);frame=0;last=0;
   element!.dataset.active="false";element!.dataset.pointer="false";pointerActive=false;
   px=py=tx=ty=0;
   far!.style.transform="";near!.style.transform="";halo!.style.transform="";
   ctx!.clearRect(0,0,width,height);
  }
  function draw(now:number){
   frame=0;if(!allowed()){stop();return;}
   const step=frameStep(now,last,budget.fps);
   if(step.draw){last=now;paint(step.dt);}
   frame=requestAnimationFrame(draw);
  }
  function start(){
   if(!allowed()||width<1||height<1||!budget.fps){stop();return;}
   element!.dataset.active="true";
   if(!frame){last=0;frame=requestAnimationFrame(draw);}
  }
  function resize(){
   const w=Math.max(0,element!.clientWidth),h=Math.max(0,element!.clientHeight);
   const next=sceneBudget(mode,w,h,window.devicePixelRatio||1);
   if(w===width&&h===height&&next.ratio===budget.ratio){start();return;}
   width=w;height=h;budget=next;
   el!.width=Math.round(w*budget.ratio);el!.height=Math.round(h*budget.ratio);
   ctx!.setTransform(budget.ratio,0,0,budget.ratio,0,0);
   // Stable distribution after resize, without random flashes.
   stars=Array.from({length:budget.count},(_,i)=>{
    const phase=(i*2.39996323)%(2*Math.PI),n=(i*0.61803398875)%1;
    return {x:(.04+.92*n)*w,y:((i*.754877666+0.13)%1)*h,size:.55+((i*17)%19)/19*1.1,speed:2.5+((i*13)%23)/23*6,phase,color:COLORS[i%3]};
   });
   start();
  }
  function pointer(event:PointerEvent){
   if(!allowed()||event.pointerType==="touch")return;
   const r=element!.getBoundingClientRect();
   const target=pointerUnit(event.clientX-r.left,event.clientY-r.top,width,height);
   tx=target.x;ty=target.y;
   if(!pointerActive){pointerActive=true;element!.dataset.pointer="true";}
  }
  function leave(){tx=ty=0;pointerActive=false;element!.dataset.pointer="false";}
  function focus(){focused=true;start();}
  function blur(){focused=false;stop();}
  function visibility(){if(document.hidden)stop();else{focused=document.hasFocus();start();}}
  const observer=new ResizeObserver(resize);observer.observe(element);
  window.addEventListener("pointermove",pointer,{passive:true});document.documentElement.addEventListener("pointerleave",leave);
  window.addEventListener("focus",focus);window.addEventListener("blur",blur);document.addEventListener("visibilitychange",visibility);
  resize();
  return()=>{stop();observer.disconnect();window.removeEventListener("pointermove",pointer);document.documentElement.removeEventListener("pointerleave",leave);window.removeEventListener("focus",focus);window.removeEventListener("blur",blur);document.removeEventListener("visibilitychange",visibility);};
 },[mode,busy]);
 return <div className="cosmos coast-scene" ref={root} aria-hidden="true" data-active="false" data-pointer="false">
   <div className="coast-sky" ref={sky}/><div className="coast-aurora"/><div className="coast-reflection"/><div className="coast-pointer-light" ref={glow}/><div className="coast-palms" ref={foreground}/><div className="coast-vignette"/><canvas className="coast-stars" ref={canvas}/>
 </div>;
}
