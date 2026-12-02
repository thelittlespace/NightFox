// Hardware detection adapted from tshadofr/Leila (GPL-3.0-or-later).
use serde::Serialize;
use windows::Win32::Graphics::Dxgi::{CreateDXGIFactory1, IDXGIFactory1, DXGI_ADAPTER_FLAG_SOFTWARE};
use windows::Win32::System::SystemInformation::{GlobalMemoryStatusEx, MEMORYSTATUSEX};
use winreg::enums::HKEY_LOCAL_MACHINE;
use winreg::RegKey;

#[derive(Clone, Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Gpu {
    pub name: String,
    pub vram_mb: u64,
    pub vendor: String,
}

#[derive(Clone, Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Specs {
    pub cpu: String,
    pub threads: usize,
    pub ram_mb: u64,
    pub gpu: Option<Gpu>,
    pub os: String,
    pub os_build: u32,
}

fn cpu_name() -> String {
    RegKey::predef(HKEY_LOCAL_MACHINE)
        .open_subkey(r"HARDWARE\DESCRIPTION\System\CentralProcessor\0")
        .and_then(|k| k.get_value::<String, _>("ProcessorNameString"))
        .map(|s| s.trim().to_string())
        .unwrap_or_else(|_| "Unknown CPU".into())
}

fn os_info() -> (String, u32) {
    let key = RegKey::predef(HKEY_LOCAL_MACHINE).open_subkey(r"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
    let Ok(key) = key else { return ("Windows".into(), 0) };
    let build: u32 = key.get_value::<String, _>("CurrentBuild").ok().and_then(|b| b.parse().ok()).unwrap_or(0);
    let version: String = key.get_value("DisplayVersion").unwrap_or_default();
    let name = if build >= 22000 { "Windows 11" } else { "Windows 10" };
    (format!("{name} {version} (build {build})").replace("  ", " "), build)
}

fn ram_mb() -> u64 {
    let mut status = MEMORYSTATUSEX { dwLength: std::mem::size_of::<MEMORYSTATUSEX>() as u32, ..Default::default() };
    unsafe { GlobalMemoryStatusEx(&mut status) }.map(|_| status.ullTotalPhys / (1024 * 1024)).unwrap_or(0)
}

fn gpu() -> Option<Gpu> {
    let factory: IDXGIFactory1 = unsafe { CreateDXGIFactory1() }.ok()?;
    let mut best: Option<Gpu> = None;
    for i in 0.. {
        let Ok(adapter) = (unsafe { factory.EnumAdapters1(i) }) else { break };
        let Ok(desc) = (unsafe { adapter.GetDesc1() }) else { continue };
        if desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE.0 as u32 != 0 {
            continue;
        }
        let len = desc.Description.iter().position(|&c| c == 0).unwrap_or(desc.Description.len());
        let name = String::from_utf16_lossy(&desc.Description[..len]).trim().to_string();
        let vendor = match desc.VendorId {
            0x10de => "NVIDIA",
            0x1002 => "AMD",
            0x8086 => "Intel",
            _ => "Other",
        }
        .to_string();
        let gpu = Gpu { name, vram_mb: desc.DedicatedVideoMemory as u64 / (1024 * 1024), vendor };
        if best.as_ref().is_none_or(|b| gpu.vram_mb > b.vram_mb) {
            best = Some(gpu);
        }
    }
    best
}

pub fn specs() -> Specs {
    let (os, os_build) = os_info();
    Specs {
        cpu: cpu_name(),
        threads: std::thread::available_parallelism().map(|n| n.get()).unwrap_or(4),
        ram_mb: ram_mb(),
        gpu: gpu(),
        os,
        os_build,
    }
}


pub fn commit_mb() -> u64 {
    let mut status = MEMORYSTATUSEX { dwLength: std::mem::size_of::<MEMORYSTATUSEX>() as u32, ..Default::default() };
    unsafe { GlobalMemoryStatusEx(&mut status) }.map(|_| status.ullTotalPageFile / (1024 * 1024)).unwrap_or(0)
}
pub fn rtx_series(specs: &Specs) -> u32 {
    specs.gpu.as_ref().filter(|g| g.vendor == "NVIDIA").and_then(|g| {
        let name = g.name.to_uppercase();
        let (_, suffix) = name.split_once("RTX")?;
        suffix.trim_start().chars().take_while(|c| c.is_ascii_digit()).collect::<String>().parse::<u32>().ok()
    }).unwrap_or(0) / 1000
}

/// Windows reports 2=enabled, 1=disabled; absent/default is unknown.
pub fn hags()->Option<bool>{
    let key=RegKey::predef(HKEY_LOCAL_MACHINE).open_subkey(r"SYSTEM\CurrentControlSet\Control\GraphicsDrivers").ok()?;
    match key.get_value::<u32,_>("HwSchMode").ok()?{1=>Some(false),2=>Some(true),_=>None}
}
pub fn available_commit_mb()->u64{
    let mut status=MEMORYSTATUSEX{dwLength:std::mem::size_of::<MEMORYSTATUSEX>() as u32,..Default::default()};
    unsafe{GlobalMemoryStatusEx(&mut status)}.map(|_|status.ullAvailPageFile/(1024*1024)).unwrap_or(0)
}
