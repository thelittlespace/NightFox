use crate::{config::{self, Config, err, get},system::Specs};
use serde::Serialize;
use sha2::{Digest,Sha256};
use std::{collections::BTreeMap,fs::{self,File,OpenOptions},io::{BufRead,BufReader,Write},os::windows::{process::CommandExt,io::AsRawHandle},path::Path,process::{Child,Command,Stdio},sync::{Arc,Mutex,atomic::{AtomicBool,Ordering}},time::{Duration,SystemTime,UNIX_EPOCH}};
use tauri::{AppHandle,Emitter,Manager};

#[derive(Clone,Serialize)]
struct Status { state: &'static str, message: String }
#[derive(Clone,Serialize)]
struct Progress { stage: String, detail: String, current:u64, total:u64 }
#[derive(Default)]
pub struct Run { busy:AtomicBool, cancelled:AtomicBool, skip:AtomicBool, child:Mutex<Option<Child>>, stage:Mutex<String> }
impl Run {
    pub fn busy(&self)->bool{self.busy.load(Ordering::SeqCst)}
    pub fn begin(&self)->Result<(),String>{
        if self.busy.compare_exchange(false,true,Ordering::SeqCst,Ordering::SeqCst).is_err(){return Err("An operation is already running.".into());}
        self.cancelled.store(false,Ordering::SeqCst);self.skip.store(false,Ordering::SeqCst);Ok(())
    }
    pub fn cancel(&self){self.cancelled.store(true,Ordering::SeqCst);if let Some(c)=self.child.lock().unwrap().as_mut(){let _=c.kill();}}
    pub fn skip_warm(&self)->Result<(),String>{
        if self.stage.lock().unwrap().as_str()!="warm"{return Err("Only pipeline warm-up can be skipped.".into());}
        self.skip.store(true,Ordering::SeqCst);
        if let Some(c)=self.child.lock().unwrap().as_mut(){let _=c.kill();}
        Ok(())
    }
    pub fn finish(&self,app:&AppHandle,result:Result<(),String>){
        *self.child.lock().unwrap()=None;self.stage.lock().unwrap().clear();
        let cancelled=self.cancelled.load(Ordering::SeqCst);
        let (state,msg)=if cancelled{("idle","Cancelled".to_owned())}else{match result{Ok(())=>("idle","Ready".to_owned()),Err(e)=>("error",e)}};
        self.busy.store(false,Ordering::SeqCst);status(app,state,msg);
    }
    fn check(&self)->Result<(),String>{if self.cancelled.load(Ordering::SeqCst){Err("Cancelled".into())}else{Ok(())}}
}
fn status(app:&AppHandle,state:&'static str,message:String){let _=app.emit("status",Status{state,message});}
fn progress(app:&AppHandle,stage:&str,detail:&str,current:u64,total:u64){let _=app.emit("progress",Progress{stage:stage.into(),detail:detail.into(),current,total});}
fn command(engine:&Path,env:&BTreeMap<String,String>)->Command{
    let mut c=Command::new(engine);
    c.current_dir(engine.parent().unwrap_or(engine)).creation_flags(0x08000000).stdin(Stdio::null()).stdout(Stdio::piped()).stderr(Stdio::piped());
    for (key,_) in std::env::vars_os(){if key.to_string_lossy().to_ascii_uppercase().starts_with("VICTORY_"){c.env_remove(key);}}
    c.envs(env);c
}
fn process(app:&AppHandle,run:&Run,engine:&Path,args:&[&str],env:&BTreeMap<String,String>,log:&Path,stage:&str,priority:&str)->Result<(),String>{
    run.check()?;
    *run.stage.lock().unwrap()=stage.into();
    progress(app,stage,"Starting",0,0);
    let writer=Arc::new(Mutex::new(OpenOptions::new().create(true).append(true).open(log).map_err(err)?));
    writeln!(writer.lock().unwrap(),"> victory.exe {}",args.join(" ")).map_err(err)?;
    let mut c=command(engine,env).args(args).spawn().map_err(err)?;
    if stage=="run" {
        use windows::Win32::{Foundation::HANDLE,System::Threading::{SetPriorityClass,ABOVE_NORMAL_PRIORITY_CLASS,HIGH_PRIORITY_CLASS,NORMAL_PRIORITY_CLASS}};
        let p=match priority{"above"=>ABOVE_NORMAL_PRIORITY_CLASS,"high"=>HIGH_PRIORITY_CLASS,_=>NORMAL_PRIORITY_CLASS};
        let _=unsafe{SetPriorityClass(HANDLE(c.as_raw_handle()),p)};
    }
    let out=c.stdout.take().ok_or("Missing stdout")?;
    let stderr=c.stderr.take().ok_or("Missing stderr")?;
    *run.child.lock().unwrap()=Some(c);
    // Cancellation after spawn is handled by the polling loop, even if stop raced with spawn.
    let stream=|reader:Box<dyn std::io::Read+Send>,app:AppHandle,writer:Arc<Mutex<File>>,stage:String|{
        std::thread::spawn(move||{
            let shaders=regex::Regex::new(r"^(\d+) shaders in the cache").unwrap();
            let warm=regex::Regex::new(r"^(\d+) of (\d+),").unwrap();
            for line in BufReader::new(reader).split(b'\n').map_while(Result::ok){
                let line=String::from_utf8_lossy(&line);
                let _=writeln!(writer.lock().unwrap(),"{line}");
                if stage=="shaders" {
                    if let Some(m)=shaders.captures(&line){let n=m[1].parse::<u64>().unwrap_or(0);progress(&app,"shaders",&format!("{n} shaders in cache"),n,25758);}
                }else if stage=="warm" {
                    if let Some(m)=warm.captures(&line){let n=m[1].parse().unwrap_or(0);let total=m[2].parse().unwrap_or(0);progress(&app,"warm",&line,n,total);}
                }else if stage=="run" {
                    if line.trim()=="victory-key F1" {
                        if let Some(w)=app.get_webview_window("main"){let _=w.show();let _=w.set_focus();}
                        let _=app.emit("game-key","F1");
                    } else if line.trim()=="victory-key F2" && engine_is_diag(&app) {
                        let p=config::dir().join("captures");let _=fs::create_dir_all(&p);let _=fs::write(p.join("go"),"go");
                    }
                }
            }
        })
    };
    let a=stream(Box::new(out),app.clone(),writer.clone(),stage.into());
    let b=stream(Box::new(stderr),app.clone(),writer,stage.into());
    let code=loop {
        let mut lock=run.child.lock().unwrap();
        let child=lock.as_mut().expect("active child");
        if run.cancelled.load(Ordering::SeqCst) || (stage=="warm" && run.skip.load(Ordering::SeqCst)){let _=child.kill();}
        if let Some(code)=child.try_wait().map_err(err)?{*lock=None;break code;}
        drop(lock);std::thread::sleep(Duration::from_millis(100));
    };
    let _=a.join();let _=b.join();
    // Clear the stage before a following command can spawn.
    run.stage.lock().unwrap().clear();
    run.check()?;
    if code.success() || (stage=="warm" && run.skip.load(Ordering::SeqCst)){Ok(())}
    else{Err(format!("{stage} failed ({code}); see {}",log.display()))}
}
fn engine_is_diag(app:&AppHandle)->bool{
    let state=app.state::<crate::AppState>();let c=state.cfg.lock().unwrap();get(&c,"build")=="diag"
}
pub fn agility(app:&AppHandle,run:&Run,here:&Path)->Result<(),String>{
    fs::create_dir_all(config::logs()).map_err(err)?;
    status(app,"preparing","Installing Microsoft Direct3D 12 runtime".into());
    process(app,run,&here.join("victory.exe"),&["get-d3d12"],&BTreeMap::new(),&config::logs().join("get-d3d12.log"),"agility","normal")?;
    if !here.join("D3D12").join("D3D12Core.dll").is_file(){return Err("Microsoft runtime is still missing.".into());}
    Ok(())
}
fn stamp(engine:&Path,game:&Path,env:&BTreeMap<String,String>)->Result<String,String>{
    let mut h=Sha256::new();
    let m=fs::metadata(engine).map_err(err)?;
    h.update(m.len().to_le_bytes());h.update(format!("{:?}",m.modified().map_err(err)?).as_bytes());h.update(game.to_string_lossy().as_bytes());
    for(k,v)in env{if !config::NOT_OF_SHADERS.contains(&k.as_str()){h.update(k.as_bytes());h.update([0]);h.update(v.as_bytes());h.update([0]);}}
    Ok(format!("{:x}",h.finalize()))
}
pub fn play(app:&AppHandle,run:&Run,c:&Config,specs:&Specs,here:&Path)->Result<(),String>{
    let exe=Path::new(get(c,"game_exe"));let folder=exe.parent().ok_or("Invalid game path")?;
    let engine=here.join(if get(c,"build")=="diag"{"victory-diag.exe"}else{"victory.exe"});
    fs::create_dir_all(config::logs()).map_err(err)?;
    if !config::controls().exists(){config::atomic_write(&config::controls(),config::DEFAULT_CONTROLS)?;}
    let env=config::environment(c,specs,exe);let mut tools=env.clone();
    if specs.gpu.as_ref().is_none_or(|g|g.vendor!="AMD"){tools.insert("VICTORY_HOST_WAVE".into(),"32".into());}
    let stamp_file=config::dir().join("nightfox-prepared.txt");
    let key=stamp(&engine,folder,&tools)?;
    let prep=config::logs().join("nightfox-prepare.log");fs::write(&prep,"").map_err(err)?;
    status(app,"preparing","Preparing your game".into());
    if fs::read_to_string(&stamp_file).unwrap_or_default()!=key {
        process(app,run,&engine,&["shaders",&folder.to_string_lossy()],&tools,&prep,"shaders","normal")?;
        config::atomic_write(&stamp_file,&key)?;
    }
    // Warm-up failures are logged and surfaced rather than silently running.
    process(app,run,&engine,&["warm"],&tools,&prep,"warm","normal")?;
    run.check()?;
    let mut old:Vec<_>=fs::read_dir(config::logs()).map_err(err)?.flatten().map(|e|e.path()).filter(|p|p.file_name().is_some_and(|n|n.to_string_lossy().starts_with("nightfox-run-"))).collect();
    old.sort();let count=old.len().saturating_sub(7);for p in old.into_iter().take(count){let _=fs::remove_file(p);}
    let _=fs::remove_file(config::dir().join("captures").join("go"));
    let now=SystemTime::now().duration_since(UNIX_EPOCH).map_err(err)?.as_secs();
    let log=config::logs().join(format!("nightfox-run-{now}.log"));
    let console=if get(c,"resolution")=="1080"{"series-s"}else{"series-x"};
    status(app,"running","Game process running".into());
    process(app,run,&engine,&["run",&exe.to_string_lossy(),"--console",console,"--execute"],&env,&log,"run",get(c,"priority"))
}
