//! Optional MFG Unlocker, following VIctory-NVIDIA's get-mfg and early mod loading.
//! Source: https://github.com/trustno1-coder/VIctory-NVIDIA (GPL-3.0).
//! The third-party DLL is never shipped; only an explicit opt-in downloads it.

use std::path::PathBuf;

use anyhow::{Context, Result};

const FETCH: &str = include_str!("../../../scripts/get-mfg-unlocker.ps1");

pub(crate) fn enabled(name: &str) -> bool {
    std::env::var(name).is_ok_and(|value| value.trim() == "1")
}

fn should_load(opt_in: bool, dlss: bool, framegen: bool, fsr: bool) -> bool {
    opt_in && dlss && framegen && !fsr
}

fn directory() -> Result<PathBuf> {
    let home = std::env::var_os("LOCALAPPDATA")
        .filter(|value| !value.is_empty())
        .context("LOCALAPPDATA is not set")?;
    Ok(PathBuf::from(home).join("victory").join("mfg-unlocker"))
}

/// Run the embedded installer, also checking the cached DLL's SHA-256 on every call.
pub(crate) fn get_mfg() -> Result<PathBuf> {
    let dir = directory()?;
    let script = std::env::temp_dir().join(format!("victory-get-mfg-{}.ps1", std::process::id()));
    std::fs::write(&script, FETCH).with_context(|| format!("writing {}", script.display()))?;
    let status = std::process::Command::new("powershell.exe")
        .args(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"])
        .arg(&script)
        .arg("-To")
        .arg(&dir)
        .status()
        .context("starting Windows PowerShell");
    let _ = std::fs::remove_file(&script);
    let dll = dir.join("MFGUnlocker.dll");
    anyhow::ensure!(status?.success() && dll.is_file(), "MFG Unlocker could not be verified or installed");
    Ok(dll)
}

/// Load before any device or Streamline is initialized, never on a plain DLSS or FSR run.
pub(crate) fn load_if_requested(dlss: bool, framegen: bool) {
    if !should_load(enabled("VICTORY_MFG_UNLOCKER"), dlss, framegen, enabled("VICTORY_FSR_FRAMEGEN")) {
        return;
    }
    let result = get_mfg().and_then(|dll| {
        victory_hle::streamline::load_mfg_unlocker(&dll).map_err(anyhow::Error::msg)?;
        println!("MFG Unlocker loaded ({}). Experimental third-party mod; Backspace opens its menu.", dll.display());
        Ok(())
    });
    if let Err(why) = result {
        eprintln!("MFG Unlocker unavailable: {why:#}. Continuing with native graphics support only.");
    }
}

#[cfg(test)]
mod tests {
    use super::should_load;

    #[test]
    fn only_explicit_dlss_frame_generation_loads_the_mod() {
        assert!(should_load(true, true, true, false));
        assert!(!should_load(false, true, true, false));
        assert!(!should_load(true, false, true, false));
        assert!(!should_load(true, true, false, false));
        assert!(!should_load(true, true, true, true));
    }
}
