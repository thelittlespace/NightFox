# Windows-only offline test; no user data, game, SDK or GPU is touched.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path ([IO.Path]::GetTempPath()) ('nightfox-cleaner-build-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($root) | Out-Null
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $root 'StorageCleanerTests.exe'
    & $csc -nologo -target:exe -platform:x64 "-out:$exe" -r:System.dll -r:System.Core.dll (Join-Path $repo 'launcher\StorageCleaner.cs') (Join-Path $repo 'tests\storage-cleaner.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Storage cleaner tests failed to compile' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Storage cleaner tests failed' }
} finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
