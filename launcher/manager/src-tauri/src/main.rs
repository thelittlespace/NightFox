#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]
mod config;
mod launch;
mod system;
mod mfg;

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
    mfg_report: Arc<Mutex<Option<mfg::Report>>>,
}
#[derive(Serialize)]
#[serde(rename_all="camelCase")]
struct View {
    config: Config,
    specs: system::Specs,
    engine_ready: bool,
    diag_ready: bool,
    dlss_ready: bool,
    fg_ready: bool,
    streamline_path: Option<String>,
    streamline_missing: Vec<String>,
    fidelityfx_path: String,
    mfg_cache_present: bool,
    mfg_cache_state: &'static str,
    cache_unavailable: bool,
    mfg_probe: mfg::ProbeView,
    rtx_series: u32,
    vip_import_available: bool,
    save_dir: String,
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
        dlss_ready:config::dlss_ready(&c,&s.specs),fg_ready:config::fg_ready(&c,&s.specs),
        streamline_path:config::streamline_dir(&c).map(|p|p.to_string_lossy().into()),
        streamline_missing:config::sdk_missing(&c),
        fidelityfx_path:config::fsr_dir(&c,&here).to_string_lossy().into(),
        mfg_cache_present:mfg::cache_present(),mfg_cache_state:mfg::cache_status(),cache_unavailable:config::cache_unavailable(&c),mfg_probe:mfg::report_view(s.mfg_report.lock().unwrap().as_ref(),&c,&s.specs,&here),rtx_series:system::rtx_series(&s.specs),vip_import_available:config::vip_exists(),save_dir:config::save_dir(&c).to_string_lossy().into(),
        game_ready:Path::new(get(&c,"game_exe")).is_file(),
        agility_ready:s.specs.os_build>=22000 || s.specs.os_build==0 || here.join("D3D12").join("D3D12Core.dll").is_file(),
        commit_mb:system::commit_mb(), busy:run.busy,run,config_error:s.config_error.clone(),available_commit_mb:system::available_commit_mb(),hags:system::hags(),fsr_ready:config::fsr_ready(&c,&here),version:env!("CARGO_PKG_VERSION"),
        cache_dir:if config::cache_unavailable(&c){get(&c,"cache_dir").to_owned()}else{config::cache(&c).to_string_lossy().into()}, log_dir:config::logs().to_string_lossy().into(), config:c,
    }
}
fn writable(s:&AppState)->Result<(),String>{if let Some(e)=&s.config_error{Err(e.clone())}else{Ok(())}}
#[tauri::command]
fn state(s:State<'_,AppState>)->View { view(&s) }
#[tauri::command]
fn save_setting(key:String,value:String,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    config::validate_setting(&key,&value)?;
    if key=="mfg_unlocker"&&value=="1"{return Err("Enable MFG through its explicit confirmation action.".into());}
    if s.run.busy() { return Err("Stop the game before changing launch settings.".into()); }
    {
        let mut c=s.cfg.lock().unwrap();
        let mut next=c.clone();
        next.insert(key.clone(),value);
        config::normalize_change(&mut next,&key);
        if key=="mfg_unlocker"&&get(&next,"mfg_unlocker")=="0"&&system::legacy_rtx(&s.specs)&&config::is_dlss_fg(get(&next,"framegen")){next.insert("framegen".into(),"0".into());}
        if key=="framegen"&&config::is_dlss_fg(get(&next,"framegen"))&&(!config::can_select_fg(&next,&s.specs,get(&next,"framegen"))||system::hags()==Some(false)){return Err("Unsupported DLSS Frame Generation selection or HAGS disabled.".into());}
        if key=="framegen"&&get(&next,"framegen")=="fsr"&&(!config::fsr_ready(&next,&engine_dir())||(get(&next,"resolution")!="1080"&&get(&next,"dlss")=="off")){return Err("FSR 3 requires the FidelityFX SDK and a compatible upscaler.".into());}
        if key=="dlss"&&get(&next,"dlss")!="off"&&!config::dlss_ready(&next,&s.specs){return Err("Select the complete Streamline SDK before enabling DLSS.".into());}
        config::save(&next)?; *c=next;
    }
    Ok(view(&s))
}
#[tauri::command]
fn set_path(kind:String,path:String,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    if s.run.busy() { return Err("Stop the game first.".into()); }
    let mut p=PathBuf::from(&path);
    if !p.is_absolute(){return Err("Select an absolute path.".into());}
    if kind=="game" && ["victory.exe","victory-diag.exe","nightfox-engine.exe","nightfox-engine-diag.exe","nightfox.exe","foxhound.exe"].iter().any(|name|p.file_name().is_some_and(|n|n.eq_ignore_ascii_case(name))){return Err("Select the game executable, not the manager or compatibility engine.".into());}
    if kind=="cache" { let canonical=std::fs::canonicalize(&p).map_err(err)?; if canonical.ancestors().any(|a|a.join(".victory-root").is_file()){return Err("Cache must be outside the source repository.".into());} }
    if kind=="streamline"{p=config::find_sdk(&p).ok_or("Choose Streamline SDK root or bin/x64 containing all DLSS Super Resolution files.")?;}
    let key=match kind.as_str(){
        "game" if p.is_file() && p.extension().is_some_and(|x|x.eq_ignore_ascii_case("exe"))=>"game_exe",
        "cache" if p.is_dir()=>"cache_dir",
        "streamline" if config::find_sdk(&p).is_some()=>"streamline_dir",
        "fidelityfx" if config::missing_files(&p,config::FSR_FILES).is_empty()=>"fidelityfx_dir",
        _=>return Err("Select a valid game executable, cache directory, NVIDIA Streamline SDK or AMD FidelityFX SDK directory.".into()),
    };
    { let mut c=s.cfg.lock().unwrap(); let mut next=c.clone(); next.insert(key.into(),p.to_string_lossy().into()); config::save(&next)?; *c=next; }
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
fn reset_graphics(scope:String,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap();writable(&s)?;
    if s.run.busy(){return Err("Stop the current operation before resetting graphics.".into());}
    {
        let mut c=s.cfg.lock().unwrap();let mut next=c.clone();
        config::reset_graphics(&mut next,&s.specs,&scope)?;config::save(&next)?;*c=next;
    }
    Ok(view(&s))
}
#[tauri::command]
fn backup_settings(s:State<'_,AppState>)->Result<String,String>{
    let _gate=s.gate.lock().unwrap();writable(&s)?;
    if s.run.busy(){return Err("Stop the current operation before creating a settings backup.".into());}
    let path=config::backup_settings(&s.cfg.lock().unwrap())?;
    Ok(path.to_string_lossy().into())
}
#[tauri::command]
fn recommended(s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap(); writable(&s)?;
    if s.run.busy(){return Err("Stop the game first.".into());}
    {
        let mut c=s.cfg.lock().unwrap(); let mut next=c.clone();
        let low=s.specs.gpu.as_ref().is_none_or(|g|g.vram_mb<11264);
        let dlss=config::dlss_ready(&next,&s.specs);
        for (k,v) in [("resolution",if low{"1080"}else{"1440"}),("dlss",if dlss{"balanced"}else{"off"}),("framegen","0"),("mfg_unlocker","0"),("mfg_game_unlock","0"),("dlss_preset","default"),("fps","title"),("vram","auto"),("textures","auto")] {next.insert(k.into(),v.into());}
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
        "logs"=>config::logs(),"cache"=>{if config::cache_unavailable(&c){return Err("The configured cache folder is unavailable. Select or reset it first.".into());}config::cache(&c)},"game"=>{let exe=Path::new(get(&c,"game_exe"));if !exe.is_file(){return Err("Select a game first.".into());}exe.parent().ok_or("Select a game first")?.into()},
        "saves"=>config::save_dir(&c),
        "mfg"=>mfg::cache().parent().ok_or("No MFG cache")?.to_owned(),
        "engine"=>engine_dir(),"settings"=>config::dir(),"backups"=>config::dir().join("backups"),_=>return Err("Unknown folder".into())
    };
    if matches!(kind.as_str(),"logs"|"cache"|"saves"|"mfg"|"settings"|"backups"){std::fs::create_dir_all(&p).map_err(err)?;}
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
    if v.cache_unavailable{return Err("The configured shader cache is unavailable. Reconnect its drive, select another folder or restore the default.".into());}
    let cfg=v.config; let specs=s.specs.clone(); let run=s.run.clone();
    if get(&cfg,"build")=="diag" && !v.diag_ready {return Err("The diagnostic engine is missing.".into());}
    config::validate_launch(&cfg,&specs,&engine_dir())?;
    if config::needs_mfg(&cfg,&specs){mfg::verify()?;}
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
fn import_vip(accepted:bool,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap();writable(&s)?;
    if !accepted{return Err("Confirm import of the previous NightFox profile.".into());}
    if s.run.busy(){return Err("Stop the current operation before importing.".into());}
    {
        let mut c=s.cfg.lock().unwrap();let (next,_backup)=config::import_vip(&s.specs,&c)?;*c=next;
    }
    Ok(view(&s))
}
fn latest_game_log(root:&Path)->Result<Option<PathBuf>,String>{
    let entries=match std::fs::read_dir(root){
        Ok(e)=>e,Err(e) if e.kind()==std::io::ErrorKind::NotFound=>return Ok(None),Err(e)=>return Err(err(e)),
    };
    Ok(entries.flatten().filter_map(|entry|{
        let kind=entry.file_type().ok()?;
        if !kind.is_file()||kind.is_symlink(){return None;}
        let name=entry.file_name();let n=name.to_str()?.strip_prefix("nightfox-run-")?.strip_suffix(".log")?.parse::<u128>().ok()?;
        Some((n,entry.path()))
    }).max_by_key(|(n,_)|*n).map(|(_,path)|path))
}
#[tauri::command]
fn diagnostic_log(kind:String)->Result<String,String>{
    use std::io::{Read,Seek,SeekFrom};
    let root=config::logs();
    let path=if kind=="game"{
        let Some(path)=latest_game_log(&root)? else{return Ok("No game log yet. Launch a local game first.".into());};path
    }else{
        let name=match kind.as_str(){
            "mfg-install"=>"get-mfg.log","mfg-test"=>"mfg-test.log","dlss-test"=>"dlss-test.log",
            "prepare"=>"nightfox-prepare.log","agility"=>"get-d3d12.log",_=>return Err("Unknown diagnostic log.".into())
        };
        root.join(name)
    };
    let mut f=match std::fs::File::open(&path){
        Ok(f)=>f,Err(e) if e.kind()==std::io::ErrorKind::NotFound=>return Ok("No log yet. Run the corresponding operation first.".into()),Err(e)=>return Err(err(e))
    };
    let len=f.metadata().map_err(err)?.len();let start=len.saturating_sub(65536);
    f.seek(SeekFrom::Start(start)).map_err(err)?;
    let mut bytes=Vec::new();f.take(65536).read_to_end(&mut bytes).map_err(err)?;
    let bytes=if start>0{bytes.iter().position(|b|*b==b'\n').map(|i|&bytes[i+1..]).unwrap_or(&bytes)}else{&bytes};
    Ok(format!("{}\n{}{}",path.file_name().unwrap_or_default().to_string_lossy(),if start>0{"[Last 64 KiB]\n"}else{""},String::from_utf8_lossy(bytes)))
}
#[cfg(test)]
mod diagnostic_tests{
    use super::*;
    #[test]fn latest_game_log_uses_numeric_session_names_only(){
        let d=tempfile::tempdir().unwrap();
        assert!(latest_game_log(d.path()).unwrap().is_none());
        for name in ["nightfox-run-9.log","nightfox-run-100.log","nightfox-run-99.log","nightfox-run-z.log","unrelated.log"]{std::fs::write(d.path().join(name),"test").unwrap();}
        std::fs::create_dir(d.path().join("nightfox-run-200.log")).unwrap();
        assert_eq!(latest_game_log(d.path()).unwrap().unwrap(),d.path().join("nightfox-run-100.log"));
    }
}
#[tauri::command]
fn enable_mfg(accepted:bool,s:State<'_,AppState>)->Result<View,String>{
    let _gate=s.gate.lock().unwrap();writable(&s)?;
    if !accepted{return Err("Explicit consent is required for the third-party MFG mod.".into());}
    if s.run.busy(){return Err("Stop the current operation first.".into());}
    if !system::legacy_rtx(&s.specs){return Err("MFG Unlocker is offered only for recognized GeForce RTX 20/30 hardware.".into());}
    {
        let mut c=s.cfg.lock().unwrap();let mut next=c.clone();
        if !config::fg_ready(&next,&s.specs){return Err("Select the complete Streamline SDK before enabling MFG.".into());}
        for (k,v) in [("mfg_unlocker","1"),("dlss","balanced"),("framegen","1"),("display","fullscreen"),("fps","title")]{next.insert(k.into(),v.into());}
        config::save(&next)?;*c=next;
    }
    Ok(view(&s))
}
#[tauri::command]
fn install_mfg(app:tauri::AppHandle,s:State<'_,AppState>,accepted:bool)->Result<(),String>{
    let _gate=s.gate.lock().unwrap();
    if !accepted||!system::legacy_rtx(&s.specs)||get(&s.cfg.lock().unwrap(),"mfg_unlocker")!="1"{
        return Err("Enable the optional RTX 20/30 MFG profile and explicitly confirm installation.".into());
    }
    let run=s.run.clone();run.begin("Verifying MFG Unlocker")?;
    let worker=run.clone();let handle=app.clone();
    if let Err(e)=std::thread::Builder::new().name("nightfox-mfg-install".into()).spawn(move||{
        let result=std::panic::catch_unwind(std::panic::AssertUnwindSafe(||launch::install_mfg(&handle,&worker,&engine_dir())))
            .unwrap_or_else(|_|Err("MFG installer failed unexpectedly.".into()));
        if result.is_ok(){let _=handle.emit("notice","Pinned MFG Unlocker v1.7.2 verified. Run the GPU test to check actual output.");}
        worker.finish(&handle,result);
    }){let msg=err(e);run.finish(&app,Err(msg.clone()));return Err(msg);}
    Ok(())
}
#[tauri::command]
fn graphics_probe(app:tauri::AppHandle,s:State<'_,AppState>,strict:bool)->Result<(),String>{
    let _gate=s.gate.lock().unwrap();writable(&s)?;
    let c=s.cfg.lock().unwrap().clone();let specs=s.specs.clone();
    config::validate_launch(&c,&specs,&engine_dir())?;
    if get(&c,"dlss")=="off"{return Err("Enable DLSS before testing.".into());}
    let key=if strict{
        if !config::needs_mfg(&c,&specs){return Err("Select the enabled MFG profile and a multiplier first.".into());}
        mfg::verify()?;Some(mfg::fingerprint(&c,&specs,&engine_dir())?)
    }else{None};
    let run=s.run.clone();run.begin(if strict{"Strict MFG GPU test"}else{"Streamline diagnostics"})?;
    let reports=s.mfg_report.clone();
    if strict{*reports.lock().unwrap()=None;}
    let worker=run.clone();let handle=app.clone();
    if let Err(e)=std::thread::Builder::new().name("nightfox-graphics-test".into()).spawn(move||{
        let result=std::panic::catch_unwind(std::panic::AssertUnwindSafe(||launch::probe(&handle,&worker,&c,&specs,&engine_dir(),strict)))
            .unwrap_or_else(|_|Err("Graphics test failed unexpectedly.".into()));
        if let Some(key)=key{
            let cancelled=worker.snapshot().stopping;
            if !cancelled{
                *reports.lock().unwrap()=Some(mfg::Report{key,passed:result.is_ok(),message:if result.is_ok(){"Strict 1920x1080 probe passed at the requested multiplier; gameplay is not certified.".into()}else{"Strict probe failed. See mfg-test.log.".into()}});
            }
        }else if result.is_ok(){let _=handle.emit("notice","Streamline diagnostics completed. Inspect dlss-test.log for actual GPU support.");}
        worker.finish(&handle,result);
    }){let msg=err(e);run.finish(&app,Err(msg.clone()));return Err(msg);}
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
        .manage(AppState{cfg:Mutex::new(cfg),config_error,gate:Mutex::new(()),specs,run:Arc::new(launch::Run::default()),mfg_report:Arc::new(Mutex::new(None))})
        .on_window_event(|window,event|{if let tauri::WindowEvent::CloseRequested{api,..}=event{if window.state::<AppState>().run.busy(){api.prevent_close();let _=window.emit("notice","Stop the current operation before closing NightFox.");}}})
        .invoke_handler(tauri::generate_handler![state,save_setting,set_path,reset_cache_path,reset_graphics,backup_settings,recommended,get_controls,save_controls,default_controls,open_folder,force_preload,start,fetch_agility,import_vip,diagnostic_log,enable_mfg,install_mfg,graphics_probe,stop,restart,skip_warm,open_releases])
        .run(tauri::generate_context!()).expect("NightFox Manager");
}
