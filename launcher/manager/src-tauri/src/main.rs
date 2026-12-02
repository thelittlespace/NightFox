#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]
mod config;
mod launch;
mod system;

use config::{Config, err, get};
use serde::Serialize;
use std::{path::{Path,PathBuf}, sync::{Arc, Mutex}};
use tauri::{Emitter, Manager, State};

struct AppState {
    cfg: Mutex<Config>,
    config_error: Option<String>,
    gate: Mutex<()>,
    specs: system::Specs,
    run: Arc<launch::Run>,
}
#[derive(Serialize)]
#[serde(rename_all="camelCase")]
struct View {
    config: Config,
    specs: system::Specs,
    engine_ready: bool,
    diag_ready: bool,
    dlss_ready: bool,
    game_ready: bool,
    agility_ready: bool,
    commit_mb: u64,
    busy: bool,
    run: launch::Snapshot,
    config_error: Option<String>,
    available_commit_mb: u64,
    hags: Option<bool>,
    fsr_ready: bool,
    version: &'static str,
    cache_dir: String,
    log_dir: String,
}
fn engine_dir() -> PathBuf {
    std::env::current_exe().expect("manager executable").parent().expect("parent").to_owned()
}
fn view(s: &AppState) -> View {
    let c=s.cfg.lock().unwrap().clone();
    let here=engine_dir();
    let run=s.run.snapshot();
    View {
        specs:s.specs.clone(), engine_ready:launch::engine_path(&here,false).is_file(),
        diag_ready:launch::engine_path(&here,true).is_file(),
        dlss_ready:config::dlss_ready(&c,&s.specs),
        game_ready:Path::new(get(&c,"game_exe")).is_file(),
        agility_ready:s.specs.os_build>=22000 || s.specs.os_build==0 || here.join("D3D12").join("D3D12Core.dll").is_file(),
        commit_mb:system::commit_mb(), busy:run.busy,run,config_error:s.config_error.clone(),available_commit_mb:system::available_commit_mb(),hags:system::hags(),fsr_ready:["amd_fidelityfx_loader_dx12.dll","amd_fidelityfx_framegeneration_dx12.dll"].iter().all(|n|here.join("fidelityfx").join(n).is_file()),version:env!("CARGO_PKG_VERSION"),
        cache_dir:config::cache(&c).to_string_lossy().into(), log_dir:config::logs().to_string_lossy().into(), config:c,
    }
}
fn writable(s:&AppState)->Result<(),String>{if let Some(e)=&s.config_error{Err(e.clone())}else{Ok(())}}
#[tauri::command]
fn state(s:State<'_,AppState>)->View { view(&s) }
#[tauri::command]
fn save_setting(key:String,value:String,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    config::validate_setting(&key,&value)?;
    if s.run.busy() { return Err("Stop the game before changing launch settings.".into()); }
    {
        let mut c=s.cfg.lock().unwrap();
        let mut next=c.clone();
        next.insert(key.clone(),value);
        config::normalize_change(&mut next,&key);
        config::save(&next)?; *c=next;
    }
    Ok(view(&s))
}
#[tauri::command]
fn set_path(kind:String,path:String,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    if s.run.busy() { return Err("Stop the game first.".into()); }
    let p=PathBuf::from(&path);
    if !p.is_absolute(){return Err("Select an absolute path.".into());}
    if kind=="game" && ["victory.exe","victory-diag.exe","nightfox-engine.exe","nightfox-engine-diag.exe","nightfox.exe","foxhound.exe"].iter().any(|name|p.file_name().is_some_and(|n|n.eq_ignore_ascii_case(name))){return Err("Select the game executable, not the manager or compatibility engine.".into());}
    if kind=="cache" { let canonical=std::fs::canonicalize(&p).map_err(err)?; if canonical.ancestors().any(|a|a.join(".victory-root").is_file()){return Err("Cache must be outside the source repository.".into());} }
    let key=match kind.as_str(){
        "game" if p.is_file() && p.extension().is_some_and(|x|x.eq_ignore_ascii_case("exe"))=>"game_exe",
        "cache" if p.is_dir()=>"cache_dir",
        "streamline" if p.join("sl.interposer.dll").is_file()=>"streamline_dir",
        _=>return Err("Select a valid game executable, cache directory or NVIDIA Streamline directory.".into()),
    };
    { let mut c=s.cfg.lock().unwrap(); let mut next=c.clone(); next.insert(key.into(),path); config::save(&next)?; *c=next; }
    Ok(view(&s))
}
#[tauri::command]
fn reset_cache_path(s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    if s.run.busy(){return Err("Stop the game first.".into());}
    {let mut c=s.cfg.lock().unwrap(); let mut next=c.clone(); next.remove("cache_dir"); config::save(&next)?; *c=next;}
    Ok(view(&s))
}
#[tauri::command]
fn recommended(s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    if s.run.busy(){return Err("Stop the game first.".into());}
    {
        let mut c=s.cfg.lock().unwrap(); let mut next=c.clone();
        let low=s.specs.gpu.as_ref().is_none_or(|g|g.vram_mb<11264);
        let dlss=config::dlss_ready(&next,&s.specs);
        for (k,v) in [("resolution",if low{"1080"}else{"1440"}),("dlss",if dlss{"balanced"}else{"off"}),("framegen","0"),("fps","title"),("vram","auto"),("textures","auto")] {next.insert(k.into(),v.into());}
        config::save(&next)?; *c=next;
    }
    Ok(view(&s))
}
#[tauri::command]
fn get_controls()->Result<String,String>{config::read_controls()}
#[tauri::command]
fn save_controls(text:String,s:State<'_,AppState>)->Result<(),String>{let _gate=s.gate.lock().unwrap();config::validate_controls(&text)?;std::fs::create_dir_all(config::dir()).map_err(err)?;config::atomic_write(&config::controls(),&text)}
#[tauri::command]
fn default_controls()->String{config::DEFAULT_CONTROLS.into()}
#[tauri::command]
fn open_folder(kind:String,s:State<'_,AppState>)->Result<(),String>{
    let c=s.cfg.lock().unwrap();
    let p=match kind.as_str(){
        "logs"=>config::logs(),"cache"=>config::cache(&c),"game"=>{let exe=Path::new(get(&c,"game_exe"));if !exe.is_file(){return Err("Select a game first.".into());}exe.parent().ok_or("Select a game first")?.into()},
        "saves"=>{let profile=get(&c,"profile");config::local().join("victory").join(if profile=="1"{"data".to_owned()}else{format!("data-profile{profile}")})},
        "engine"=>engine_dir(),_=>return Err("Unknown folder".into())
    };
    if matches!(kind.as_str(),"logs"|"cache"|"saves"){std::fs::create_dir_all(&p).map_err(err)?;}
    tauri_plugin_opener::open_path(p,None::<&str>).map_err(err)
}
#[tauri::command]
fn force_preload(s:State<'_,AppState>)->Result<(),String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    if s.run.busy(){return Err("Stop the game first.".into());}
    match std::fs::remove_file(config::dir().join("nightfox-prepared.txt")){Ok(())=>Ok(()),Err(e) if e.kind()==std::io::ErrorKind::NotFound=>Ok(()),Err(e)=>Err(err(e))}
}
#[tauri::command]
fn start(app:tauri::AppHandle,s:State<'_,AppState>,accept_memory:bool)->Result<(),String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    let v=view(&s);
    if !v.engine_ready || !v.game_ready {return Err("Select your own game executable and install nightfox-engine.exe or victory.exe next to NightFox.exe.".into());}
    if !v.agility_ready {return Err("Install the Microsoft Agility SDK using the prerequisite check first.".into());}
    if ((v.commit_mb>0 && v.commit_mb<52*1024)||(v.commit_mb>0&&v.available_commit_mb<32*1024)) && !accept_memory {return Err("Current commit limit or available commit memory is low. Review the prerequisite warning.".into());}
    let cfg=v.config; let specs=s.specs.clone(); let run=s.run.clone();
    if get(&cfg,"build")=="diag" && !v.diag_ready {return Err("The diagnostic engine is missing.".into());}
    config::validate_launch(&cfg,&specs,&engine_dir())?;
    run.begin("Preparing game")?;
    let worker=run.clone();let handle=app.clone();
    if let Err(e)=std::thread::Builder::new().name("nightfox-game".into()).spawn(move||{
        let result=std::panic::catch_unwind(std::panic::AssertUnwindSafe(||loop{
            launch::play(&handle,&worker,&cfg,&specs,&engine_dir())?;
            if !worker.take_restart(){break Ok(());}
        })).unwrap_or_else(|_|Err("Launch worker panicked; see logs.".into()));
        worker.finish(&handle,result);
    }){let message=err(e);run.finish(&app,Err(message.clone()));return Err(message);}
    Ok(())
}
#[tauri::command]
fn fetch_agility(app:tauri::AppHandle,s:State<'_,AppState>)->Result<(),String>{
    let _gate=s.gate.lock().unwrap();
    if !launch::engine_path(&engine_dir(),false).is_file(){return Err("NightFox engine is missing.".into());}
    let run=s.run.clone();run.begin("Installing Microsoft runtime")?;
    let worker=run.clone();let handle=app.clone();
    if let Err(e)=std::thread::Builder::new().name("nightfox-agility".into()).spawn(move||{let result=std::panic::catch_unwind(std::panic::AssertUnwindSafe(||launch::agility(&handle,&worker,&engine_dir()))).unwrap_or_else(|_|Err("Runtime installation failed unexpectedly.".into()));worker.finish(&handle,result);}){let message=err(e);run.finish(&app,Err(message.clone()));return Err(message);}
    Ok(())
}
#[tauri::command]
fn stop(s:State<'_,AppState>){s.run.cancel();}
#[tauri::command]
fn restart(s:State<'_,AppState>)->Result<(),String>{s.run.restart()}
#[tauri::command]
fn skip_warm(s:State<'_,AppState>)->Result<(),String>{s.run.skip_warm()}
#[tauri::command]
fn open_releases()->Result<(),String>{tauri_plugin_opener::open_url("https://github.com/thelittlespace/NightFox/releases",None::<&str>).map_err(err)}
fn main(){
    let specs=system::specs(); let (cfg,config_error)=match config::load(&specs){Ok(c)=>(c,None),Err(e)=>(config::defaults(&specs),Some(e))};
    tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app,_,_|{if let Some(w)=app.get_webview_window("main"){let _=w.show();let _=w.set_focus();}}))
        .plugin(tauri_plugin_dialog::init()).plugin(tauri_plugin_opener::init())
        .manage(AppState{cfg:Mutex::new(cfg),config_error,gate:Mutex::new(()),specs,run:Arc::new(launch::Run::default())})
        .on_window_event(|window,event|{if let tauri::WindowEvent::CloseRequested{api,..}=event{if window.state::<AppState>().run.busy(){api.prevent_close();let _=window.emit("notice","Stop the current operation before closing NightFox.");}}})
        .invoke_handler(tauri::generate_handler![state,save_setting,set_path,reset_cache_path,recommended,get_controls,save_controls,default_controls,open_folder,force_preload,start,fetch_agility,stop,restart,skip_warm,open_releases])
        .run(tauri::generate_context!()).expect("NightFox Manager");
}
