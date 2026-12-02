use crate::system::{self, Specs};
use std::{collections::{BTreeMap, BTreeSet}, fs, io::{self, Write}, path::{Path, PathBuf}};
pub type Config = BTreeMap<String, String>;

pub const BASE: &[&str] = &["VICTORY_THIN=1",
    "VICTORY_JOIN_PARTS=8",
    "VICTORY_RELAY=2",
    "VICTORY_RELAY_COPY=1",
    "VICTORY_WIDE_BACK=1",
    "VICTORY_CARD_REHASH_RUNS=1",
    "VICTORY_JOIN_COPIES=1",
    "VICTORY_CARD_STEPS=2",
    "VICTORY_CARD_AWAKE=1",
    "VICTORY_CARD_BUFFERS_MIN_KB=64",
    "VICTORY_INDIRECT_WINDOW=1",
    "VICTORY_INDIRECT_BATCH=2",
    "VICTORY_UPLOAD_AHEAD=1",
    "VICTORY_SHOW_AFTER=1",
    "VICTORY_MAP_THREADS=1",
    "VICTORY_WC_NO_BACK=1",
    "VICTORY_WC_NO_BACK_MIN_KB=1024",
    "VICTORY_SOFT_VIEWS=copies",
    "VICTORY_TEXTURE_POOL=1",
    "VICTORY_RIPE_BLOCKS=0",
    "VICTORY_TEXTURE_NO_WAIT=1",
    "VICTORY_TEXTURE_CATCHUP=0",
    "VICTORY_TEXTURE_STAGE_MS=16",
    "VICTORY_LEVELS_ON_DEMAND=0",
    "VICTORY_PRELUDE_UPLOADS=1",
    "VICTORY_SHOW_NEW_LATER=1",
    "VICTORY_POOL_SMALL=0",
    "VICTORY_TABLED_REREAD=1",
    "VICTORY_QUEUE_HOST_TEXTURES=0",
    "VICTORY_TEXSPK_PASS_MS=8",
    "VICTORY_PASSES_HOT=1",
    "VICTORY_SUBMIT_SPLIT=1",
    "VICTORY_ASK_FIRST=1",
    "VICTORY_OFF_LINE=1",
    "VICTORY_FAULT_UNLOCKED=1",
    "VICTORY_STORE_BESIDE=1",
    "VICTORY_GUARD_HOT=50",
    "VICTORY_HEAP_SYNC_FIRST=1",
    "VICTORY_SYNC_IN_PLACE=1",
    "VICTORY_SPANS_QUICK=1",
    "VICTORY_SYNC_FINE=1",
    "VICTORY_HEAP_SYNC_AT_SUBMIT=1",
    "VICTORY_HELPER_PRIORITY=1",
    "VICTORY_AMBIENT=0.8",
    "VICTORY_AMBIENT_AIR=1.5",
    "VICTORY_AMBIENT_SPECULAR=1",
    "VICTORY_EARLY_DEPTH=1",
    "VICTORY_LEAVE_OUT=02384a60fda6f2d0,731a39171b568298",
    "VICTORY_PIPELINE_BOOK=1"];
pub const NOT_OF_SHADERS: &[&str] = &["VICTORY_DLSS",
    "VICTORY_DLSS_MODE",
    "VICTORY_DLSS_PRESET",
    "VICTORY_FRAMEGEN",
    "VICTORY_MFG_UNLOCKER",
    "VICTORY_MFG_WINMM_PROXY",
    "VICTORY_STREAMLINE_DIR",
    "VICTORY_VRAM_BUDGET_MB",
    "VICTORY_FRAME_INTERVAL_MS",
    "VICTORY_RECORD",
    "VICTORY_LOG",
    "VICTORY_GAME_DIR",
    "VICTORY_LEVELS_ON_DEMAND",
    "VICTORY_RIPE_BLOCKS",
    "VICTORY_AMBIENT",
    "VICTORY_AMBIENT_AIR",
    "VICTORY_AMBIENT_SPECULAR",
    "VICTORY_BVH_BUILDER",
    "VICTORY_DISPLAY",
    "VICTORY_LAUNCHER_KEYS",
    "VICTORY_CONTROLS_FILE",
    "VICTORY_PLACED_ORDER",
    "VICTORY_FRAMEGEN_FRAMES",
    "VICTORY_DATA_DIR",
    "VICTORY_GAMERTAG",
    "VICTORY_TEARING",
    "VICTORY_FSR_FRAMEGEN",
    "VICTORY_LEAVE_OUT",
    "VICTORY_HELPER_PRIORITY",
    "VICTORY_FG_RECT",
    "VICTORY_FG_BARS_CLEAR",
    "VICTORY_BCPACK_SAMPLES"];
