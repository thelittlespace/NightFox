# Builds the launcher (launcher\Launcher.cs) into target\launcher\NightFox.exe with the C# compiler of the
# .NET Framework 4.8. The desktop build restores the pinned WebView2 SDK;
# -NativeOnly builds the old recovery UI without downloading the SDK.
#   .\scripts\build-launcher.ps1
#   .\scripts\build-launcher.ps1 -Package     also builds nightfox-engine.exe (profile dist: one optimized unit, x86-64-v3; without this PC's paths in it)
#                                             and puts both, a README.txt and the licence into
#                                             target\nightfox-windows-x64 and its .zip
param([switch]$Package, [switch]$NativeOnly, [switch]$UpdateLauncher)
if ($Package -and $UpdateLauncher) { throw 'Choose -Package or -UpdateLauncher, not both.' }
if ($NativeOnly -and $UpdateLauncher) { throw '-UpdateLauncher requires the desktop build.' }
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "No $csc (the .NET Framework 4 compiler)." }
$out = Join-Path $repo 'target\launcher'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out 'NightFox.exe'
$brand = Join-Path $repo 'branding'
$icon = Join-Path $brand 'favicon.ico'
$logo = Join-Path $brand 'icon.png'
$wordmark = Join-Path $brand 'nightfox.png'
$compilerArgs = @('-nologo','-target:winexe','-platform:x64','-optimize+',"-out:$exe","-win32icon:$icon",
    "-resource:$logo,NightFox.Icon","-resource:$wordmark,NightFox.Logo","-resource:$icon,NightFox.Favicon",
    '-r:System.dll','-r:System.Drawing.dll','-r:System.Windows.Forms.dll',(Join-Path $repo 'launcher\Launcher.cs'))
$webNames = @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')
$web = Join-Path $repo 'target\webview2-sdk'
if (!$NativeOnly) {
    & (Join-Path $PSScriptRoot 'restore-webview2.ps1') -Out $web
    $compilerArgs += @('-define:NIGHTFOX_WEBVIEW','-r:System.Web.Extensions.dll',
        "-r:$(Join-Path $web $webNames[0])","-r:$(Join-Path $web $webNames[1])",
        (Join-Path $repo 'launcher\ModernLauncher.cs'))
    foreach ($name in @('index.html','nebula.css','nightfox.css','icons.js','render-state.js','app.js')) {
        $asset = Join-Path (Join-Path $repo 'launcher\ui') $name
        $compilerArgs += "-resource:$asset,NightFox.Web.$name"
    }
}
& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'the launcher did not compile' }
if (!$NativeOnly) {
    foreach ($name in $webNames) { Copy-Item -LiteralPath (Join-Path $web $name) -Destination $out -Force }
    Copy-Item -LiteralPath (Join-Path $repo 'launcher\NightFox.exe.config') -Destination $out -Force
}
"built $exe"
if ($UpdateLauncher) {
    $dir = Join-Path $repo 'target\nightfox-windows-x64'
    if (!(Test-Path -LiteralPath (Join-Path $dir 'nightfox-engine.exe') -PathType Leaf)) {
        throw 'No existing NightFox package. Run -Package first.'
    }
    # The current desktop can be refreshed without rebuilding Rust. Close the
    # running launcher first; the existing engine and ZIP are not modified.
    $packageExe = Join-Path $dir 'NightFox.exe'
    if (Test-Path -LiteralPath $packageExe -PathType Leaf) {
        try {
            $check = [IO.File]::Open($packageExe, 'Open', 'ReadWrite', 'None')
            $check.Dispose()
        } catch { throw 'Close the packaged NightFox launcher before updating it.' }
    }
    foreach ($name in $webNames) { Copy-Item -LiteralPath (Join-Path $out $name) -Destination $dir -Force }
    Copy-Item -LiteralPath (Join-Path $out 'NightFox.exe.config') -Destination $dir -Force
    Get-ChildItem -LiteralPath $web -Filter 'WebView2-*.txt' | Copy-Item -Destination $dir -Force
    Copy-Item -LiteralPath $exe -Destination $packageExe -Force
    Copy-Item (Join-Path $repo 'launcher\README.txt') $dir -Force
    Write-Host "Updated desktop launcher in $dir. Engine and ZIP unchanged."
}
if ($Package) {
    # The layer, built here so that no path of this PC is left in the program (the compiler writes source paths
    # into it for its error messages): into a target folder of its own, so the usual one keeps its build.
    $env:RUSTFLAGS = "--remap-path-prefix=$($env:USERPROFILE)=~ --remap-path-prefix=$repo=. -C target-cpu=x86-64-v3"
    Push-Location $repo
    # (cargo writes its progress to the error stream: that must not end this script)
    $ErrorActionPreference = 'Continue'
    try { & cargo build --profile dist --locked -p nightfox-engine --target-dir (Join-Path $repo 'target\dist'); $built = $LASTEXITCODE }
    finally { Pop-Location; Remove-Item Env:RUSTFLAGS; $ErrorActionPreference = 'Stop' }
    if ($built -ne 0) { throw 'the layer did not build' }
    $victory = Join-Path $repo 'target\dist\dist\nightfox-engine.exe'
    $dir = Join-Path $repo 'target\nightfox-windows-x64'
    Remove-Item -Recurse -Force $dir -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force $dir | Out-Null
    Copy-Item $exe, $victory $dir
    if (!$NativeOnly) {
        foreach ($name in $webNames) { Copy-Item -LiteralPath (Join-Path $out $name) -Destination $dir }
        Copy-Item -LiteralPath (Join-Path $out 'NightFox.exe.config') -Destination $dir
        Get-ChildItem -LiteralPath $web -Filter 'WebView2-*.txt' | Copy-Item -Destination $dir
    }
    Copy-Item (Join-Path $repo 'launcher\VIP-ORIGIN.md') $dir
    Copy-Item (Join-Path $repo 'launcher\README.txt') $dir
    Copy-Item (Join-Path $repo 'LICENSE') $dir
    Copy-Item (Join-Path $repo 'THIRD_PARTY_NOTICES.md') $dir
    Copy-Item -Recurse $brand (Join-Path $dir 'branding')
    # Windows-10-Patch: the Agility SDK runtime beside nightfox-engine.exe (see apps\victory\src\agility.rs)
    $agility = Join-Path $repo 'agility\D3D12'
    if (Test-Path $agility) { Copy-Item -Recurse $agility $dir }
    $zip = "$dir.zip"
    Remove-Item $zip -ErrorAction SilentlyContinue
    Compress-Archive -Path (Join-Path $dir '*') -DestinationPath $zip
    # Avoid the unavailable Get-FileHash cmdlet on some Windows installations.
    Get-ChildItem $dir, $zip | Where-Object { -not $_.PSIsContainer } | ForEach-Object {
        $stream = [IO.File]::OpenRead($_.FullName)
        try {
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
            finally { $sha.Dispose() }
        } finally { $stream.Dispose() }
        '{0,12:N0}  {1}  {2}' -f $_.Length, $hash, $_.Name
    }
}
