import {useLayoutEffect,useRef,type ReactNode} from "react";
import {motion} from "motion/react";
import {scrollOffset,type MotionMode} from "../lib/motion";
import type {Page} from "../lib/workspace";

export function WorkspaceScreen({page,direction,mode,animated,rememberScroll,positions,children}:{page:Page;direction:number;mode:MotionMode;animated:boolean;rememberScroll:boolean;positions:{current:Partial<Record<Page,number>>};children:ReactNode}){
 const ref=useRef<HTMLElement>(null),remember=useRef(rememberScroll);remember.current=rememberScroll;
 useLayoutEffect(()=>{
  const el=ref.current;if(!el)return;
  const saved=remember.current?(positions.current[page]||0):0;
  const restore=()=>{el.scrollTop=scrollOffset(saved,el.scrollHeight-el.clientHeight);};
  restore();
  // Fonts and child layout may settle on the next frame. Preserve the recorded
  // position once after mount, but never fight subsequent user scrolling.
  const frame=requestAnimationFrame(restore);
  return()=>cancelAnimationFrame(frame);
 },[page,positions]);
 return <motion.section ref={ref} className="screen-stage page" data-page={page} tabIndex={0} aria-label="Workspace content"
   initial={animated?{opacity:mode==="cinematic" ? .25 : 0,x:mode==="cinematic"?direction*13:0}:false} animate={{opacity:1,x:0}} exit={animated?{opacity:0,x:mode==="cinematic"?-direction*7:0}:{opacity:1,x:0}}
   transition={{duration:animated?(mode==="cinematic" ? .22 : .11):0,ease:[.2,.82,.22,1]}} onScroll={e=>{if(remember.current)positions.current[page]=e.currentTarget.scrollTop;}}>
   {children}
 </motion.section>;
}
