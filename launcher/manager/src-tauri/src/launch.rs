use crate::{config::{self, Config, err, get},system::Specs,mfg};
use serde::Serialize;
use sha2::{Digest,Sha256};
use std::{
    collections::BTreeMap, fs::{self,File,OpenOptions},
    io::{BufRead,BufReader,Write}, os::windows::{process::CommandExt,io::AsRawHandle},
    path::{Path,PathBuf}, process::{Child,Command,Stdio},
    sync::{Arc,Mutex}, time::{Duration,SystemTime,UNIX_EPOCH},
};
use tauri::{AppHandle,Emitter,Manager};

#[derive(Clone,Serialize)]
pub struct Status { pub state: &'static str, pub message: String }
#[derive(Clone,Serialize)]
pub struct Progress { pub stage:String, pub detail:String, pub current:u64, pub total:u64 }
#[derive(Clone,Serialize)]
#[serde(rename_all="camelCase")]
pub struct Snapshot {
    pub busy:bool, pub status:Status, pub progress:Option<Progress>,
    pub can_skip:bool, pub can_restart:bool, pub stopping:bool,
}
impl Default for Snapshot{
    fn default()->Self{Self{busy:false,status:Status{state:"idle",message:"Ready".into()},progress:None,can_skip:false,can_restart:false,stopping:false}}
}
#[derive(Default)]
struct Inner {
    snapshot:Snapshot,
    cancelled:bool, skip:bool, restart:bool,
    stage:String, child:Option<Child>,
}
#[derive(Default)]
pub struct Run { inner:Mutex<Inner> }

impl Run {
    pub fn snapshot(&self)->Snapshot{self.inner.lock().unwrap().snapshot.clone()}
    pub fn busy(&self)->bool{self.snapshot().busy}
    pub fn begin(&self,message:&str)->Result<(),String>{
        let mut i=self.inner.lock().unwrap();
        if i.snapshot.busy{return Err("An operation is already running.".into());}
        *i=Inner::default();
        i.snapshot.busy=true;
        i.snapshot.status=Status{state:"preparing",message:message.into()};
        Ok(())
    }
    pub fn cancel(&self){
        let mut i=self.inner.lock().unwrap();
        if !i.snapshot.busy{return;}
        i.cancelled=true;i.restart=false;i.snapshot.stopping=true;
        i.snapshot.can_skip=false;i.snapshot.can_restart=false;
        i.snapshot.status.message="Stopping current operation…".into();
    }
    pub fn skip_warm(&self)->Result<(),String>{
        let mut i=self.inner.lock().unwrap();
        if i.stage!="warm" || !i.snapshot.can_skip || i.cancelled{return Err("Pipeline warm-up is no longer active.".into());}
        i.skip=true;i.snapshot.can_skip=false;
        i.snapshot.status.message="Skipping pipeline warm-up…".into();
        Ok(())
    }
    pub fn restart(&self)->Result<(),String>{
        let mut i=self.inner.lock().unwrap();
        if !i.snapshot.can_restart || i.stage!="run" || i.cancelled{return Err("The game is not running.".into());}
        i.restart=true;i.snapshot.stopping=true;i.snapshot.can_restart=false;
        i.snapshot.status.message="Restarting the game…".into();Ok(())
    }
    pub fn take_restart(&self)->bool{
        let mut i=self.inner.lock().unwrap();
        if i.cancelled || !i.restart{return false;}
        i.restart=false;i.snapshot.stopping=false;i.snapshot.status=Status{state:"preparing",message:"Restarting the game".into()};
        i.snapshot.progress=None;true
    }
    pub fn finish(&self,app:&AppHandle,result:Result<(),String>){
        let mut i=self.inner.lock().unwrap();
        if let Some(mut c)=i.child.take(){let _=c.kill();let _=c.wait();}
        let status=if i.cancelled {Status{state:"idle",message:"Cancelled".into()}} else {
            match result{Ok(())=>Status{state:"idle",message:"Ready".into()},Err(e)=>Status{state:"error",message:e}}
        };
        *i=Inner::default();i.snapshot.status=status;
        drop(i);let _=app.emit("run-changed",());
    }
    fn check(&self)->Result<(),String>{
        if self.inner.lock().unwrap().cancelled{Err("Cancelled".into())}else{Ok(())}
    }
    fn stage(&self,app:&AppHandle,stage:&str,detail:&str)->Result<(),String>{
        let mut i=self.inner.lock().unwrap();
        if i.cancelled{return Err("Cancelled".into());}
        i.stage=stage.into();i.skip=false;
        i.snapshot.can_skip=stage=="warm";i.snapshot.can_restart=false;
        i.snapshot.status=Status{state:"preparing",message:detail.into()};
        i.snapshot.progress=Some(Progress{stage:stage.into(),detail:detail.into(),current:0,total:0});
        drop(i);let _=app.emit("run-changed",());Ok(())
    }
    fn progress(&self,stage:&str,detail:&str,current:u64,total:u64){
        let mut i=self.inner.lock().unwrap();
        if i.stage==stage && !i.cancelled && !i.skip && !i.restart{
            i.snapshot.progress=Some(Progress{stage:stage.into(),detail:detail.into(),current,total});
        }
    }
}
/// Accept both the original NightFox package naming and previous Victory builds.
pub fn engine_path(here:&Path,diag:bool)->PathBuf{
    let names=if diag{["nightfox-engine-diag.exe","victory-diag.exe"]}else{["nightfox-engine.exe","victory.exe"]};
    names.iter().map(|name|here.join(name)).find(|p|p.is_file()).unwrap_or_else(||here.join(names[0]))
}
fn command(engine:&Path,env:&BTreeMap<String,String>)->Command{
    let mut c=Command::new(engine);
    c.current_dir(engine.parent().unwrap_or(engine)).creation_flags(0x08000000).stdin(Stdio::null()).stdout(Stdio::piped()).stderr(Stdio::piped());
    for(key,_)in std::env::vars_os(){if ["VICTORY_","NIGHTFOX_","RTX_MFG_"].iter().any(|prefix|key.to_string_lossy().to_ascii_uppercase().starts_with(prefix)){c.env_remove(key);}}
    c.envs(env);c
}
fn process(app:&AppHandle,run:&Arc<Run>,engine:&Path,args:&[&str],env:&BTreeMap<String,String>,log:&Path,stage:&str,priority:&str)->Result<(),String>{
    process_in(app,run,engine,args,env,log,stage,priority,None)
}
fn process_in(app:&AppHandle,run:&Arc<Run>,engine:&Path,args:&[&str],env:&BTreeMap<String,String>,log:&Path,stage:&str,priority:&str,working_dir:Option<&Path>)->Result<(),String>{
    let title=match stage{"shaders"=>"Translating shaders","warm"=>"Compiling pipelines","agility"=>"Installing Direct3D 12 runtime","mfg-install"=>"Verifying MFG Unlocker","mfg-test"=>"Strict MFG GPU test","dlss-test"=>"Streamline diagnostics",_=>"Starting game"};
    run.stage(app,stage,title)?;
    let writer=Arc::new(Mutex::new(OpenOptions::new().create(true).append(true).open(log).map_err(err)?));
    writeln!(writer.lock().unwrap(),"> {} {}",engine.file_name().unwrap_or_default().to_string_lossy(),args.join(" ")).map_err(err)?;
    let (out,stderr)={
        // Stage, cancellation, skip and child publication share one mutex.
        let mut i=run.inner.lock().unwrap();
        if i.cancelled{return Err("Cancelled".into());}
        if stage=="warm" && i.skip {i.stage.clear();i.snapshot.can_skip=false;return Ok(());}
        let mut cmd=command(engine,env);if let Some(dir)=working_dir{cmd.current_dir(dir);}
        let mut c=cmd.args(args).spawn().map_err(|e|format!("Could not start {stage}: {e}; see {}",log.display()))?;
        if stage=="run"{
            use windows::Win32::{Foundation::HANDLE,System::Threading::{SetPriorityClass,ABOVE_NORMAL_PRIORITY_CLASS,HIGH_PRIORITY_CLASS,NORMAL_PRIORITY_CLASS}};
            let p=match priority{"above"=>ABOVE_NORMAL_PRIORITY_CLASS,"high"=>HIGH_PRIORITY_CLASS,_=>NORMAL_PRIORITY_CLASS};
            let _=unsafe{SetPriorityClass(HANDLE(c.as_raw_handle()),p)};
            i.snapshot.status=Status{state:"running",message:"Game process running".into()};
            i.snapshot.progress=None;i.snapshot.can_restart=true;
        }
        let out=c.stdout.take().expect("piped stdout");
        let stderr=c.stderr.take().expect("piped stderr");
        i.child=Some(c);(out,stderr)
    };
    let _=app.emit("run-changed",());
    let stream=|reader:Box<dyn std::io::Read+Send>,app:AppHandle,writer:Arc<Mutex<File>>,stage:String,run:Arc<Run>|{
        std::thread::spawn(move||{
            let shaders=regex::Regex::new(r"^(\d+) shaders in the cache").unwrap();
            let warm=regex::Regex::new(r"^(\d+) of (\d+),").unwrap();
            let mut last_error=None;
            for line in BufReader::new(reader).split(b'\n').map_while(Result::ok){
                let line=String::from_utf8_lossy(&line);
                let _=writeln!(writer.lock().unwrap(),"{line}");
                if let Some(e)=line.trim().strip_prefix("Error: "){last_error=Some(e.chars().take(500).collect::<String>());}
                match stage.as_str(){
                    "shaders"=>{if let Some(m)=shaders.captures(&line){let n=m[1].parse::<u64>().unwrap_or(0);run.progress("shaders",&format!("{n} shaders in cache"),n,0);}},
                    "warm"=>{if let Some(m)=warm.captures(&line){let n=m[1].parse().unwrap_or(0);let total=m[2].parse().unwrap_or(0);run.progress("warm",&line,n,total);}},
                    "run"=>{
                        if line.trim()=="victory-key F1"{
                            if let Some(w)=app.get_webview_window("main"){let _=w.unminimize();let _=w.show();let _=w.set_focus();}
                            let _=app.emit("game-key","F1");
                        }else if line.trim()=="victory-key F2" && engine_is_diag(&app){
                            let p=config::dir().join("captures");
                            let result=fs::create_dir_all(&p).and_then(|_|fs::write(p.join("go"),"go"));
                            if let Err(e)=result{let _=app.emit("notice",format!("Capture failed: {e}"));}
                        }
                    },
                    _=>{}
                }
            }
            last_error
        })
    };
    let a=stream(Box::new(out),app.clone(),writer.clone(),stage.into(),run.clone());
    let b=stream(Box::new(stderr),app.clone(),writer,stage.into(),run.clone());
    let (code,skipped,restarted)=loop{
        let mut i=run.inner.lock().unwrap();
        let kill=i.cancelled || (stage=="warm" && i.skip) || (stage=="run" && i.restart);
        let child=i.child.as_mut().expect("active child");
        if kill{let _=child.kill();}
        let waited=child.try_wait();
        match waited{
            Ok(Some(code))=>{
                i.child=None;let skipped=stage=="warm"&&i.skip;let restarted=stage=="run"&&i.restart;
                i.stage.clear();i.snapshot.can_skip=false;i.snapshot.can_restart=false;
                break (Ok(code),skipped,restarted);
            },
            Err(e)=>{
                let _=child.kill();let _=child.wait();i.child=None;i.stage.clear();
                i.snapshot.can_skip=false;i.snapshot.can_restart=false;
                break (Err(err(e)),false,false);
            },
            Ok(None)=>{}
        }
        drop(i);std::thread::sleep(Duration::from_millis(80));
    };
    let last_a=a.join().ok().flatten();let last_b=b.join().ok().flatten();
    run.check()?;
    let code=code?;
    if code.success()||skipped||restarted {Ok(())}
    else{
        let detail=last_b.or(last_a).map(|s|format!(": {s}")).unwrap_or_default();
        Err(format!("{stage} failed ({code}){detail}; log: {}",log.display()))
    }
}
fn engine_is_diag(app:&AppHandle)->bool{
    let state=app.state::<crate::AppState>();let c=state.cfg.lock().unwrap();get(&c,"build")=="diag"
}
pub fn agility(app:&AppHandle,run:&Arc<Run>,here:&Path)->Result<(),String>{
    fs::create_dir_all(config::logs()).map_err(err)?;
    process(app,run,&engine_path(here,false),&["get-d3d12"],&BTreeMap::new(),&config::logs().join("get-d3d12.log"),"agility","normal")?;
    if !here.join("D3D12").join("D3D12Core.dll").is_file(){return Err("Microsoft runtime is still missing.".into());}
    Ok(())
}
fn stamp(engine:&Path,game:&Path,env:&BTreeMap<String,String>)->Result<String,String>{
    let mut h=Sha256::new();
    // Distinguish files in the same folder and changes to either executable.
    for p in [engine,game]{
        let m=fs::metadata(p).map_err(err)?;
        h.update(p.to_string_lossy().as_bytes());h.update([0]);h.update(m.len().to_le_bytes());
        h.update(format!("{:?}",m.modified().map_err(err)?).as_bytes());h.update([0]);
    }
    for(k,v)in env{if !config::NOT_OF_SHADERS.contains(&k.as_str()){h.update(k.as_bytes());h.update([0]);h.update(v.as_bytes());h.update([0]);}}
    Ok(format!("{:x}",h.finalize()))
}
fn has_cache(env:&BTreeMap<String,String>)->bool{
    env.get("VICTORY_CACHE_DIR").is_some_and(|p|fs::read_dir(Path::new(p).join("shaders")).is_ok_and(|mut d|d.next().is_some()))
}
pub fn play(app:&AppHandle,run:&Arc<Run>,c:&Config,specs:&Specs,here:&Path)->Result<(),String>{
    let exe=Path::new(get(c,"game_exe"));let folder=exe.parent().ok_or("Invalid game path")?;
    let engine=engine_path(here,get(c,"build")=="diag");
    fs::create_dir_all(config::logs()).map_err(err)?;
    // The engine uses its own defaults if controls.txt is absent. Never race a live save.
    let env=config::environment(c,specs,exe);let mut tools=env.clone();
    // Shader and warm-up commands must not load optional third-party MFG code.
    tools.remove("VICTORY_MFG_UNLOCKER");tools.remove("VICTORY_MFG_WINMM_PROXY");
    if config::needs_mfg(c,specs){mfg::verify()?; check_mfg_engine(&engine)?;}
    if specs.gpu.as_ref().is_none_or(|g|g.vendor!="AMD"){tools.insert("VICTORY_HOST_WAVE".into(),"32".into());}
    let stamp_file=config::dir().join("nightfox-prepared.txt");
    let key=stamp(&engine,exe,&tools)?;
    let prep=config::logs().join("nightfox-prepare.log");fs::write(&prep,"").map_err(err)?;
    if fs::read_to_string(&stamp_file).unwrap_or_default()!=key || !has_cache(&tools){
        process(app,run,&engine,&["shaders",&folder.to_string_lossy()],&tools,&prep,"shaders","normal")?;
        run.check()?;
        config::atomic_write(&stamp_file,&key)?;
    }
    process(app,run,&engine,&["warm"],&tools,&prep,"warm","normal")?;
    run.check()?;
    let mut old:Vec<_>=fs::read_dir(config::logs()).map_err(err)?.flatten().map(|e|e.path()).filter(|p|p.is_file()&&p.file_name().is_some_and(|n|n.to_string_lossy().starts_with("nightfox-run-"))).collect();
    old.sort();let count=old.len().saturating_sub(7);for p in old.into_iter().take(count){let _=fs::remove_file(p);}
    let _=fs::remove_file(config::dir().join("captures").join("go"));
    let now=SystemTime::now().duration_since(UNIX_EPOCH).map_err(err)?.as_millis();
    let log=config::logs().join(format!("nightfox-run-{now}.log"));
    let console=if get(c,"resolution")=="1080"{"series-s"}else{"series-x"};
    if config::needs_mfg(c,specs){
        let session=mfg::prepare(c,specs,&engine,&env)?;
        let result=process_in(app,run,&session.engine,&["run",&exe.to_string_lossy(),"--console",console,"--execute"],&session.env,&log,"run",get(c,"priority"),engine.parent());
        session.collect_logs();result
    }else{process(app,run,&engine,&["run",&exe.to_string_lossy(),"--console",console,"--execute"],&env,&log,"run",get(c,"priority"))}
}
pub fn check_mfg_engine(engine:&Path)->Result<(),String>{
    let output=command(engine,&BTreeMap::new()).args(["upscaler-check","--help"]).output().map_err(err)?;
    if !output.status.success()||!String::from_utf8_lossy(&output.stdout).contains("--require-mfg"){
        return Err("The installed engine has no MFG support. Rebuild the full package with -Package, not only -UpdateLauncher.".into());
    }
    Ok(())
}
pub fn install_mfg(app:&AppHandle,run:&Arc<Run>,here:&Path)->Result<(),String>{
    let engine=engine_path(here,false);check_mfg_engine(&engine)?;mfg::check_cache_location()?;
    fs::create_dir_all(config::logs()).map_err(err)?;
    let log=config::logs().join("get-mfg.log");fs::write(&log,"").map_err(err)?;
    process(app,run,&engine,&["get-mfg"],&BTreeMap::new(),&log,"mfg-install","normal")?;
    mfg::verify()
}
pub fn probe(app:&AppHandle,run:&Arc<Run>,c:&Config,specs:&Specs,here:&Path,strict:bool)->Result<(),String>{
    config::validate_launch(c,specs,here)?;
    if get(c,"dlss")=="off"{return Err("Enable DLSS before running a Streamline GPU test.".into());}
    let engine=engine_path(here,get(c,"build")=="diag");
    fs::create_dir_all(config::logs()).map_err(err)?;
    let log=config::logs().join(if strict{"mfg-test.log"}else{"dlss-test.log"});
    fs::write(&log,"").map_err(err)?;
    let env=config::environment(c,specs,Path::new(get(c,"game_exe")));
    if strict{
        check_mfg_engine(&engine)?;
        let session=mfg::prepare(c,specs,&engine,&env)?;
        let result=process_in(app,run,&session.engine,&["upscaler-check","--require-mfg","--output","1920x1080"],&session.env,&log,"mfg-test","normal",engine.parent());
        session.collect_logs();result
    }else{
        let mut env=env;env.remove("VICTORY_MFG_UNLOCKER");env.remove("VICTORY_MFG_WINMM_PROXY");
        let mut args=vec!["upscaler-check","--device","--output","1920x1080"];
        if config::is_dlss_fg(get(c,"framegen"))&&!crate::system::legacy_rtx(specs){args.push("--present");}
        process(app,run,&engine,&args,&env,&log,"dlss-test","normal")
    }
}
#[cfg(test)]
mod tests{
    use super::*;
    #[test]fn accepts_original_and_previous_engine_filenames(){
        let dir=tempfile::tempdir().unwrap();
        let p=dir.path();
        assert_eq!(engine_path(p,false),p.join("nightfox-engine.exe"));
        fs::write(p.join("victory.exe"),"legacy").unwrap();
        assert_eq!(engine_path(p,false),p.join("victory.exe"));
        fs::write(p.join("nightfox-engine.exe"),"nightfox").unwrap();
        assert_eq!(engine_path(p,false),p.join("nightfox-engine.exe"));
        fs::write(p.join("victory-diag.exe"),"diag").unwrap();
        assert_eq!(engine_path(p,true),p.join("victory-diag.exe"));
    }
    #[test]fn one_operation_at_a_time(){
        let run=Run::default();assert!(!run.busy());run.begin("Preparing").unwrap();assert!(run.begin("Again").is_err());
        run.cancel();assert!(run.snapshot().stopping);assert!(run.check().is_err());assert!(run.restart().is_err());
    }
    #[test]fn skip_is_scoped_to_warm(){
        let run=Run::default();run.begin("Preparing").unwrap();assert!(run.skip_warm().is_err());
        {let mut i=run.inner.lock().unwrap();i.stage="warm".into();i.snapshot.can_skip=true;}
        run.skip_warm().unwrap();assert!(run.skip_warm().is_err());assert!(!run.snapshot().can_skip);
        run.cancel();assert!(run.check().is_err());
    }
    #[test]fn shader_stamp_distinguishes_game_files(){
        let dir=tempfile::tempdir().unwrap();let e=dir.path().join("engine");let a=dir.path().join("a");let b=dir.path().join("b");
        for p in [&e,&a,&b]{fs::write(p,"same").unwrap();}
        assert_ne!(stamp(&e,&a,&BTreeMap::new()).unwrap(),stamp(&e,&b,&BTreeMap::new()).unwrap());
        assert!(!has_cache(&BTreeMap::new()));
    }
}
