# Offline pixel regression for the real embedded NightFox artwork.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path ([IO.Path]::GetTempPath()) ('nightfox-logo-test-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($dir) | Out-Null
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $dir 'LogoMotionTests.exe'
    & $csc -nologo -target:exe -platform:x64 "-out:$exe" -r:System.dll -r:System.Drawing.dll (Join-Path $repo 'launcher\LogoMotion.cs') (Join-Path $repo 'tests\logo-motion.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Logo motion test did not compile' }
    & $exe (Join-Path $repo 'branding\startup.png')
    if ($LASTEXITCODE -ne 0) { throw 'Logo motion pixel test failed' }
} finally { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
