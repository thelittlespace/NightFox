# NightFox: the original build/start interface now builds the Tauri manager.
#   .\scripts\build-launcher.ps1
#   .\scripts\build-launcher.ps1 -Package
#   .\scripts\build-launcher.ps1 -UpdateLauncher
# -NativeOnly / -Legacy: explicit recovery using the previous C# build.
# -Engine: reuse a compatible local engine instead of compiling Rust for -Package.
param(
    [switch]$Package,
    [switch]$UpdateLauncher,
    [Alias('Legacy')][switch]$NativeOnly,
    [string]$Engine = ''
)
$ErrorActionPreference = 'Stop'
if ($Package -and $UpdateLauncher) { throw 'Choose -Package or -UpdateLauncher, not both.' }
if ($NativeOnly -and ($UpdateLauncher -or $Engine)) { throw 'Native recovery does not support -UpdateLauncher or -Engine.' }
if ($Engine -and !$Package) { throw '-Engine requires -Package.' }
if ($NativeOnly) {
    & (Join-Path $PSScriptRoot 'build-legacy-launcher.ps1') -Package:$Package
    return
}
$repo = Split-Path $PSScriptRoot -Parent
$manager = Join-Path $repo 'launcher\manager'
$out = Join-Path $repo 'target\launcher'
$dir = Join-Path $repo 'target\nightfox-windows-x64'
$zip = "$dir.zip"
. (Join-Path $PSScriptRoot 'package-transaction.ps1')
. (Join-Path $PSScriptRoot 'launcher-output.ps1')
if ($UpdateLauncher -and !(Find-NightFoxEngine -Directory $dir)) {
    throw 'No existing NightFox package with nightfox-engine.exe or victory.exe. Run -Package first.'
}
if ($Engine) { $Engine = (Resolve-Path -LiteralPath $Engine).Path }
if (!(Get-Command node.exe -ErrorAction SilentlyContinue) -or !(Get-Command npm.cmd -ErrorAction SilentlyContinue)) {
    throw 'Node.js 22+ (LTS) and npm are required for NightFox. Install with: winget install OpenJS.NodeJS.LTS'
}
if (!(Get-Command cargo.exe -ErrorAction SilentlyContinue)) { throw 'Rust/Cargo is required. Install Rustup and the MSVC C++ build tools.' }
$nodeVersion = (& node.exe --version)
if ($LASTEXITCODE -ne 0) { throw 'Could not determine Node.js version.' }
if ($nodeVersion -match '^v(\d+)\.') { $nodeMajor = [int]$Matches[1] } else { throw 'Could not determine Node.js version.' }
if ($LASTEXITCODE -ne 0 -or $nodeMajor -lt 22) { throw 'NightFox requires Node.js 22 or newer.' }
# Fix the output location even when CARGO_TARGET_DIR is set by the developer.
$managerTarget = Join-Path $manager 'src-tauri\target'
$previousTarget = $env:CARGO_TARGET_DIR
Push-Location $manager
try {
    $env:CARGO_TARGET_DIR = $managerTarget
    $ErrorActionPreference = 'Continue'
    & npm.cmd ci
    if ($LASTEXITCODE -ne 0) { throw 'NightFox frontend dependency installation failed.' }
    # Tauri CLI reads the standalone Cargo.lock before Cargo compiles. Resolve
    # the manifest first to repair locks produced by older unpinned manifests.
    & cargo.exe metadata --format-version 1 --manifest-path src-tauri/Cargo.toml --filter-platform x86_64-pc-windows-msvc | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not resolve matching Tauri Rust dependencies.' }
    & npm.cmd run release
    if ($LASTEXITCODE -ne 0) { throw 'NightFox launcher build failed.' }
} finally {
    $env:CARGO_TARGET_DIR = $previousTarget
    $ErrorActionPreference = 'Stop'
    Pop-Location
}
$compiled = Join-Path $managerTarget 'release\nightfox.exe'
$exe = Join-Path $out 'NightFox.exe'
Publish-NightFoxLauncher -Source $compiled -Destination $exe
Write-Host "Built $exe"

