// Bounded pointer lighting; one pending paint per card, never a React re-render per pointer event.
import { useCallback,useEffect,useRef,type CSSProperties,type PointerEvent,type ReactNode } from "react";
export function GlowCard({children,className="",beam=false,onClick}:{children:ReactNode;className?:string;beam?:boolean;onClick?:()=>void}){
 const ref=useRef<HTMLDivElement>(null),frame=useRef(0),target=useRef({x:0,y:0});
 const leave=useCallback(()=>{
  if(frame.current)cancelAnimationFrame(frame.current);
  frame.current=0;
  if(ref.current)ref.current.dataset.highlight="false";
 },[]);
 useEffect(()=>()=>{if(frame.current)cancelAnimationFrame(frame.current);},[]);
 const move=useCallback((event:PointerEvent<HTMLDivElement>)=>{
  const el=ref.current;
  if(!el||event.pointerType==="touch"||el.closest(".reduced,.motion-balanced,.runtime-busy,.motion-inactive")){leave();return;}
  const rect=el.getBoundingClientRect();
  target.current={x:Math.max(0,Math.min(rect.width,event.clientX-rect.left)),y:Math.max(0,Math.min(rect.height,event.clientY-rect.top))};
  if(frame.current)return;
  frame.current=requestAnimationFrame(()=>{
    frame.current=0;const card=ref.current;
    if(!card||card.closest(".reduced,.motion-balanced,.runtime-busy,.motion-inactive")){leave();return;}
    card.style.setProperty("--gx",target.current.x+"px");card.style.setProperty("--gy",target.current.y+"px");card.dataset.highlight="true";
  });
 },[leave]);
 return <div ref={ref} className={"glow-card "+(onClick?"clickable ":"")+className} style={{"--gx":"50%","--gy":"0%"} as CSSProperties}
   data-highlight="false" onPointerMove={move} onPointerLeave={leave} onPointerCancel={leave} onClick={onClick}>
  <div className="glow-card-edge" aria-hidden="true"/><div className="glow-card-light" aria-hidden="true"/>
  {beam&&<div className="glow-card-beam" aria-hidden="true"><span/></div>}<div className="glow-card-body">{children}</div>
 </div>;
}
