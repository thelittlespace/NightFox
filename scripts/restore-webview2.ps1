# Restore the exact WebView2 SDK used by the VIP-Manager-derived desktop UI.
# Never execute NuGet package code. Extract only known filenames, verify each
# DLL against the pinned SHA-256 lock, and retain Microsoft's notice.
param([Parameter(Mandatory=$true)][string]$Out)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$lock = Get-Content -LiteralPath (Join-Path $repo 'launcher\webview2-sdk.json') -Raw | ConvertFrom-Json
$version = [string]$lock.version
$names = @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')
function Get-Digest([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $sha.Dispose() }
    } finally { $stream.Dispose() }
}
function Test-Sdk([string]$Dir) {
    foreach ($name in $names) {
        $file = Join-Path $Dir $name
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { return $false }
        $digest = [string]$lock.sha256.PSObject.Properties[$name].Value
        if ((Get-Digest $file) -ne $digest) { return $false }
    }
    return $true
}
[IO.Directory]::CreateDirectory($Out) | Out-Null
if (Test-Sdk $Out) { Write-Host "WebView2 SDK $version verified."; return }
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$stage = Join-Path $Out ('.restore-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($stage) | Out-Null
try {
    $zipPath = Join-Path $stage 'webview2.nupkg'
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
    $curl = Join-Path ([Environment]::GetFolderPath('System')) 'curl.exe'
    Write-Host "Restoring pinned Microsoft WebView2 SDK $version..."
    if (Test-Path -LiteralPath $curl -PathType Leaf) {
        & $curl --location --fail --silent --show-error --connect-timeout 20 --max-time 180 --proto '=https' --proto-redir '=https' --output $zipPath $url
        if ($LASTEXITCODE -ne 0) { throw 'WebView2 SDK download failed.' }
    } else { Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $zipPath -TimeoutSec 180 }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($name in $names) {
            $paths = if ($name -eq 'WebView2Loader.dll') {
                @("build/native/x64/$name","runtimes/win-x64/native/$name")
            } else {
                @("lib/net462/$name","lib/net48/$name","lib/net45/$name")
            }
            $verified = $false
            foreach ($entryName in $paths) {
                $entries = @($zip.Entries | Where-Object FullName -eq $entryName)
                if ($entries.Count -ne 1 -or $entries[0].Length -gt 32MB) { continue }
                $file = Join-Path $stage $name
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], $file, $true)
                if ((Get-Digest $file) -eq [string]$lock.sha256.PSObject.Properties[$name].Value) { $verified = $true; break }
            }
            if (!$verified) { throw "No matching pinned WebView2 SDK file: $name" }
        }
        foreach ($notice in @('LICENSE.txt','LICENSE','ThirdPartyNotices.txt')) {
            $entries = @($zip.Entries | Where-Object FullName -eq $notice)
            if ($entries.Count -eq 1 -and $entries[0].Length -lt 1MB) {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entries[0], (Join-Path $stage $notice), $false)
            }
        }
    } finally { $zip.Dispose() }
    if (!(Test-Sdk $stage)) { throw 'WebView2 SDK verification failed.' }
    foreach ($name in $names) { Copy-Item -LiteralPath (Join-Path $stage $name) -Destination (Join-Path $Out $name) -Force }
    if (!(Test-Sdk $Out)) { throw 'Installed WebView2 SDK verification failed.' }
    foreach ($notice in @('LICENSE.txt','LICENSE','ThirdPartyNotices.txt')) {
        $file = Join-Path $stage $notice
        if (Test-Path -LiteralPath $file -PathType Leaf) { Copy-Item -LiteralPath $file -Destination (Join-Path $Out ('WebView2-' + $notice + '.txt')) -Force }
    }
    Write-Host "WebView2 SDK $version verified."
} finally { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