if ($UpdateLauncher) {
    # Never rebuild, replace or rename the installed engine or rewrite the ZIP.
    $packageExe = Join-Path $dir 'NightFox.exe'
    Publish-NightFoxLauncher -Source $compiled -Destination $packageExe
    Write-Host "Updated $packageExe. Engine, SDKs and ZIP unchanged."
    return
}

if (!$Package) {
    # Match the historical launcher-only command. If no engine sits beside it,
    # reuse a compatible engine from an already-built package or local build.
    if (!(Find-NightFoxEngine -Directory $out)) {
        $existing = Find-NightFoxEngine -Directory $dir
        if (!$existing) {
            foreach ($folder in @('target\dist\dist','target\dist','target\release')) {
                $existing = Find-NightFoxEngine -Directory (Join-Path $repo $folder)
                if ($existing) { break }
            }
        }
        if ($existing) { Copy-NightFoxEngine -Engine $existing -Destination $out }
        else { Write-Host 'Launcher-only build: run -Package to build the engine as well.' }
    }
    return
}

if (!$Engine) {
    $engineTarget = Join-Path $repo 'target\dist'
    $previousRustFlags = $env:RUSTFLAGS
    Push-Location $repo
    try {
        $env:RUSTFLAGS = "--remap-path-prefix=$($env:USERPROFILE)=~ --remap-path-prefix=$repo=. -C target-cpu=x86-64-v3"
        $ErrorActionPreference = 'Continue'
        & cargo.exe build --profile dist --locked -p victory --target-dir $engineTarget
        $built = $LASTEXITCODE
    } finally {
        $env:RUSTFLAGS = $previousRustFlags
        $ErrorActionPreference = 'Stop'
        Pop-Location
    }
    if ($built -ne 0) { throw 'The Victory engine did not build.' }
    $Engine = Join-Path $engineTarget 'dist\victory.exe'
}
$stage = $dir + '.stage-' + [Guid]::NewGuid().ToString('N')
$stageZip = "$stage.zip"
[IO.Directory]::CreateDirectory($stage) | Out-Null
try {
    Copy-Item -LiteralPath $compiled -Destination (Join-Path $stage 'NightFox.exe')
    Copy-NightFoxEngine -Engine $Engine -Destination $stage
    $agility = Join-Path $repo 'agility\D3D12'
    if ((Test-Path -LiteralPath $agility -PathType Container) -and !(Test-Path -LiteralPath (Join-Path $stage 'D3D12'))) {
        Copy-Item -LiteralPath $agility -Destination $stage -Recurse
    }
    Copy-Item -LiteralPath (Join-Path $manager 'README.md') -Destination (Join-Path $stage 'README.md')
    Copy-Item -LiteralPath (Join-Path $manager 'DESIGN.md') -Destination (Join-Path $stage 'DESIGN.md')
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE'), (Join-Path $repo 'THIRD_PARTY_NOTICES.md') -Destination $stage
    foreach ($required in @('NightFox.exe','nightfox-engine.exe','LICENSE','README.md')) {
        $path = Join-Path $stage $required
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -le 0) { throw "Missing or empty package file: $required" }
    }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $stageZip
    if ((Get-Item -LiteralPath $stageZip).Length -le 0) { throw 'Empty ZIP package.' }
    Publish-NightFoxPackage -StagedDirectory $stage -StagedZip $stageZip -Directory $dir -Zip $zip
} finally {
    if ([IO.Directory]::Exists($stage)) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
    if ([IO.File]::Exists($stageZip)) { Remove-Item -LiteralPath $stageZip -Force -ErrorAction SilentlyContinue }
}
Write-Host "Package: $dir"
Write-Host "Archive: $zip"
Write-Host "Start: .\target\nightfox-windows-x64\NightFox.exe"
