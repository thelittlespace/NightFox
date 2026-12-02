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
    ("framegen", "0", &["0","1","3","4","fsr","lossless"]),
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
pub fn cache(c: &Config) -> PathBuf {
    let p = PathBuf::from(get(c,"cache_dir"));
    if p.is_dir() { p } else { local().join("victory").join("cache") }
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
    let low = specs.gpu.as_ref().is_some_and(|g| g.vram_mb < 11264);
    for (key, default, values) in OPTIONS {
        if !values.contains(&get(&c,key)) {
            let value = if *key == "resolution" && low { "1080" } else if *key == "dlss" && !dlss_ready(&c,specs) { "off" } else { default };
            c.insert((*key).into(), value.into());
        }
    }
    c
}
pub fn defaults(specs:&Specs)->Config { parse("",specs) }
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
    if OPTIONS.iter().any(|(k,_,v)| *k==key && v.contains(&value)) || (key=="extra" && value.len() <= 16384 && !value.contains('\0')) { Ok(()) }
    else { Err(format!("Invalid setting: {key}")) }
}
pub fn dlss_ready(c: &Config, specs: &Specs) -> bool {
    Path::new(get(c,"streamline_dir")).join("sl.interposer.dll").is_file() &&
      specs.gpu.as_ref().is_none_or(|g| g.vendor == "NVIDIA" && system::rtx_series(specs) > 0)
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
        put("VICTORY_STREAMLINE_DIR",get(c,"streamline_dir"));
        let series=system::rtx_series(specs);
        if matches!(fg,"1"|"3"|"4") && series>=4 {
            put("VICTORY_FRAMEGEN","1");
            if fg!="1" && series>=5 { put("VICTORY_FRAMEGEN_FRAMES",fg); }
        }
    }
    if let Ok(n)=get(c,"vram").parse::<u32>() { put("VICTORY_VRAM_BUDGET_MB",&(n*1024).to_string()); }
    if get(c,"textures")=="ondemand" { put("VICTORY_LEVELS_ON_DEMAND","1"); }
    put("VICTORY_AMBIENT",get(c,"ambient"));
    put("VICTORY_DISPLAY",get(c,"display"));
    if get(c,"water")=="nopatches" { put("VICTORY_LEAVE_OUT","02384a60fda6f2d0,731a39171b568298,5dc3b25986622949,6f225b641c5b0708"); }
    if fg=="fsr" { put("VICTORY_FSR_FRAMEGEN","1"); put("VICTORY_FG_RECT","auto"); put("VICTORY_FG_BARS_CLEAR","1"); }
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
    if matches!(profile,"2"|"3"|"4") {
        put("VICTORY_DATA_DIR",&local().join("victory").join(format!("data-profile{profile}")).to_string_lossy());
        put("VICTORY_GAMERTAG",&format!("Player {profile}"));
    }
    put("VICTORY_LOG",if get(c,"log")=="warn" {"warn"} else {"info"});
    if get(c,"build")=="diag" { put("VICTORY_RECORD",&dir().join("captures").to_string_lossy()); }
    for line in get(c,"extra").lines() {
        if let Some((k,v))=line.trim().split_once('=') {
            let k=k.trim().to_ascii_uppercase();
            if k.is_empty() || !k.bytes().all(|b| b.is_ascii_alphanumeric() || b==b'_') { continue; }
            let key=if k.starts_with("VICTORY_"){k}else{format!("VICTORY_{k}")};
            // The same advanced VICTORY_* overrides are intentionally supported.
            put(&key,v.trim());
        }
    }
    e
}

/// A launch selection must agree with the supported engine modes.
pub fn validate_launch(c:&Config,specs:&Specs,here:&Path)->Result<(),String> {
    let fg=get(c,"framegen");
    let dlss=get(c,"dlss");
    if dlss!="off" && !dlss_ready(c,specs) {return Err("DLSS requires a compatible NVIDIA card and the Streamline SDK. Select the SDK or turn DLSS off.".into());}
    if matches!(fg,"1"|"3"|"4") {
        let series=system::rtx_series(specs);
        if dlss=="off" || series<4 || (matches!(fg,"3"|"4") && series<5) {
            return Err("The selected DLSS frame generation mode requires DLSS and a supported RTX GPU.".into());
        }
        if get(c,"display")!="fullscreen" {return Err("DLSS frame generation requires fullscreen display mode.".into());}
        if system::hags()==Some(false) {return Err("Enable hardware-accelerated GPU scheduling in Windows for DLSS frame generation.".into());}
    }
    if fg=="fsr" {
        if get(c,"resolution")!="1080" && dlss=="off" {return Err("FSR 3 frame generation on Series X requires DLSS upscaling. Use Series S or enable DLSS.".into());}
        let sdk=here.join("fidelityfx");
        if !["amd_fidelityfx_loader_dx12.dll","amd_fidelityfx_framegeneration_dx12.dll"].iter().all(|n|sdk.join(n).is_file()){
            return Err("FSR 3 needs the two AMD FidelityFX SDK libraries in the fidelityfx folder next to victory.exe.".into());
        }
    }
    if matches!(fg,"fsr"|"lossless") && matches!(dlss,"quality"|"dlaa") {
        return Err("Use DLSS Balanced, Performance or Off with the selected frame generation mode.".into());
    }
    Ok(())
}
pub fn normalize_change(c:&mut Config,key:&str) {
    if matches!(key,"framegen"|"dlss") && matches!(get(c,"framegen"),"fsr"|"lossless") && matches!(get(c,"dlss"),"quality"|"dlaa"){
        c.insert("dlss".into(),"balanced".into());
    }
    if key=="dlss" && get(c,"dlss")=="off" && matches!(get(c,"framegen"),"1"|"3"|"4"){
        c.insert("framegen".into(),"0".into());
    }
    if key=="framegen" && matches!(get(c,"framegen"),"1"|"3"|"4"){
        c.insert("display".into(),"fullscreen".into());
    }
    if key=="display" && get(c,"display")!="fullscreen" && matches!(get(c,"framegen"),"1"|"3"|"4"){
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
    #[test] fn setting_validation() {
        assert!(validate_setting("resolution","3440").is_ok());
        assert!(validate_setting("resolution","bad").is_err());
        assert!(validate_setting("game_exe","unsafe").is_err());
        assert!(validate_controls(DEFAULT_CONTROLS).is_ok());
        assert!(validate_controls("mouse 2").is_err());
    }
}
