import {useState,useRef} from "react";
import {bindingNames,controlLabels,controlValue,updateControl,hexKey,keyLabel,mouseVk,keyboardVk} from "../lib/controls";
type Props={text:string;disabled:boolean;onChange:(text:string)=>void};
export function ControlsEditor({text,disabled,onChange}:Props){
 const [raw,setRaw]=useState(false),[capture,setCapture]=useState<string|null>(null);
 const captured=useRef(false);
 function bind(key:string,slot:number,n:number){
   const values=controlValue(text,key);const pair=[values[0]||"00",values[1]||"00"];pair[slot]=hexKey(n);
   onChange(updateControl(text,key,pair));setCapture(null);captured.current=true;
 }
 return <div className="controls-editor">
  <div className="between"><p>Choose a binding, then press a key or click a mouse button while the binding is listening. Use Clear to unbind.</p><button type="button" className="secondary-button" onClick={()=>{setRaw(v=>!v);setCapture(null);}}>{raw?"Visual editor":"Raw file"}</button></div>
  {raw?<textarea aria-label="Controller and keyboard bindings" className="controls-text" value={text} disabled={disabled} rows={25} onChange={e=>onChange(e.target.value)}/>:<>
    <div className="control-options">
      <label>Mouse look<input type="checkbox" checked={(controlValue(text,"mouse")[0]||"1")==="1"} disabled={disabled} onChange={e=>onChange(updateControl(text,"mouse",[e.target.checked?"1":"0"]))}/></label>
      <label>Invert Y<input type="checkbox" checked={controlValue(text,"invert_y")[0]==="1"} disabled={disabled} onChange={e=>onChange(updateControl(text,"invert_y",[e.target.checked?"1":"0"]))}/></label>
      <label>Sensitivity<input aria-label="Sensitivity" type="number" step=".05" min=".05" max="20" value={controlValue(text,"sensitivity")[0]||"1"} disabled={disabled} onChange={e=>onChange(updateControl(text,"sensitivity",[e.target.value]))}/></label>
      <label>Deadzone<input aria-label="Deadzone" type="number" step=".05" min="0" max=".9" value={controlValue(text,"deadzone")[0]||"0.2"} disabled={disabled} onChange={e=>onChange(updateControl(text,"deadzone",[e.target.value]))}/></label>
    </div>
    {capture&&<div className="actions"><span className="accent">Listening for a key or mouse button…</span><button className="secondary-button" type="button" onClick={()=>{const [key,index]=capture.split(":");bind(key,Number(index),0);}}>Clear</button><button className="secondary-button" type="button" onClick={()=>setCapture(null)}>Cancel</button></div>}
    <div className="control-grid">{bindingNames.map(key=><div className="control-binding" key={key}><span className="control-key">{controlLabels[key]}</span>{[0,1].map(slot=>{
      const id=key+":"+slot;const active=capture===id;const value=controlValue(text,key)[slot]||"00";
      return <button type="button" key={id} disabled={disabled} className="key-capture" data-capturing={active} aria-label={controlLabels[key]+" binding "+(slot+1)+": "+keyLabel(value)}
        onClick={()=>{if(captured.current){captured.current=false;return;}setCapture(id);}}
        onKeyDown={e=>{if(!active)return;e.preventDefault();e.stopPropagation();const vk=keyboardVk(e.key,e.code,e.keyCode);if(vk){bind(key,slot,vk);captured.current=false;}}}
        onPointerDown={e=>{if(!active){captured.current=false;return;}e.preventDefault();const vk=mouseVk(e.button);if(vk)bind(key,slot,vk);}}
        onContextMenu={e=>e.preventDefault()}>{active?"Press key…":keyLabel(value)}</button>;
    })}</div>)}</div>
  </>}
 </div>
}
