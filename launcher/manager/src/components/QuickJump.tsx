import {useEffect,useRef,useState} from "react";
import {motion} from "motion/react";
import {Search,ArrowRight,CornerDownLeft,X} from "lucide-react";
import {filterTargets,type Jump} from "../lib/workspace";

export function QuickJump({onChoose,onClose,motionOn,spatial}:{onChoose:(target:Jump)=>void;onClose:()=>void;motionOn:boolean;spatial:boolean}){
 const ref=useRef<HTMLDialogElement>(null),input=useRef<HTMLInputElement>(null);
 const [query,setQuery]=useState(""),[index,setIndex]=useState(0);
 const results=filterTargets(query);const selected=Math.min(index,Math.max(0,results.length-1));
 useEffect(()=>{
  const dialog=ref.current,previous=document.activeElement as HTMLElement|null;
  if(dialog&&!dialog.open)dialog.showModal();
  input.current?.focus();
  return()=>{if(dialog?.open)dialog.close();if(previous?.isConnected)previous.focus({preventScroll:true});};
 },[]);
 useEffect(()=>{document.getElementById("quick-option-"+selected)?.scrollIntoView({block:"nearest"});},[selected]);
 return <motion.dialog ref={ref} className="cas-dialog native-dialog quick-dialog" aria-label="Quick jump" initial={motionOn?{opacity:0,scale:spatial ? .96 : 1,y:spatial?12:0}:false} animate={{opacity:1,scale:1,y:0}} transition={{duration:motionOn ? .18 : 0,ease:[.16,1,.3,1]}}
   onCancel={e=>{e.preventDefault();onClose();}}>
  <div className="quick-heading"><Search size={20}/><input ref={input} value={query} aria-label="Search NightFox" placeholder="Jump to a setting or page…" role="combobox" aria-expanded="true" aria-controls="quick-results" aria-activedescendant={results.length?"quick-option-"+selected:undefined} autoComplete="off"
    onChange={e=>{setQuery(e.target.value);setIndex(0);}}
    onKeyDown={e=>{
      if(e.key==="ArrowDown"||e.key==="ArrowUp"){e.preventDefault();if(results.length)setIndex((selected+(e.key==="ArrowDown"?1:results.length-1))%results.length);}
      else if(e.key==="Enter"&&results[selected]){e.preventDefault();onChoose(results[selected]);}
    }}/><button type="button" className="quick-close" onClick={onClose} aria-label="Close quick jump"><X size={18}/></button></div>
  <div id="quick-results" role="listbox" aria-label="Matching pages" className="quick-results">
   {results.map((target,i)=><button type="button" id={"quick-option-"+i} key={target.id} role="option" aria-selected={i===selected} tabIndex={-1} onPointerMove={()=>setIndex(i)} onClick={()=>onChoose(target)}>
    <div><strong>{target.title}</strong><small>{target.description}</small></div><ArrowRight size={17}/></button>)}
   {!results.length&&<p className="quick-empty">No matching page. Try DLSS, MFG, FPS, controls or logs.</p>}
  </div>
  <div className="quick-footer"><span>↑ ↓ Navigate</span><span><CornerDownLeft size={13}/> Open</span><span>Esc Close</span></div>
 </motion.dialog>
}
