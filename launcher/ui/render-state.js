'use strict';
// Preserve presentation state only within the same logical view. Never copy
// form values, credentials, checkbox confirmations or action state.
let lastRenderScope = null;
function renderScope(s){ return JSON.stringify([s.page]); }
function detailIdentity(node){
 if(node.id)return 'id:'+node.id;
 const label=node.querySelector(':scope > summary')?.textContent.trim();
 return label?'summary:'+label:'';
}
function uniqueDetails(root){
 const result=new Map();
 for(const el of root.querySelectorAll('details')){const key=detailIdentity(el);if(key)result.set(key,result.has(key)?null:el);}
 return result;
}
function captureRenderState(root,s){
 const scope=renderScope(s),same=lastRenderScope===scope;lastRenderScope=scope;
 if(!same)return null;
 const details=new Map();for(const [key,el] of uniqueDetails(root))if(el)details.set(key,el.open);
 const el=document.activeElement;let focus=null;
 if(el?.id&&root.contains(el)&&!el.disabled){focus={id:el.id,tag:el.tagName,type:el.type||''};if(typeof el.selectionStart==='number')focus.selection=[el.selectionStart,el.selectionEnd,el.selectionDirection];}
 return {scope,details,focus};
}
function restoreRenderState(root,s,snapshot){
 if(!snapshot||snapshot.scope!==renderScope(s))return;
 for(const [key,el] of uniqueDetails(root))if(el&&snapshot.details.has(key))el.open=snapshot.details.get(key);
 const f=snapshot.focus;if(!f)return;
 // Use getElementById rather than interpolating untrusted values into selectors.
 const el=document.getElementById(f.id);
 if(!el||!root.contains(el)||el.disabled||el.tagName!==f.tag||(el.type||'')!==f.type||!el.getClientRects().length)return;
 el.focus({preventScroll:true});
 if(f.selection&&typeof el.setSelectionRange==='function'){try{el.setSelectionRange(...f.selection)}catch{/* unsupported input type */}}
}
