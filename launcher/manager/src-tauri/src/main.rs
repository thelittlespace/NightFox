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
    View {
        specs:s.specs.clone(), engine_ready:here.join("victory.exe").is_file(),
        diag_ready:here.join("victory-diag.exe").is_file(),
        dlss_ready:config::dlss_ready(&c,&s.specs),
        game_ready:Path::new(get(&c,"game_exe")).is_file(),
        agility_ready:s.specs.os_build>=22000 || s.specs.os_build==0 || here.join("D3D12").join("D3D12Core.dll").is_file(),
        commit_mb:system::commit_mb(), busy:s.run.busy(),version:env!("CARGO_PKG_VERSION"),
        cache_dir:config::cache(&c).to_string_lossy().into(), log_dir:config::logs().to_string_lossy().into(), config:c,
    }
}
#[tauri::command]
fn state(s:State<'_,AppState>)->View { view(&s) }
#[tauri::command]
fn save_setting(key:String,value:String,s:State<'_,AppState>)->Result<View,String>{
    config::validate_setting(&key,&value)?;
    if s.run.busy() { return Err("Stop the game before changing launch settings.".into()); }
    {
        let mut c=s.cfg.lock().unwrap();
        let mut next=c.clone();
        next.insert(key.clone(),value);
        if key=="framegen" && matches!(get(&next,"framegen"),"fsr"|"lossless") && matches!(get(&next,"dlss"),"quality"|"dlaa") {
            next.insert("dlss".into(),"balanced".into());
        }
        config::save(&next)?; *c=next;
    }
    Ok(view(&s))
}
#[tauri::command]
fn set_path(kind:String,path:String,s:State<'_,AppState>)->Result<View,String>{
    if s.run.busy() { return Err("Stop the game first.".into()); }
    let p=PathBuf::from(&path);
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
    if s.run.busy(){return Err("Stop the game first.".into());}
    {let mut c=s.cfg.lock().unwrap(); let mut next=c.clone(); next.remove("cache_dir"); config::save(&next)?; *c=next;}
    Ok(view(&s))
}
#[tauri::command]
fn recommended(s:State<'_,AppState>)->Result<View,String>{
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
fn get_controls()->String{ std::fs::read_to_string(config::controls()).unwrap_or_else(|_|config::DEFAULT_CONTROLS.into()) }
#[tauri::command]
fn save_controls(text:String)->Result<(),String>{config::validate_controls(&text)?;std::fs::create_dir_all(config::dir()).map_err(err)?;config::atomic_write(&config::controls(),&text)}
#[tauri::command]
fn default_controls()->String{config::DEFAULT_CONTROLS.into()}
#[tauri::command]
fn open_folder(kind:String,s:State<'_,AppState>)->Result<(),String>{
    let c=s.cfg.lock().unwrap();
    let p=match kind.as_str(){
        "logs"=>config::logs(),"cache"=>config::cache(&c),"game"=>Path::new(get(&c,"game_exe")).parent().ok_or("Select a game first")?.into(),
        "saves"=>{let profile=get(&c,"profile");config::local().join("victory").join(if profile=="1"{"data".to_owned()}else{format!("data-profile{profile}")})},
        "engine"=>engine_dir(),_=>return Err("Unknown folder".into())
    };
    if matches!(kind.as_str(),"logs"|"cache"|"saves"){std::fs::create_dir_all(&p).map_err(err)?;}
    tauri_plugin_opener::open_path(p,None::<&str>).map_err(err)
}
#[tauri::command]
fn force_preload(s:State<'_,AppState>)->Result<(),String>{
    if s.run.busy(){return Err("Stop the game first.".into());}
    match std::fs::remove_file(config::dir().join("nightfox-prepared.txt")){Ok(())=>Ok(()),Err(e) if e.kind()==std::io::ErrorKind::NotFound=>Ok(()),Err(e)=>Err(err(e))}
}
#[tauri::command]
fn start(app:tauri::AppHandle,s:State<'_,AppState>,accept_memory:bool)->Result<(),String>{
    let v=view(&s);
    if !v.engine_ready || !v.game_ready {return Err("Select your own game executable and install victory.exe next to NightFox.exe.".into());}
    if !v.agility_ready {return Err("Install the Microsoft Agility SDK using the prerequisite check first.".into());}
    if v.commit_mb>0 && v.commit_mb<52*1024 && !accept_memory {return Err("Memory and page file total less than 52 GB. Review the prerequisite warning.".into());}
    let cfg=v.config; let specs=s.specs.clone(); let run=s.run.clone();
    if get(&cfg,"build")=="diag" && !v.diag_ready {return Err("victory-diag.exe is missing.".into());}
    if get(&cfg,"dlss")!="off" && !v.dlss_ready {return Err("DLSS requires a compatible NVIDIA card and the Streamline SDK. Select the SDK or turn DLSS off.".into());}
    if matches!(get(&cfg,"framegen"),"1"|"3"|"4") && (get(&cfg,"dlss")=="off" || system::rtx_series(&specs)<4 || (matches!(get(&cfg,"framegen"),"3"|"4") && system::rtx_series(&specs)<5)) {return Err("The selected DLSS frame generation mode is not supported by this configuration.".into());}
    run.begin()?;
    std::thread::spawn(move||{let result=launch::play(&app,&run,&cfg,&specs,&engine_dir());run.finish(&app,result);});
    Ok(())
}
#[tauri::command]
fn fetch_agility(app:tauri::AppHandle,s:State<'_,AppState>)->Result<(),String>{
    if !engine_dir().join("victory.exe").is_file(){return Err("victory.exe is missing.".into());}
    let run=s.run.clone();run.begin()?;
    std::thread::spawn(move||{let result=launch::agility(&app,&run,&engine_dir());run.finish(&app,result);});Ok(())
}
#[tauri::command]
fn stop(s:State<'_,AppState>){s.run.cancel();}
#[tauri::command]
fn skip_warm(s:State<'_,AppState>)->Result<(),String>{s.run.skip_warm()}
#[tauri::command]
fn open_releases()->Result<(),String>{tauri_plugin_opener::open_url("https://github.com/thelittlespace/NightFox/releases",None::<&str>).map_err(err)}
fn main(){
    let specs=system::specs(); let cfg=config::load(&specs);
    tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app,_,_|{if let Some(w)=app.get_webview_window("main"){let _=w.show();let _=w.set_focus();}}))
        .plugin(tauri_plugin_dialog::init()).plugin(tauri_plugin_opener::init())
        .manage(AppState{cfg:Mutex::new(cfg),specs,run:Arc::new(launch::Run::default())})
        .on_window_event(|window,event|{if let tauri::WindowEvent::CloseRequested{api,..}=event{if window.state::<AppState>().run.busy(){api.prevent_close();let _=window.emit("notice","Stop the current operation before closing NightFox.");}}})
        .invoke_handler(tauri::generate_handler![state,save_setting,set_path,reset_cache_path,recommended,get_controls,save_controls,default_controls,open_folder,force_preload,start,fetch_agility,stop,skip_warm,open_releases])
        .run(tauri::generate_context!()).expect("NightFox Manager");
}
