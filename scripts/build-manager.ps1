# Build the new manager separately; the original launcher is unchanged.
param([string]$Engine = "")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$manager = Join-Path $root 'launcher\manager'
if (-not $Engine) {
    Push-Location $root
    try { cargo build --profile dist --locked -p victory; if ($LASTEXITCODE -ne 0) { throw 'Victory build failed' } }
    finally { Pop-Location }
    $Engine = Join-Path $root 'target\dist\victory.exe'
}
$Engine = (Resolve-Path $Engine).Path
Push-Location $manager
try {
    & npm.cmd ci
    if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' }
    & cargo.exe metadata --format-version 1 --manifest-path src-tauri/Cargo.toml --filter-platform x86_64-pc-windows-msvc | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not resolve matching Tauri Rust dependencies.' }
    & npm.cmd run release
    if ($LASTEXITCODE -ne 0) { throw 'Tauri build failed' }
} finally { Pop-Location }
$out = Join-Path $root 'target\nightfox-manager'
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item (Join-Path $manager 'src-tauri\target\release\nightfox.exe') (Join-Path $out 'NightFox.exe') -Force
Copy-Item $Engine (Join-Path $out 'victory.exe') -Force
$engineDir = Split-Path $Engine -Parent
foreach ($name in @('D3D12','fidelityfx','victory-diag.exe')) {
    $source = Join-Path $engineDir $name
    if (Test-Path $source) { Copy-Item $source $out -Recurse -Force }
}
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD_PARTY_NOTICES.md') $out -Force
Copy-Item (Join-Path $manager 'README.md') $out -Force
Write-Host "Built $out"
