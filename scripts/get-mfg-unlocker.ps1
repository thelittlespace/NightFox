# Adapted from trustno1-coder/VIctory-NVIDIA scripts/get-mfg-unlocker.ps1 (GPL-3.0).
# Optional MIT-licensed third-party mod, not NVIDIA support. No system or game DLL is replaced.
# Pinned release v1.7.2: checks both the release ZIP and the DLL against published SHA-256.
param([string]$To = '')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$version = '1.7.2'
$dir = if ($To) { [IO.Path]::GetFullPath($To) } else { Join-Path $env:LOCALAPPDATA "foxhound\mfg-unlocker\v$version" }
$package = 'E002D624E3E7BA5CEDAB7211043C096FE8F555C30FF43500235A0686C7893F22'
$module = 'A9B1C01727FA72763BEF8F604E44EC165CE1C98272DE00719572B766A11CF28F'
$url = "https://github.com/dashdogy/MFG-Unlocker/releases/download/v$version/MFGUnlocker-v$version.zip"

function Test-MfgDigest([string]$Path, [string]$Expected) {
    # Use .NET directly: Windows PowerShell may not have Microsoft.PowerShell.Utility
    # available (for example if its module search path is overridden by the host).
    # Read as a stream rather than allocating the entire DLL or ZIP in memory.
    if (-not [IO.File]::Exists($Path)) { return $false }
    $stream = [IO.File]::OpenRead($Path)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $actual = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '')
            return [string]::Equals($actual, $Expected, [StringComparison]::OrdinalIgnoreCase)
        } finally { $sha.Dispose() }
    } finally { $stream.Dispose() }
}

# Production always passes the pinned release digests above. A separate function
# also permits offline tests with synthetic archives (without loading any DLL).
function Install-MfgArchive([string]$Archive, [string]$Directory, [string]$Stage, [string]$PackageHash, [string]$ModuleHash) {
    if (-not (Test-MfgDigest $Archive $PackageHash)) { throw 'Downloaded ZIP failed the pinned SHA-256 check; not installed.' }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    $dll = Join-Path $Stage 'MFGUnlocker.dll'
    try {
        $entries = @($zip.Entries | Where-Object Name -eq 'MFGUnlocker.dll')
        if ($entries.Count -ne 1) { throw 'Expected exactly one MFGUnlocker.dll in the pinned ZIP.' }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], $dll, $false)
        if (-not (Test-MfgDigest $dll $ModuleHash)) { throw 'Extracted DLL failed the pinned SHA-256 check; not installed.' }
        # Only named entries are extracted to fixed destinations, never ZIP entry paths.
        foreach ($name in 'LICENSE', 'LICENSE.txt', 'NOTICE.md', 'NOTICE.txt', 'README.md', 'README.txt') {
            $doc = $zip.Entries | Where-Object Name -eq $name | Select-Object -First 1
            if ($doc) { [IO.Compression.ZipFileExtensions]::ExtractToFile($doc, (Join-Path $Stage $name), $false) }
        }
    } finally { $zip.Dispose() }

    foreach ($name in 'LICENSE', 'LICENSE.txt', 'NOTICE.md', 'NOTICE.txt', 'README.md', 'README.txt') {
        $doc = Join-Path $Stage $name
        if ([IO.File]::Exists($doc)) { [IO.File]::Copy($doc, (Join-Path $Directory $name), $true) }
    }
    # Publish only the already verified file, on the same volume. A corrupt
    # cached DLL is never loaded; an in-use DLL is not forcibly overwritten.
    $target = Join-Path $Directory 'MFGUnlocker.dll'
    if ([IO.File]::Exists($target)) { [IO.File]::Replace($dll, $target, (Join-Path $Stage 'previous.dll')) }
    else { [IO.File]::Move($dll, $target) }
    if (-not (Test-MfgDigest $target $ModuleHash)) { throw 'Installed DLL failed verification; do not load it.' }
}

# Serialize installations for the same version. The lock is released even on error;
# a terminated PowerShell process also releases its handle. Never delete the lock file.
[IO.Directory]::CreateDirectory($dir) | Out-Null
$lockPath = Join-Path $dir '.install.lock'
$deadline = [DateTime]::UtcNow.AddSeconds(240)
$lock = $null
while (-not $lock) {
    try {
        $lock = [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    } catch [IO.IOException] {
        if ([DateTime]::UtcNow -ge $deadline) { throw 'Timed out waiting for another MFG installation to finish.' }
        Start-Sleep -Milliseconds 250
    }
}
$stage = $null
try {
    $target = Join-Path $dir 'MFGUnlocker.dll'
    if (Test-MfgDigest $target $module) {
        Write-Host "MFG Unlocker $version already verified in $dir"
        return
    }

    Write-Host "Downloading optional MFG Unlocker $version from github.com/dashdogy/MFG-Unlocker (about 5 MB)"
    $stage = Join-Path $dir ('.mfg-' + [Guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    $part = Join-Path $stage "MFGUnlocker-v$version.zip.part"

    # Use the Windows-supplied curl, not an executable found in the game folder/PATH.
    $curl = Join-Path ([Environment]::GetFolderPath('System')) 'curl.exe'
    if (Test-Path -LiteralPath $curl -PathType Leaf) {
        & $curl --location --fail --silent --show-error --connect-timeout 15 --max-time 90 --retry 2 --retry-max-time 120 --proto '=https' --proto-redir '=https' --output $part $url
        if ($LASTEXITCODE -ne 0) { throw "Download failed (curl exit code $LASTEXITCODE): $url" }
    } else {
        Invoke-WebRequest -Uri $url -OutFile $part -UseBasicParsing -TimeoutSec 120
    }
    Install-MfgArchive $part $dir $stage $package $module
    Write-Host "MFG Unlocker $version installed and verified in $dir"
} finally {
    if ($stage -and [IO.Directory]::Exists($stage)) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
    $lock.Dispose()
}
