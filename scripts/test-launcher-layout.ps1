# Compile the actual C# launcher with the Windows Framework compiler and test
# UI geometry, settings coverage and navigation. Does not launch the game.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path ([IO.Path]::GetTempPath()) ('nightfox-layout-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($root) | Out-Null
$previousDpi = $env:NIGHTFOX_TEST_DPI
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $root 'LauncherLayoutTests.exe'
    & $csc -nologo -target:exe -platform:x64 -main:NightFox.LauncherLayoutTests "-out:$exe" -r:System.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll (Join-Path $repo 'launcher\Launcher.cs') (Join-Path $repo 'tests\launcher-layout.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Launcher layout tests failed to compile' }
    foreach ($dpi in 96, 120, 144, 192) {
        $env:NIGHTFOX_TEST_DPI = [string]$dpi
        & $exe
        if ($LASTEXITCODE -ne 0) { throw "Launcher layout test failed at $dpi DPI" }
    }
} finally {
    $env:NIGHTFOX_TEST_DPI = $previousDpi
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
