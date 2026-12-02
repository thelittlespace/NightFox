//! Optional MFG Unlocker, with verified direct loading or managed WinMM proxy adoption.
//! Source: https://github.com/trustno1-coder/VIctory-NVIDIA (GPL-3.0).
//! The third-party DLL is never shipped; only an explicit opt-in downloads it.

use std::path::PathBuf;

use anyhow::{Context, Result};
use victory_hle::streamline::Asked;

const FETCH: &str = include_str!("../../../scripts/get-mfg-unlocker.ps1");
const VERSION: &str = "v1.7.2";

pub(crate) fn enabled(name: &str) -> bool {
    std::env::var(name).is_ok_and(|value| value.trim() == "1")
}

fn should_load(opt_in: bool, dlss: bool, framegen: bool, fsr: bool, ordered: bool) -> bool {
    opt_in && dlss && framegen && !fsr && ordered
}

fn directory() -> Result<PathBuf> {
    let home = std::env::var_os("LOCALAPPDATA")
        .filter(|value| !value.is_empty())
        .context("LOCALAPPDATA is not set")?;
    // Separate from VIctory-NVIDIA's own installation, and from other mod versions.
    Ok(PathBuf::from(home).join("NightFox").join("mfg-unlocker").join(VERSION))
}

/// Run the embedded installer, including verification of a previously cached DLL.
/// The temporary directory is unique and removed when this command finishes.
pub(crate) fn get_mfg() -> Result<PathBuf> {
    let dir = directory()?;
    let temp = tempfile::Builder::new().prefix("nightfox-mfg-").tempdir()
        .context("creating temporary directory for the MFG installer")?;
    let script = temp.path().join("get-mfg-unlocker.ps1");
    std::fs::write(&script, FETCH).with_context(|| format!("writing {}", script.display()))?;
    let powershell = PathBuf::from(std::env::var_os("SystemRoot").context("SystemRoot is not set")?)
        .join(r"System32\WindowsPowerShell\v1.0\powershell.exe");
    let status = std::process::Command::new(powershell)
        .args(["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"])
        .arg(&script)
        .arg("-To")
        .arg(&dir)
        .status()
        .context("starting Windows PowerShell for MFG Unlocker")?;
    let dll = dir.join("MFGUnlocker.dll");
    anyhow::ensure!(status.success() && dll.is_file(), "MFG Unlocker could not be verified or installed (PowerShell {status})");
    Ok(dll)
}

/// Load before any device or Streamline is initialized. Do not load for FSR,
/// plain DLSS, or a run without the submission ordering required for DLSS-G.
/// The stand-alone upscaler probe does not need the game's submission thread.
pub(crate) fn load_if_requested(asked: &Asked, probe: bool) -> Result<bool> {
    if !enabled("VICTORY_MFG_UNLOCKER") {
        return Ok(false);
    }
    let ordered = probe || ["VICTORY_THIN", "VICTORY_ASYNC_SUBMIT"].iter().any(|name| {
        std::env::var_os(name).is_some_and(|value| value == "1")
    });
    if !should_load(true, asked.dlss, asked.framegen, asked.fsr_framegen, ordered) {
        println!("MFG Unlocker not loaded: requires DLSS, DLSS Frame Generation (not FSR), and an ordered submission line for gameplay.");
        return Ok(false);
    }
    // A mod cannot replace absent Streamline plugins. Check before downloading
    // or loading any third-party code; do not make a graphics device here.
    for file in ["sl.interposer.dll", "sl.common.dll", "sl.dlss.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll"] {
        anyhow::ensure!(asked.dir.join(file).is_file(), "MFG Unlocker requires {file} in {}", asked.dir.display());
    }
    if enabled("VICTORY_MFG_WINMM_PROXY") {
        let exe = std::env::current_exe().context("locating WinMM proxy engine")?;
        let root = directory()?.parent().and_then(|p| p.parent())
            .context("locating NightFox data directory")?.join("mfg-proxy").join(VERSION);
        let root = root.canonicalize().context("WinMM proxy runtime has not been prepared by the launcher")?;
        let dll = exe.with_file_name("winmm.dll");
        let actual = dll.canonicalize().context("verified local WinMM proxy is missing")?;
        anyhow::ensure!(actual.starts_with(&root), "WinMM proxy must be in the managed NightFox runtime folder");
        // Compare with the verified installer cache as a second integrity check
        // before marking the feature available. Use the ordinary path from
        // current_exe for GetModuleHandleW, not the extended canonical path.
        let cached = directory()?.join("MFGUnlocker.dll");
        anyhow::ensure!(std::fs::read(&actual).context("reading local WinMM proxy")?
            == std::fs::read(&cached).context("reading verified MFG cache")?,
            "Local WinMM proxy differs from the verified MFG cache");
        victory_hle::streamline::adopt_mfg_winmm_proxy(&dll).map_err(anyhow::Error::msg)?;
        println!("MFG Unlocker loaded through WinMM proxy ({}). Backspace opens its menu; use Follow game for launcher multipliers, or choose the multiplier in the mod menu.", actual.display());
        return Ok(true);
    }
    let local_proxy = std::env::current_exe()?.with_file_name("winmm.dll");
    anyhow::ensure!(!local_proxy.is_file(), "Local winmm.dll is present; refusing a second MFG DLL. Use managed WinMM mode or back up the manual proxy while the program is closed.");
    warn_proxy_mods();
    let dll = get_mfg()?;
    victory_hle::streamline::load_mfg_unlocker(&dll).map_err(anyhow::Error::msg)?;
    println!("MFG Unlocker loaded ({}). Not proof of working frame generation; set the mod's MFG mode to Follow game for launcher multipliers. Backspace opens its menu.", dll.display());
    Ok(true)
}

// A manually installed proxy can already have been loaded by Windows.
// Warn without deleting or changing anybody's files.
fn warn_proxy_mods() {
    let Some(here) = std::env::current_exe().ok().and_then(|path| path.parent().map(std::path::Path::to_path_buf)) else { return };
    for name in ["MFGUnlocker.dll", "RTXMFG.dll", "winmm.dll", "version.dll", "dxgi.dll", "d3d12.dll", "dinput8.dll", "winhttp.dll", "xinput1_4.dll"] {
        if here.join(name).is_file() {
            eprintln!("MFG Unlocker: possible manual mod beside nightfox-engine.exe ({name}); use only one MFG installation. Do not delete unrelated game/system DLLs.");
        }
    }
}

pub(crate) fn duplicate_name(path: &std::path::Path) -> bool {
    path.file_name().is_some_and(|name| {
        name.eq_ignore_ascii_case("MFGUnlocker.dll") || name.eq_ignore_ascii_case("RTXMFG.dll")
    })
}

#[cfg(test)]
mod tests {
    use super::{duplicate_name, should_load};
    use std::path::Path;

    #[test]
    fn only_explicit_ordered_dlss_frame_generation_loads_the_mod() {
        for mask in 0..32 {
            let on = |bit| mask & (1 << bit) != 0;
            assert_eq!(should_load(on(0), on(1), on(2), on(3), on(4)), mask == 23);
        }
    }

    #[test]
    fn known_duplicate_names_only() {
        assert!(duplicate_name(Path::new("MFGUnlocker.dll")));
        assert!(duplicate_name(Path::new("rtxmfg.DLL")));
        assert!(!duplicate_name(Path::new("my-mod.dll")));
        assert!(!duplicate_name(Path::new("version.dll")));
    }
}