pub const DEFAULT_CONTROLS: &str = "menu 1B 00\nview 09 00\na 0D 20\nb 08 00\nx 58 00\ny 59 00\nup 26 00\ndown 28 00\nleft 25 00\nright 27 00\nlb 51 00\nrb 45 00\nls 46 10\nrs 48 04\nlt 5A 02\nrt 43 01\nmove_up 57 00\nmove_down 53 00\nmove_left 41 00\nmove_right 44 00\nlook_up 49 00\nlook_down 4B 00\nlook_left 4A 00\nlook_right 4C 00\nmouse 1\nsensitivity 1\ninvert_y 0\ndeadzone 0.2\n";

pub const OPTIONS: &[(&str, &str, &[&str])] = &[
    ("resolution", "1440", &["1080","1440","3440","4k"]),
    ("dlss", "balanced", &["off","dlaa","quality","balanced","performance"]),
    ("framegen", "0", &["0","1","3","4","5","6","fsr","lossless"]),
    ("mfg_unlocker", "0", &["0","1"]),
    ("mfg_loader", "direct", &["direct","winmm"]),
    ("mfg_game_unlock", "0", &["0","1"]),
    ("dlss_preset", "default", &["default","e","f","j","k","l","m"]),
    ("display", "fullscreen", &["fullscreen","borderless","windowed"]),
    ("vram", "auto", &["auto","6","8","10","12","16","20","24"]),
    ("textures", "auto", &["auto","sharp","ondemand"]),
    ("water", "light", &["light","nopatches"]),
    ("ambient", "0.8", &["0.6","0.8","1.0","1.3","1.6"]),
    ("fps", "title", &["title","40","60"]),
    ("profile", "1", &["1","2","3","4"]),
    ("priority", "normal", &["normal","above","high"]),
    ("build", "release", &["release","diag"]),
    ("log", "full", &["full","warn"]),
];

pub fn local() -> PathBuf { std::env::var_os("LOCALAPPDATA").map(PathBuf::from).expect("Windows LOCALAPPDATA") }
pub fn dir() -> PathBuf { local().join("foxhound") }
pub fn logs() -> PathBuf { dir().join("logs") }
pub fn controls() -> PathBuf { dir().join("controls.txt") }
pub fn cache_unavailable(c:&Config)->bool{
    let configured=get(c,"cache_dir");
    !configured.is_empty()&&(!Path::new(configured).is_absolute()||!Path::new(configured).is_dir())
}
pub fn cache(c: &Config) -> PathBuf {
    let p = PathBuf::from(get(c,"cache_dir"));
    if p.is_dir() { p } else if get(c,"save_layout")=="vip" {local().join("NightFox").join("cache")} else { local().join("victory").join("cache") }
}
pub fn save_dir(c:&Config)->PathBuf{
    let profile=get(c,"profile");
    let name=if matches!(profile,"2"|"3"|"4"){format!("data-profile{profile}")}else{"data".to_owned()};
    let legacy=local().join("victory").join(&name);
    if get(c,"save_layout")=="vip"{
        let vip=local().join("NightFox").join(&name);
        if !vip.is_dir()&&legacy.is_dir(){legacy}else{vip}
    }else{legacy}
}
pub fn vip_exists()->bool{local().join("NightFox").join("launcher.ini").is_file()}
/// Explicit, backed-up import. The source settings/saves are never modified.
pub fn import_vip(specs:&Specs,current:&Config)->Result<(Config,String),String>{
    let source=local().join("NightFox");
    let raw=fs::read_to_string(source.join("launcher.ini")).map_err(err)?;
    let mut next=parse(&raw,specs);next.insert("save_layout".into(),"vip".into());
    // An imported mod setting is a preference, not new consent to load a DLL.
    next.insert("mfg_unlocker".into(),"0".into());next.insert("mfg_game_unlock".into(),"0".into());
    if system::legacy_rtx(specs)&&is_dlss_fg(get(&next,"framegen")){next.insert("framegen".into(),"0".into());}
    let old_controls=read_controls()?;
    let new_controls=match fs::read_to_string(source.join("controls.txt")){
        Ok(t)=>{validate_controls(&t)?;t},
        Err(e) if e.kind()==io::ErrorKind::NotFound=>old_controls.clone(),
        Err(e)=>return Err(err(e)),
    };
    fs::create_dir_all(dir()).map_err(err)?;
    let backup_root=dir().join("imports");fs::create_dir_all(&backup_root).map_err(err)?;
    let backup=tempfile::Builder::new().prefix("before-vip-").tempdir_in(backup_root).map_err(err)?.keep();
    if dir().join("launcher.ini").is_file(){fs::copy(dir().join("launcher.ini"),backup.join("launcher.ini")).map_err(err)?;}
    else{let text=current.iter().map(|(k,v)|format!("{k}={}\n",encode(v))).collect::<String>();atomic_write(&backup.join("launcher.ini"),&text)?;}
    atomic_write(&backup.join("controls.txt"),&old_controls)?;
    atomic_write(&controls(),&new_controls)?;
    if let Err(e)=save(&next){
        let restored=atomic_write(&controls(),&old_controls);
        return Err(format!("Import could not save settings: {e}. Controls rollback: {:?}. Backup: {}",restored,backup.display()));
    }
    Ok((next,backup.to_string_lossy().into()))
}
pub fn get<'a>(c: &'a Config, key: &str) -> &'a str { c.get(key).map(String::as_str).unwrap_or("") }
fn decode(s: &str) -> String {
    let mut result = String::new();
    let mut iter = s.chars();
    while let Some(c) = iter.next() {
        if c == '\\' {
            match iter.next() { Some('n') => result.push('\n'), Some(ch) => result.push(ch), None => result.push('\\') }
        } else { result.push(c); }
    }
    result
}
fn encode(s: &str) -> String { s.replace('\r', "").replace('\\', "\\\\").replace('\n', "\\n") }
pub fn load(specs: &Specs) -> Result<Config,String> {
    let path=dir().join("launcher.ini");
    let text=match fs::read_to_string(&path) {
        Ok(v)=>v,
        Err(e) if e.kind()==io::ErrorKind::NotFound=>String::new(),
        Err(e)=>return Err(format!("Cannot read {}: {e}. Existing settings will not be overwritten. Restart after correcting the file.",path.display())),
    };
    Ok(parse(&text,specs))
}
fn parse(text:&str,specs:&Specs)->Config {
    let mut c = Config::new();
    for line in text.trim_start_matches('\u{feff}').lines() {
        if let Some((k,v)) = line.split_once('=') { if !k.is_empty(){c.insert(k.to_owned(),decode(v));} }
    }
    let low = specs.gpu.as_ref().is_none_or(|g| g.vram_mb < 11264);
    for (key, default, values) in OPTIONS {
        if !values.contains(&get(&c,key)) {
            let value = if *key == "resolution" && low { "1080" } else if *key == "dlss" && !dlss_ready(&c,specs) { "off" } else { default };
            c.insert((*key).into(), value.into());
        }
    }
    // Normalize old Lossless Scaling profiles to their actual windowed mode.
    if get(&c,"framegen")=="lossless"{normalize_change(&mut c,"framegen");}
    c
}
pub fn defaults(specs:&Specs)->Config { parse("",specs) }

