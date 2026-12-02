export const bindingNames=["menu","view","a","b","x","y","up","down","left","right","lb","rb","ls","rs","lt","rt","move_up","move_down","move_left","move_right","look_up","look_down","look_left","look_right"] as const;
export const controlLabels:Record<string,string>={menu:"Menu",view:"View",a:"A",b:"B",x:"X",y:"Y",up:"D-pad up",down:"D-pad down",left:"D-pad left",right:"D-pad right",lb:"Left bumper",rb:"Right bumper",ls:"Left stick click",rs:"Right stick click",lt:"Left trigger",rt:"Right trigger",move_up:"Move forward",move_down:"Move back",move_left:"Move left",move_right:"Move right",look_up:"Look up",look_down:"Look down",look_left:"Look left",look_right:"Look right"};
export function controlValue(text:string,key:string):string[]{
 const line=text.split(/\r?\n/).find(l=>l.trim().split(/\s+/)[0]===key);
 return line?line.trim().split(/\s+/).slice(1):[];
}
export function updateControl(text:string,key:string,values:string[]):string{
 const lines=text.split(/\r?\n/);const i=lines.findIndex(l=>l.trim().split(/\s+/)[0]===key);
 const line=key+" "+values.join(" ");
 if(i>=0)lines[i]=line;else{if(lines.at(-1)==="")lines.pop();lines.push(line);}
 return lines.join("\n").replace(/\n*$/,"\n");
}
export function hexKey(value:number):string{return Math.min(255,Math.max(0,value)).toString(16).toUpperCase().padStart(2,"0");}
const named:Record<number,string>={0:"Unbound",1:"Mouse L",2:"Mouse R",4:"Mouse M",5:"Mouse 4",6:"Mouse 5",8:"Backspace",9:"Tab",13:"Enter",16:"Shift",17:"Ctrl",18:"Alt",27:"Esc",32:"Space",33:"PgUp",34:"PgDn",35:"End",36:"Home",37:"←",38:"↑",39:"→",40:"↓",45:"Insert",46:"Delete"};
export function keyLabel(hex:string):string{
 const n=parseInt(hex,16);if(!Number.isFinite(n))return "Unbound";
 if(named[n])return named[n];if(n>=65&&n<=90||n>=48&&n<=57)return String.fromCharCode(n);
 if(n>=112&&n<=135)return "F"+(n-111);if(n>=96&&n<=105)return "Num "+(n-96);
 return "VK "+hex;
}
export function mouseVk(button:number):number{return [1,4,2,5,6][button]??0;}
export function keyboardVk(key:string,code:string,legacy:number):number{
 if(code.startsWith("Numpad")&&/^[0-9]$/.test(code.slice(6)))return 96+Number(code.slice(6));
 if(/^F([1-9]|1[0-9]|2[0-4])$/.test(key))return 111+Number(key.slice(1));
 if(key.length===1&&/^[a-z0-9]$/i.test(key))return key.toUpperCase().charCodeAt(0);
 if(["Shift","Control","Alt"].includes(key))return {Shift:16,Control:17,Alt:18}[key]??0;
 // Chromium on Windows exposes virtual-key values for navigation and OEM keys.
 return Number.isInteger(legacy)&&legacy>0&&legacy<=255?legacy:0;
}

export function filteredBindings(query:string){
 const q=query.trim().toLocaleLowerCase();
 return bindingNames.filter(name=>!q||(name+" "+controlLabels[name]).toLocaleLowerCase().includes(q));
}
export function duplicateBindings(text:string):{key:string;actions:string[]}[]{
 const assignments=new Map<number,Set<string>>();
 for(const action of bindingNames){
  for(const value of controlValue(text,action).slice(0,2)){
   if(!/^[0-9a-f]{1,2}$/i.test(value))continue;
   const code=parseInt(value,16);if(!code)continue;
   const set=assignments.get(code)||new Set<string>();set.add(action);assignments.set(code,set);
  }
 }
 return [...assignments].filter(([,actions])=>actions.size>1).map(([code,actions])=>({key:keyLabel(hexKey(code)),actions:[...actions].map(a=>controlLabels[a])}));
}
