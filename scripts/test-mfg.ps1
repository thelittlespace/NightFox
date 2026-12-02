# Offline tests: real launcher source and real archive-verification functions,
# with synthetic text fixtures only. No NVIDIA or MFG DLL is downloaded or run.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path ([IO.Path]::GetTempPath()) ('foxhound-mfg-test [' + [Guid]::NewGuid().ToString('N') + ']')
[IO.Directory]::CreateDirectory($root) | Out-Null
function Assert-Mfg([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}
function Expect-Failure([scriptblock]$Action, [string]$Expected) {
    $caught = $null
    try { & $Action } catch { $caught = $_ }
    if (-not $caught) { throw "Expected error: $Expected" }
    if ($caught.Exception.Message -notlike "*$Expected*") { throw "Unexpected error: $caught" }
}
function Parse-Script([string]$Path) {
    $tokens = $null
    $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count -ne 0) { throw "PowerShell parse errors in $Path : $errors" }
    return $ast
}
function New-TestZip([string]$Archive, [byte[]]$Bytes, [bool]$Duplicate) {
    $zip = [IO.Compression.ZipFile]::Open($Archive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $names = @('MFGUnlocker.dll', 'LICENSE.txt', '../escape.txt')
        if ($Duplicate) { $names += 'nested/MFGUnlocker.dll' }
        foreach ($name in $names) {
            $entry = $zip.CreateEntry($name)
            $stream = $entry.Open()
            try { $stream.Write($Bytes, 0, $Bytes.Length) } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
}

try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $testExe = Join-Path $root 'MfgLauncherTests.exe'
    & $csc -nologo -target:exe -platform:x64 -main:Foxhound.MfgLauncherTests "-out:$testExe" -r:System.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll (Join-Path $repo 'launcher\Launcher.cs') (Join-Path $repo 'tests\mfg-launcher.cs')
    if ($LASTEXITCODE -ne 0) { throw 'C# launcher tests failed to compile' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'C# launcher tests failed' }

    $ast = Parse-Script (Join-Path $repo 'scripts\get-mfg-unlocker.ps1')
    $null = Parse-Script (Join-Path $repo 'scripts\play-foxhound.ps1')
    # Evaluate only the two function definitions, never the download script body.
    $functions = $ast.FindAll({
        param($node)
        $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
            $node.Name -in @('Test-MfgDigest', 'Install-MfgArchive')
    }, $false)
    Assert-Mfg ($functions.Count -eq 2) 'Installer verification functions not found'
    foreach ($fn in $functions) { . ([scriptblock]::Create($fn.Extent.Text)) }

    # Reproduce the user's Windows PowerShell environment, where this cmdlet
    # is unavailable. Neither production validation nor the test may call it.
    function Get-FileHash { throw 'Regression: Get-FileHash must not be required by the MFG installer' }

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $bytes = [Text.Encoding]::UTF8.GetBytes('synthetic test data; never executable')
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $module = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '') } finally { $sha.Dispose() }
    $wrong = '0' * 64
    $archive = Join-Path $root 'fixture.zip'
    $duplicates = Join-Path $root 'duplicate.zip'
    New-TestZip $archive $bytes $false
    New-TestZip $duplicates $bytes $true
    # Independently compute fixture digests from bytes, not the production
    # streaming verifier. Also check the published SHA-256 of ASCII "abc".
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $package = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($archive))).Replace('-', '')
        $duplicateHash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($duplicates))).Replace('-', '')
    } finally { $sha.Dispose() }
    $known = Join-Path $root 'known [digest].txt'
    [IO.File]::WriteAllBytes($known, [Text.Encoding]::ASCII.GetBytes('abc'))
    $knownHash = 'BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD'
    Assert-Mfg (Test-MfgDigest $known $knownHash) 'Known SHA-256 vector failed'
    Assert-Mfg (Test-MfgDigest $known ($knownHash.ToLowerInvariant())) 'Lowercase digest failed'
    Assert-Mfg (-not (Test-MfgDigest $known $wrong)) 'Incorrect known digest accepted'
    # Exclusive reopen proves the verifier closed its file stream.
    $handle = [IO.File]::Open($known, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    $handle.Dispose()

    $dest = Join-Path $root 'destination [with spaces]'
    [IO.Directory]::CreateDirectory($dest) | Out-Null
    $target = Join-Path $dest 'MFGUnlocker.dll'
    Assert-Mfg (-not (Test-MfgDigest $target $module)) 'Missing DLL must fail verification'
    Assert-Mfg (-not (Test-MfgDigest $dest $module)) 'Directory must fail verification'

    $stage = Join-Path $dest 'wrong-package'
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Expect-Failure { Install-MfgArchive $archive $dest $stage $wrong $module } 'ZIP failed'
    Assert-Mfg (-not [IO.File]::Exists($target)) 'Invalid ZIP published a DLL'

    $stage = Join-Path $dest 'wrong-module'
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Expect-Failure { Install-MfgArchive $archive $dest $stage $package $wrong } 'DLL failed'
    Assert-Mfg (-not [IO.File]::Exists($target)) 'Invalid DLL was published'

    $stage = Join-Path $dest 'duplicate-module'
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Expect-Failure { Install-MfgArchive $duplicates $dest $stage $duplicateHash $module } 'exactly one'
    Assert-Mfg (-not [IO.File]::Exists($target)) 'Ambiguous archive published a DLL'

    $stage = Join-Path $dest 'valid'
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Install-MfgArchive $archive $dest $stage $package $module
    Assert-Mfg (Test-MfgDigest $target $module) 'Valid fixture was not installed'
    Assert-Mfg ([IO.File]::Exists((Join-Path $dest 'LICENSE.txt'))) 'Notice was not preserved'
    Assert-Mfg (-not [IO.File]::Exists((Join-Path $root 'escape.txt'))) 'ZIP path escaped destination'
    Assert-Mfg (-not [IO.File]::Exists((Join-Path $dest 'escape.txt'))) 'Unexpected ZIP entry extracted'

    [IO.File]::WriteAllText($target, 'corrupted cache')
    Assert-Mfg (-not (Test-MfgDigest $target $module)) 'Corrupted cache was accepted'
    $stage = Join-Path $dest 'repair'
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Install-MfgArchive $archive $dest $stage $package $module
    Assert-Mfg (Test-MfgDigest $target $module) 'Corrupt cache was not repaired'
    Write-Host 'MFG installer archive and digest regression tests passed (synthetic data only).'
} finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