/// A scoped reset preserves library paths, save selection, controls and expert overrides.
/// The compatibility preset is deliberately conservative, not a performance guarantee.
pub fn reset_graphics(c:&mut Config,specs:&Specs,scope:&str)->Result<(),String>{
    let low=specs.gpu.as_ref().is_none_or(|g|g.vram_mb<11264);
    let recommended_resolution=if low{"1080"}else{"1440"};
    let dlss=if dlss_ready(c,specs){"balanced"}else{"off"};
    let values:Vec<(&str,&str)>=match scope{
        "display"=>vec![("resolution",recommended_resolution),("display",if get(c,"framegen")=="lossless"{"windowed"}else{"fullscreen"}),("water","light"),("ambient","0.8")],
        "upscaling"=>vec![("dlss",dlss),("dlss_preset","default"),("framegen","0"),("mfg_unlocker","0"),("mfg_loader","direct"),("mfg_game_unlock","0")],
        "performance"=>vec![("fps","title"),("vram","auto"),("textures","auto")],
        "compatibility"=>vec![("resolution","1080"),("display","fullscreen"),("water","light"),("ambient","0.8"),
            ("dlss","off"),("dlss_preset","default"),("framegen","0"),("mfg_unlocker","0"),("mfg_loader","direct"),("mfg_game_unlock","0"),
            ("fps","title"),("vram","auto"),("textures","auto")],
        _=>return Err("Unknown graphics reset scope.".into()),
    };
    for (key,value) in values{c.insert(key.into(),value.into());}
    if scope=="display"{normalize_change(c,"resolution");normalize_change(c,"display");}
    Ok(())
}
/// Save a new local snapshot without overwriting existing files or game data.
pub fn backup_settings(c:&Config)->Result<PathBuf,String>{
    let text=read_controls()?;
    backup_settings_to(c,&text,&dir().join("backups"))
}
fn backup_settings_to(c:&Config,text:&str,root:&Path)->Result<PathBuf,String>{
    fs::create_dir_all(root).map_err(err)?;
    let backup=tempfile::Builder::new().prefix("settings-").tempdir_in(root).map_err(err)?;
    let raw=c.iter().map(|(k,v)|format!("{k}={}\n",encode(v))).collect::<String>();
    atomic_write(&backup.path().join("launcher.ini"),&raw)?;
    atomic_write(&backup.path().join("controls.txt"),text)?;
    Ok(backup.keep())
}

