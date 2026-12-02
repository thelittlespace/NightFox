//! Manager-side MFG verification and isolated runtime preparation.
//! Based on the existing NightFox VIP branch; no mod DLL is shipped.
use crate::{config::{self, Config, err, get},system::Specs,launch};
use sha2::{Sha256,Digest};
use std::{collections::BTreeMap,fs::{self,File},io::Read,os::windows::fs::MetadataExt,path::{Path,PathBuf},sync::{Mutex,OnceLock},time::SystemTime};
use serde::Serialize;

const VERSION:&str="v1.7.2";
const DLL_SHA256:&str="a9b1c01727fa72763bef8f604e44ec165ce1c98272de00719572b766a11cf28f";
pub fn cache()->PathBuf{config::local().join("NightFox").join("mfg-unlocker").join(VERSION).join("MFGUnlocker.dll")}
fn managed_root()->PathBuf{config::local().join("NightFox").join("mfg-proxy").join(VERSION)}
fn reject_link(p:&Path)->Result<(),String>{
    match fs::symlink_metadata(p){
        Ok(m) if m.file_attributes()&0x400!=0=>Err(format!("Refusing linked MFG path: {}",p.display())),
        Ok(_)=>Ok(()),
        Err(e) if e.kind()==std::io::ErrorKind::NotFound=>Ok(()),
        Err(e)=>Err(err(e)),
    }
}
fn checked_root()->Result<PathBuf,String>{
    let home=config::local().join("NightFox");let parent=home.join("mfg-proxy");let root=managed_root();
    for p in [&home,&parent,&root]{reject_link(p)?;fs::create_dir_all(p).map_err(err)?;reject_link(p)?;}
    Ok(root)
}
fn sha256(p:&Path)->Result<String,String>{
    let mut f=File::open(p).map_err(err)?;let mut h=Sha256::new();let mut buf=[0u8;65536];
    loop{let n=f.read(&mut buf).map_err(err)?;if n==0{break;}h.update(&buf[..n]);}
    Ok(format!("{:x}",h.finalize()))
}
pub fn verify()->Result<(),String>{
    let path=cache();
    for p in path.ancestors().take(4){reject_link(p)?;}
    if !path.is_file(){return Err("MFG Unlocker is not installed. Use Verify / Install in Graphics first.".into());}
    let len=fs::metadata(&path).map_err(err)?.len();
    if len==0||len>128*1024*1024{return Err("Unexpected MFG DLL size. Verify / Install to repair the cache.".into());}
    if sha256(&path)?!=DLL_SHA256{return Err("Cached MFG Unlocker failed SHA-256. Use Verify / Install to repair it.".into());}
    Ok(())
}
pub fn cache_present()->bool{cache().is_file()}
type CachedDigest=(u64,SystemTime,&'static str);
static CACHE_STATUS:OnceLock<Mutex<Option<CachedDigest>>>=OnceLock::new();
/// UI evidence only: rehash after a size/time change, not on each poll.
/// Every actual install and launch still calls verify() with a fresh digest.
pub fn cache_status()->&'static str{
    if check_cache_location().is_err(){return "invalid";}
    let path=cache();
    let meta=match fs::metadata(&path){
        Ok(m) if m.is_file()=>m,
        Ok(_)=>return "invalid",
        Err(e) if e.kind()==std::io::ErrorKind::NotFound=>{
            if let Some(slot)=CACHE_STATUS.get(){*slot.lock().unwrap_or_else(|e|e.into_inner())=None;}
            return "missing";
        },
        Err(_)=>return "invalid",
    };
    let len=meta.len();let Ok(time)=meta.modified()else{return "invalid"};
    let mut slot=CACHE_STATUS.get_or_init(||Mutex::new(None)).lock().unwrap_or_else(|e|e.into_inner());
    if let Some((old_len,old_time,status))=*slot{
        if len==old_len&&time==old_time{return status;}
    }
    let status=if verify().is_ok(){"verified"}else{"invalid"};
    *slot=Some((len,time,status));status
}
pub fn check_cache_location()->Result<(),String>{for p in cache().ancestors().take(4){reject_link(p)?;}Ok(())}
fn copy_checked(src:&Path,dst:&Path)->Result<(),String>{
    reject_link(src)?;reject_link(dst)?;
    if dst.exists(){return Err(format!("Unexpected existing runtime file: {}",dst.display()));}
    let expected=sha256(src)?;
    fs::copy(src,dst).map_err(err)?;
    if sha256(dst)?!=expected{return Err(format!("Runtime copy failed verification: {}",dst.display()));}
    Ok(())
}
pub struct Session {
    pub engine:PathBuf,
    pub env:BTreeMap<String,String>,
    _temp:tempfile::TempDir,
}
impl Session {
    // Preserve only small mod logs/status from our unique, isolated runtime.
    // The temp directory is removed only after the engine process has exited.
    pub fn collect_logs(&self){
        let dir=self._temp.path();
        let log_root=config::logs();
        let Some(id)=dir.file_name() else{return};
        let target=log_root.join("mfg-sessions").join(id);
        if let Ok(entries)=fs::read_dir(dir){
            for e in entries.flatten(){
                let name=e.file_name();let text=name.to_string_lossy().to_ascii_lowercase();
                if (text.starts_with("rtxmfg")&&text.ends_with(".log"))||text=="nightfox-mfg-status.json"{
                    if e.metadata().is_ok_and(|m|m.is_file()&&m.len()<=8*1024*1024)&&reject_link(&e.path()).is_ok(){
                        let _=fs::create_dir_all(&target);let _=fs::copy(e.path(),target.join(name));
                    }
                }
            }
        }
    }
}
pub fn prepare(c:&Config,specs:&Specs,engine:&Path,env:&BTreeMap<String,String>)->Result<Session,String>{
    if !config::needs_mfg(c,specs){return Err("MFG is not selected for this launch profile.".into());}
    verify()?;
    // Never use an existing manually installed proxy or load a second copy.
    if engine.with_file_name("winmm.dll").is_file()||engine.with_file_name("MFGUnlocker.dll").is_file()||engine.with_file_name("RTXMFG.dll").is_file(){
        return Err("A manual MFG DLL is present beside the engine. Close the game and move it to a backup before using managed MFG.".into());
    }
    let root=checked_root()?;
    let temp=tempfile::Builder::new().prefix("session-").tempdir_in(&root).map_err(err)?;
    let dir=temp.path();
    let mut env=env.clone();
    env.remove("VICTORY_MFG_WINMM_PROXY");
    let proxy=get(c,"mfg_loader")=="winmm";
    let engine=if proxy{
        let name=engine.file_name().ok_or("Missing engine filename")?;
        let copy=dir.join(name);copy_checked(engine,&copy)?;
        let dll=dir.join("winmm.dll");copy_checked(&cache(),&dll)?;
        if sha256(&dll)?!=DLL_SHA256{return Err("Local proxy failed pinned MFG digest verification.".into());}
        let sdk=engine.parent().ok_or("Missing engine directory")?.join("D3D12");
        if sdk.is_dir(){
            reject_link(&sdk)?;
            let target=dir.join("D3D12");fs::create_dir(&target).map_err(err)?;
            for name in ["D3D12Core.dll","d3d12SDKLayers.dll"]{
                let src=sdk.join(name);if src.is_file(){copy_checked(&src,&target.join(name))?;}
            }
        }
        // The isolated runtime has no unrelated INI settings. The optional,
        // documented Game FG compatibility toggle is off unless explicitly set.
        config::atomic_write(&dir.join("RTX40MFG-UI.ini"),&format!("[Compatibility]\r\nGpuNameOverride={}\r\n",if get(c,"mfg_game_unlock")=="1"{1}else{0}))?;
        env.insert("VICTORY_MFG_WINMM_PROXY".into(),"1".into());
        copy
    }else{engine.to_owned()};
    let multiplier=config::multiplier(get(c,"framegen"));
    if !(2..=6).contains(&multiplier){return Err("Invalid MFG multiplier.".into());}
    let control=dir.join("nightfox-mfg-control.json");
    // Match the pinned mod's documented Follow game schema. Do not change
    // the user's ordinary mod config. The optional proxy compatibility flag
    // changes only the game-facing description, not the physical hardware.
    let json=format!(r#"{{"followGame":true,"mode":"follow","multiplier":{multiplier},"xemfgStandalone":0,"generatedOnlyDebug":false}}"#);
    config::atomic_write(&control,&json)?;
    env.insert("RTX_MFG_CONFIG_PATH".into(),control.to_string_lossy().into());
    env.insert("RTX_MFG_STATUS_PATH".into(),dir.join("nightfox-mfg-status.json").to_string_lossy().into());
    Ok(Session{engine,env,_temp:temp})
}
#[derive(Clone)]
pub struct Report{pub key:String,pub passed:bool,pub message:String}
#[derive(Serialize)]
#[serde(rename_all="camelCase")]
pub struct ProbeView{pub status:&'static str,pub message:String}
pub fn fingerprint(c:&Config,specs:&Specs,here:&Path)->Result<String,String>{
    let engine=launch::engine_path(here,get(c,"build")=="diag");
    let sdk=config::streamline_dir(c).ok_or("Streamline SDK is not configured.")?;
    let mut h=Sha256::new();
    h.update(format!("{:?}",specs.gpu).as_bytes());h.update(format!("{:?}",crate::system::hags()).as_bytes());
    for (k,v) in c{h.update(k.as_bytes());h.update([0]);h.update(v.as_bytes());h.update([0]);}
    let mut paths=vec![engine,cache()];
    paths.extend(config::DLSS_FILES.iter().chain(config::FG_FILES).map(|name|sdk.join(name)));
    for p in paths{
        let m=fs::metadata(&p).map_err(err)?;
        h.update(p.to_string_lossy().as_bytes());h.update([0]);h.update(m.len().to_le_bytes());
        h.update(format!("{:?}",m.modified().map_err(err)?).as_bytes());
    }
    Ok(format!("{:x}",h.finalize()))
}
pub fn report_view(report:Option<&Report>,c:&Config,specs:&Specs,here:&Path)->ProbeView{
    match report{
        None=>ProbeView{status:"not-tested",message:"No strict GPU test in this session.".into()},
        Some(r) if fingerprint(c,specs,here).ok().as_ref()!=Some(&r.key)=>ProbeView{status:"stale",message:"The profile, SDK or engine changed. Run the GPU test again.".into()},
        Some(r)=>ProbeView{status:if r.passed{"passed"}else{"failed"},message:r.message.clone()}
    }
}
#[cfg(test)]
mod tests{
    use super::*;
    #[test]fn known_digest_and_copied_fixture(){
        let d=tempfile::tempdir().unwrap();
        let source=d.path().join("fixture.txt");fs::write(&source,b"abc").unwrap();
        assert_eq!(sha256(&source).unwrap(),"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        let target=d.path().join("copy.txt");copy_checked(&source,&target).unwrap();
        assert!(copy_checked(&source,&target).is_err());
    }
}
