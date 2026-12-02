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
. (Join-Path $PSScriptRoot 'package-transaction.ps1')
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
    $startupIcon = Join-Path $brand 'startup.png'
    $compilerArgs += @('-define:NIGHTFOX_WEBVIEW','-r:System.Web.Extensions.dll',"-resource:$startupIcon,NightFox.StartupIcon",
        "-r:$(Join-Path $web $webNames[0])","-r:$(Join-Path $web $webNames[1])",
        (Join-Path $repo 'launcher\ModernLauncher.cs'), (Join-Path $repo 'launcher\LogoMotion.cs'), (Join-Path $repo 'launcher\StorageCleaner.cs'))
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
    $previousRustFlags = $env:RUSTFLAGS
    $env:RUSTFLAGS = "--remap-path-prefix=$($env:USERPROFILE)=~ --remap-path-prefix=$repo=. -C target-cpu=x86-64-v3"
    Push-Location $repo
    # (cargo writes its progress to the error stream: that must not end this script)
    $ErrorActionPreference = 'Continue'
    try { & cargo build --profile dist --locked -p nightfox-engine --target-dir (Join-Path $repo 'target\dist'); $built = $LASTEXITCODE }
    finally { Pop-Location; $env:RUSTFLAGS = $previousRustFlags; $ErrorActionPreference = 'Stop' }
    if ($built -ne 0) { throw 'the layer did not build' }
    $victory = Join-Path $repo 'target\dist\dist\nightfox-engine.exe'
    $dir = Join-Path $repo 'target\nightfox-windows-x64'
    $zip = "$dir.zip"
    $stage = $dir + '.stage-' + [Guid]::NewGuid().ToString('N')
    $stageZip = "$stage.zip"
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    try {
        Copy-Item $exe, $victory $stage
        if (!$NativeOnly) {
            foreach ($name in $webNames) { Copy-Item -LiteralPath (Join-Path $out $name) -Destination $stage }
            Copy-Item -LiteralPath (Join-Path $out 'NightFox.exe.config') -Destination $stage
            Get-ChildItem -LiteralPath $web -Filter 'WebView2-*.txt' | Copy-Item -Destination $stage
        }
        Copy-Item (Join-Path $repo 'launcher\VIP-ORIGIN.md') $stage
        Copy-Item (Join-Path $repo 'launcher\README.txt') $stage
        Copy-Item (Join-Path $repo 'LICENSE') $stage
        Copy-Item (Join-Path $repo 'THIRD_PARTY_NOTICES.md') $stage
        Copy-Item -Recurse $brand (Join-Path $stage 'branding')
        # Only the repository's configured Agility SDK is included in a clean
        # release. Manually installed SDKs/configs remain in the old backup.
        $agility = Join-Path $repo 'agility\D3D12'
        if (Test-Path $agility) { Copy-Item -Recurse $agility $stage }
        foreach ($required in @('NightFox.exe','nightfox-engine.exe','LICENSE','README.txt')) {
            if (![IO.File]::Exists((Join-Path $stage $required))) { throw "Missing package file: $required" }
        }
        if (!$NativeOnly) {
            foreach ($required in ($webNames + @('NightFox.exe.config'))) {
                if (![IO.File]::Exists((Join-Path $stage $required))) { throw "Missing desktop package file: $required" }
            }
        }
        Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $stageZip
        if ((Get-Item -LiteralPath $stageZip).Length -le 0) { throw 'Empty ZIP package.' }
        Publish-NightFoxPackage -StagedDirectory $stage -StagedZip $stageZip -Directory $dir -Zip $zip
    } finally {
        # Delete only the uniquely named scratch paths from this invocation.
        # The previous package and its backup are never touched here.
        if ([IO.Directory]::Exists($stage)) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
        if ([IO.File]::Exists($stageZip)) { Remove-Item -LiteralPath $stageZip -Force -ErrorAction SilentlyContinue }
    }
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