pub fn save(c: &Config) -> Result<(),String> {
    fs::create_dir_all(dir()).map_err(err)?;
    let value = c.iter().map(|(k,v)| format!("{k}={}\n", encode(v))).collect::<String>();
    atomic_write(&dir().join("launcher.ini"), &value)
}
pub fn atomic_write(path: &Path, text: &str) -> Result<(), String> {
    let parent=path.parent().ok_or("Missing destination directory")?;
    let mut tmp=tempfile::NamedTempFile::new_in(parent).map_err(err)?;
    tmp.write_all(text.as_bytes()).map_err(err)?;
    tmp.as_file().sync_all().map_err(err)?;
    tmp.persist(path).map_err(|e|format!("Cannot replace {}: {}",path.display(),e.error))?;
    Ok(())
}
pub fn err(e: impl std::fmt::Display) -> String { e.to_string() }
pub fn validate_setting(key: &str, value: &str) -> Result<(),String> {
    if OPTIONS.iter().any(|(k,_,v)| *k==key && v.contains(&value)) { Ok(()) } else if key=="extra" && value.len()<=16384 && !value.contains('\0') {validate_overrides(value)}
    else { Err(format!("Invalid setting: {key}")) }
}
pub const DLSS_FILES:&[&str]=&["sl.interposer.dll","sl.common.dll","sl.dlss.dll","nvngx_dlss.dll"];
pub const FG_FILES:&[&str]=&["sl.dlss_g.dll","sl.reflex.dll","sl.pcl.dll","nvngx_dlssg.dll"];
pub const FSR_FILES:&[&str]=&["amd_fidelityfx_loader_dx12.dll","amd_fidelityfx_framegeneration_dx12.dll"];
pub fn missing_files(dir:&Path,files:&[&str])->Vec<String>{
    files.iter().filter(|n|!dir.join(n).is_file()).map(|n|(*n).to_owned()).collect()
}
pub fn find_sdk(p:&Path)->Option<PathBuf>{
    if !p.is_absolute(){return None;}
    [p.to_owned(),p.join("bin").join("x64")].into_iter().find(|p|missing_files(p,DLSS_FILES).is_empty())
}
pub fn sdk_missing(c:&Config)->Vec<String>{
    let configured=get(c,"streamline_dir");
    let p=if configured.is_empty(){
        std::env::current_exe().ok().and_then(|p|p.parent().map(|d|d.join("streamline"))).unwrap_or_default()
    }else{PathBuf::from(configured)};
    let all:Vec<_>=DLSS_FILES.iter().chain(FG_FILES).copied().collect();
    if !p.is_absolute(){return all.iter().map(|n|(*n).into()).collect();}
    [p.clone(),p.join("bin").join("x64")].iter().map(|d|missing_files(d,&all)).min_by_key(Vec::len).unwrap_or_default()
}
pub fn streamline_dir(c:&Config)->Option<PathBuf>{
    let configured=get(c,"streamline_dir");
    if !configured.is_empty(){return find_sdk(Path::new(configured));}
    let here=std::env::current_exe().ok()?.parent()?.to_owned();
    find_sdk(&here.join("streamline"))
}
pub fn dlss_ready(c:&Config,specs:&Specs)->bool {
    system::is_rtx(specs)&&streamline_dir(c).is_some()
}
pub fn fg_ready(c:&Config,specs:&Specs)->bool{
    dlss_ready(c,specs)&&streamline_dir(c).is_some_and(|p|missing_files(&p,FG_FILES).is_empty())
}
pub fn is_dlss_fg(fg:&str)->bool{matches!(fg,"1"|"3"|"4"|"5"|"6")}
pub fn multiplier(fg:&str)->u32{if fg=="1"{2}else{fg.parse().unwrap_or(0)}}
pub fn needs_mfg(c:&Config,specs:&Specs)->bool{
    get(c,"mfg_unlocker")=="1"&&system::legacy_rtx(specs)&&is_dlss_fg(get(c,"framegen"))&&get(c,"dlss")!="off"
}
pub fn can_select_fg(c:&Config,specs:&Specs,fg:&str)->bool{
    let series=system::rtx_series(specs);
    is_dlss_fg(fg)&&fg_ready(c,specs)&&get(c,"dlss")!="off"&&
      (series>=5||(series==4&&fg=="1")||(system::legacy_rtx(specs)&&get(c,"mfg_unlocker")=="1"))
}
pub fn fsr_dir(c:&Config,here:&Path)->PathBuf{
    let p=PathBuf::from(get(c,"fidelityfx_dir"));
    if p.is_absolute(){p}else{here.join("fidelityfx")}
}
pub fn fsr_ready(c:&Config,here:&Path)->bool{missing_files(&fsr_dir(c,here),FSR_FILES).is_empty()}
pub fn graphics_override_key(k:&str)->String{
    let k=k.trim().to_ascii_uppercase();
    if let Some(s)=k.strip_prefix("NIGHTFOX_"){format!("VICTORY_{s}")}else if k.starts_with("VICTORY_"){k}else{format!("VICTORY_{k}")}
}
// Graphics selections are the single source of truth. Other expert overrides
// remain available; do not allow them to silently contradict the UI or opt in to a mod.
fn managed_graphics_key(k:&str)->bool{
    matches!(k,"VICTORY_DLSS"|"VICTORY_DLSS_MODE"|"VICTORY_DLSS_PRESET"|"VICTORY_STREAMLINE_DIR"|
    "VICTORY_FRAMEGEN"|"VICTORY_FRAMEGEN_FRAMES"|"VICTORY_FSR_FRAMEGEN"|"VICTORY_FIDELITYFX_DIR"|
    "VICTORY_MFG_UNLOCKER"|"VICTORY_MFG_WINMM_PROXY"|"VICTORY_DISPLAY"|"VICTORY_NATIVE_1440P"|
    "VICTORY_NATIVE_ULTRAWIDE"|"VICTORY_CONSOLE"|"VICTORY_FRAME_INTERVAL_MS")
}
pub fn validate_overrides(text:&str)->Result<(),String>{
    let mut keys=BTreeSet::new();
    for (i,line) in text.lines().enumerate(){
        let line=line.trim();if line.is_empty()||line.starts_with('#'){continue;}
        let (key,_)=line.split_once('=').ok_or_else(||format!("Override line {} must be NAME=value.",i+1))?;
        let key=key.trim();
        if key.is_empty()||!key.bytes().all(|b|b.is_ascii_alphanumeric()||b==b'_'){return Err(format!("Invalid override key on line {}.",i+1));}
        let key=graphics_override_key(key);
        if managed_graphics_key(&key){return Err(format!("{key} is controlled in Graphics. Remove this override to keep the launch profile consistent."));}
        if !keys.insert(key.clone()){return Err(format!("Duplicate override {key}."));}
    }
    Ok(())
}
pub fn validate_controls(text: &str) -> Result<(),String> {
    let names: Vec<_> = DEFAULT_CONTROLS.lines().filter_map(|l| l.split_whitespace().next()).collect();
    if text.len() > 8192 { return Err("Controls file is too large".into()); }
    let mut seen=BTreeSet::new();
    for line in text.lines().filter(|l| !l.trim().is_empty() && !l.trim_start().starts_with('#')) {
        let v: Vec<_> = line.split_whitespace().collect();
        if v.is_empty() || !names.contains(&v[0]) { return Err(format!("Unknown control: {line}")); }
        if !seen.insert(v[0]) {return Err(format!("Duplicate control: {}",v[0]));}
        let ok = match v[0] {
            "mouse"|"invert_y" => v.len()==2 && ["0","1"].contains(&v[1]),
            "sensitivity" => v.len()==2 && v[1].parse::<f64>().is_ok_and(|n| n.is_finite() && (0.05..=20.0).contains(&n)),
            "deadzone" => v.len()==2 && v[1].parse::<f64>().is_ok_and(|n| (0.0..=0.9).contains(&n)),
            _ => (2..=3).contains(&v.len()) && v[1..].iter().all(|n| u8::from_str_radix(n,16).is_ok()),
        };
        if !ok { return Err(format!("Invalid control: {line}")); }
    }
    Ok(())
}
pub fn environment(c: &Config, specs: &Specs, exe: &Path) -> BTreeMap<String,String> {
    let mut e: BTreeMap<String,String> = BASE.iter().filter_map(|v| v.split_once('=')).map(|(k,v)|(k.into(),v.into())).collect();
    let mut put = |k: &str,v: &str| { e.insert(k.into(),v.into()); };
    match get(c,"resolution") { "1440"=>put("VICTORY_NATIVE_1440P","1"),"3440"=>put("VICTORY_NATIVE_ULTRAWIDE","1"),_=>{} }
    let fg = get(c,"framegen");
    if get(c,"dlss")!="off" && dlss_ready(c,specs) {
        put("VICTORY_DLSS","1");
        put("VICTORY_DLSS_MODE",get(c,"dlss"));
        if let Some(dir)=streamline_dir(c){put("VICTORY_STREAMLINE_DIR",&dir.to_string_lossy());}
        put("VICTORY_DLSS_PRESET",get(c,"dlss_preset"));
        if can_select_fg(c,specs,fg) {
            put("VICTORY_FRAMEGEN","1");
            put("VICTORY_FRAMEGEN_FRAMES",&multiplier(fg).to_string());
            if needs_mfg(c,specs){put("VICTORY_MFG_UNLOCKER","1");}
        }
    }
    if let Ok(n)=get(c,"vram").parse::<u32>() { put("VICTORY_VRAM_BUDGET_MB",&(n*1024).to_string()); }
    if get(c,"textures")=="ondemand" { put("VICTORY_LEVELS_ON_DEMAND","1"); }
    put("VICTORY_AMBIENT",get(c,"ambient"));
    put("VICTORY_DISPLAY",get(c,"display"));
    if get(c,"water")=="nopatches" { put("VICTORY_LEAVE_OUT","02384a60fda6f2d0,731a39171b568298,5dc3b25986622949,6f225b641c5b0708"); }
    if fg=="fsr" { if let Some(here)=std::env::current_exe().ok().and_then(|p|p.parent().map(Path::to_owned)){put("VICTORY_FIDELITYFX_DIR",&fsr_dir(c,&here).to_string_lossy());} put("VICTORY_FSR_FRAMEGEN","1"); put("VICTORY_FG_RECT","auto"); put("VICTORY_FG_BARS_CLEAR","1"); }
    if fg=="lossless" {
        put("VICTORY_DISPLAY","windowed"); put("VICTORY_TEARING","0"); put("VICTORY_HELPER_PRIORITY","0");
        if get(c,"vram")=="auto" {
            if let Some(g)=specs.gpu.as_ref().filter(|g| g.vram_mb>4096) { put("VICTORY_VRAM_BUDGET_MB",&(g.vram_mb-2560).to_string()); }
        }
    }
    put("VICTORY_LAUNCHER_KEYS","1");
    put("VICTORY_CONTROLS_FILE",&controls().to_string_lossy());
    put("VICTORY_CACHE_DIR",&cache(c).to_string_lossy());
    put("VICTORY_GAME_DIR",&exe.parent().unwrap_or(exe).to_string_lossy());
    match get(c,"fps") { "40"=>put("VICTORY_FRAME_INTERVAL_MS","25"),"60"=>put("VICTORY_FRAME_INTERVAL_MS","16.667"),_=>{} }
    let profile=get(c,"profile");
    if get(c,"save_layout")=="vip" || matches!(profile,"2"|"3"|"4") {put("VICTORY_DATA_DIR",&save_dir(c).to_string_lossy());}
    if matches!(profile,"2"|"3"|"4") {
        put("VICTORY_GAMERTAG",&format!("Player {profile}"));
    }
    put("VICTORY_LOG",if get(c,"log")=="warn" {"warn"} else {"info"});
    if get(c,"build")=="diag" { put("VICTORY_RECORD",&dir().join("captures").to_string_lossy()); }
    for line in get(c,"extra").lines() {
        if let Some((k,v))=line.trim().split_once('=') {
            let k=k.trim().to_ascii_uppercase();
            if k.is_empty() || !k.bytes().all(|b| b.is_ascii_alphanumeric() || b==b'_') { continue; }
            let key=graphics_override_key(&k);
            if managed_graphics_key(&key){continue;}
            // The same advanced VICTORY_* overrides are intentionally supported.
            put(&key,v.trim());
        }
    }
    e
}

/// A launch selection must agree with the supported engine modes.
pub fn validate_launch(c:&Config,specs:&Specs,here:&Path)->Result<(),String>{
    validate_overrides(get(c,"extra"))?;
    let fg=get(c,"framegen");
    let dlss=get(c,"dlss");
    if dlss!="off"&&!dlss_ready(c,specs){return Err("DLSS needs a recognized RTX GPU and all four Super Resolution SDK files. Select the Streamline SDK or turn DLSS off.".into());}
    if is_dlss_fg(fg){
        if !can_select_fg(c,specs,fg){return Err("Selected DLSS Frame Generation needs the full Streamline SDK, DLSS and a supported RTX profile. RTX 20/30 requires explicit MFG opt-in; RTX 40 supports 2x.".into());}
        if get(c,"display")!="fullscreen"{return Err("DLSS Frame Generation requires fullscreen display mode.".into());}
        if system::hags()==Some(false){return Err("Enable hardware-accelerated GPU scheduling in Windows for DLSS Frame Generation.".into());}
        let env=environment(c,specs,Path::new(get(c,"game_exe")));
        let on=|key:&str|env.get(key).is_some_and(|v|v.trim()=="1");
        if !on("VICTORY_THIN")&&!on("VICTORY_ASYNC_SUBMIT"){return Err("DLSS Frame Generation requires ordered submissions (THIN or ASYNC_SUBMIT).".into());}
        if on("VICTORY_STREAMLINE_PRESENT"){return Err("STREAMLINE_PRESENT conflicts with DLSS Frame Generation.".into());}
    }
    if fg=="fsr" {
        if get(c,"resolution")!="1080"&&dlss=="off"{return Err("FSR 3 on Series X needs DLSS upscaling. Choose Series S or enable DLSS.".into());}
        if !fsr_ready(c,here){return Err(format!("Missing AMD FidelityFX SDK files: {}",missing_files(&fsr_dir(c,here),FSR_FILES).join(", ")));}
    }
    if fg=="lossless"&&get(c,"display")!="windowed"{return Err("Lossless Scaling requires windowed mode.".into());}
    if matches!(fg,"fsr"|"lossless")&&matches!(dlss,"quality"|"dlaa"){
        return Err("Use DLSS Balanced, Performance or Off with the selected frame generation mode.".into());
    }
    Ok(())
}
pub fn normalize_change(c:&mut Config,key:&str){
    if matches!(key,"framegen"|"dlss")&&matches!(get(c,"framegen"),"fsr"|"lossless")&&matches!(get(c,"dlss"),"quality"|"dlaa"){
        c.insert("dlss".into(),"balanced".into());
    }
    if key=="dlss"&&get(c,"dlss")=="off"&&is_dlss_fg(get(c,"framegen")){
        c.insert("framegen".into(),"0".into());
    }
    if key=="framegen"&&is_dlss_fg(get(c,"framegen")){
        c.insert("display".into(),"fullscreen".into());
    }
    if key=="display"&&get(c,"display")!="fullscreen"&&is_dlss_fg(get(c,"framegen")){
        c.insert("framegen".into(),"0".into());
    }
    if matches!(key,"framegen"|"display")&&get(c,"framegen")=="lossless"{c.insert("display".into(),"windowed".into());}
    if (key=="resolution"||key=="dlss")&&get(c,"framegen")=="fsr"&&get(c,"resolution")!="1080"&&get(c,"dlss")=="off"{
        c.insert("framegen".into(),"0".into());
    }
}
pub fn read_controls()->Result<String,String>{
    match fs::read_to_string(controls()){
        Ok(text)=>Ok(text),
        Err(e) if e.kind()==io::ErrorKind::NotFound=>Ok(DEFAULT_CONTROLS.into()),
        Err(e)=>Err(format!("Cannot read controls: {e}")),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn ini_roundtrip() {
        let x=r"C:\test\new folder".to_string()+"\nVICTORY_LOG=warn";
        assert_eq!(decode(&encode(&x)),x);
    }
    #[test] fn atomic_replacement_preserves_latest_content() {
        let d=tempfile::tempdir().unwrap();
        let path=d.path().join("launcher.ini");
        atomic_write(&path,"old").unwrap();
        atomic_write(&path,"new").unwrap();
        assert_eq!(fs::read_to_string(path).unwrap(),"new");
    }
    #[test] fn dependent_options_are_consistent() {
        let mut c=Config::from([("framegen".into(),"3".into()),("dlss".into(),"off".into())]);
        normalize_change(&mut c,"dlss");
        assert_eq!(get(&c,"framegen"),"0");
        c.insert("framegen".into(),"fsr".into());c.insert("dlss".into(),"quality".into());
        normalize_change(&mut c,"dlss");
        assert_eq!(get(&c,"dlss"),"balanced");
    }
    #[test] fn controls_validation_matches_engine() {
        assert!(validate_controls("a 20\nsensitivity 20\ndeadzone 0.9").is_ok());
        assert!(validate_controls("a 20\na 21").is_err());
        assert!(validate_controls("deadzone 1").is_err());
        assert!(validate_controls("sensitivity NaN").is_err());
    }
    #[test] fn override_validation_is_consistent(){
        assert!(validate_overrides("# comment\nTHIN=1\nNIGHTFOX_GUARD_HOT=50").is_ok());
        assert!(validate_overrides("NIGHTFOX_FRAMEGEN=1").is_err());
        assert!(validate_overrides("VICTORY_MFG_UNLOCKER=1").is_err());
        assert!(validate_overrides("THIN=1\nVICTORY_THIN=0").is_err());
    }
    #[test] fn sdk_resolves_root_and_reports_missing_plugins(){
        let d=tempfile::tempdir().unwrap();
        let bin=d.path().join("bin").join("x64");fs::create_dir_all(&bin).unwrap();
        for n in DLSS_FILES{fs::write(bin.join(n),"fixture").unwrap();}
        assert_eq!(find_sdk(d.path()),Some(bin.clone()));
        assert_eq!(missing_files(&bin,FG_FILES).len(),FG_FILES.len());
        fs::remove_file(bin.join("sl.dlss.dll")).unwrap();
        assert!(find_sdk(d.path()).is_none());
    }
    #[test] fn all_frame_generation_multipliers(){
        for n in ["1","3","4","5","6"]{assert!(is_dlss_fg(n));assert!((2..=6).contains(&multiplier(n)));}
        assert!(!is_dlss_fg("fsr"));
        let mut c=Config::from([("framegen".into(),"lossless".into()),("display".into(),"fullscreen".into())]);
        normalize_change(&mut c,"framegen");assert_eq!(get(&c,"display"),"windowed");
    }
    #[test] fn all_declared_setting_values_are_validated(){
        for (key,default,values) in OPTIONS{
            assert!(values.contains(default),"{key}");
            for value in *values{assert!(validate_setting(key,value).is_ok(),"{key}={value}");}
            assert!(validate_setting(key,"not-a-setting").is_err(),"{key}");
        }
    }
    #[test] fn effective_fg_matrix_and_sdk_flags(){
        let d=tempfile::tempdir().unwrap();
        for n in DLSS_FILES.iter().chain(FG_FILES){fs::write(d.path().join(n),"fixture").unwrap();}
        for series in [2,3,4,5]{
            let specs=Specs{cpu:"test".into(),threads:8,ram_mb:32768,gpu:Some(system::Gpu{name:format!("NVIDIA GeForce RTX {}070",series),vendor:"NVIDIA".into(),vram_mb:8192}),os:"test".into(),os_build:26000};
            let mut c=defaults(&specs);
            c.insert("streamline_dir".into(),d.path().to_string_lossy().into());
            c.insert("dlss".into(),"balanced".into());
            for opt_in in ["0","1"]{
                c.insert("mfg_unlocker".into(),opt_in.into());
                for fg in ["0","1","3","4","5","6"]{
                    c.insert("framegen".into(),fg.into());
                    let env=environment(&c,&specs,Path::new(r"C:\Game\game.exe"));
                    let supported=fg!="0"&&(series==5||(series==4&&fg=="1")||(series<=3&&opt_in=="1"));
                    assert_eq!(env.get("VICTORY_FRAMEGEN").map(String::as_str)==Some("1"),supported,"series {series}, fg {fg}, opt-in {opt_in}");
                    assert_eq!(env.get("VICTORY_MFG_UNLOCKER").map(String::as_str)==Some("1"),supported&&series<=3&&opt_in=="1");
                    if supported{assert_eq!(env.get("VICTORY_FRAMEGEN_FRAMES"),Some(&multiplier(fg).to_string()));}
                    assert!(!env.contains_key("VICTORY_MFG_WINMM_PROXY"));
                }
            }
        }
    }
    #[test] fn settings_backup_is_unique_and_keeps_saved_content(){
        let d=tempfile::tempdir().unwrap();
        let c=Config::from([("profile".into(),"3".into()),("resolution".into(),"1440".into())]);
        let a=backup_settings_to(&c,"a 0D 20\n",d.path()).unwrap();
        let b=backup_settings_to(&c,"a 41 20\n",d.path()).unwrap();
        assert_ne!(a,b);
        assert!(fs::read_to_string(a.join("launcher.ini")).unwrap().contains("profile=3"));
        assert_eq!(fs::read_to_string(a.join("controls.txt")).unwrap(),"a 0D 20\n");
        assert_eq!(fs::read_to_string(b.join("controls.txt")).unwrap(),"a 41 20\n");
    }
    #[test] fn graphics_resets_preserve_paths_and_disable_optional_mods(){
        let specs=Specs{cpu:"test".into(),threads:8,ram_mb:32768,gpu:None,os:"test".into(),os_build:26000};
        let mut c=defaults(&specs);
        for(k,v)in [("profile","3"),("game_exe",r"C:\Game\game.exe"),("cache_dir",r"D:\Cache"),("extra","THIN=1"),("streamline_dir",r"C:\SDK"),("framegen","3"),("mfg_unlocker","1"),("mfg_game_unlock","1"),("fps","60")]{c.insert(k.into(),v.into());}
        reset_graphics(&mut c,&specs,"performance").unwrap();
        assert_eq!(get(&c,"fps"),"title");assert_eq!(get(&c,"framegen"),"3");
        reset_graphics(&mut c,&specs,"compatibility").unwrap();
        assert_eq!(get(&c,"framegen"),"0");assert_eq!(get(&c,"dlss"),"off");assert_eq!(get(&c,"mfg_unlocker"),"0");assert_eq!(get(&c,"mfg_game_unlock"),"0");
        assert_eq!(get(&c,"profile"),"3");assert_eq!(get(&c,"game_exe"),r"C:\Game\game.exe");assert_eq!(get(&c,"cache_dir"),r"D:\Cache");assert_eq!(get(&c,"extra"),"THIN=1");assert_eq!(get(&c,"streamline_dir"),r"C:\SDK");
        let before=c.clone();assert!(reset_graphics(&mut c,&specs,"bad").is_err());assert_eq!(before,c);
        c.insert("framegen".into(),"lossless".into());
        reset_graphics(&mut c,&specs,"display").unwrap();assert_eq!(get(&c,"display"),"windowed");
    }
    #[test] fn setting_validation() {
        assert!(validate_setting("resolution","3440").is_ok());
        assert!(validate_setting("resolution","bad").is_err());
        assert!(validate_setting("game_exe","unsafe").is_err());
        assert!(validate_controls(DEFAULT_CONTROLS).is_ok());
        assert!(validate_controls("mouse 2").is_err());
    }
}
