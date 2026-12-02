# Output-only helpers. No user settings, saves, or cache files are modified.
function Find-NightFoxEngine {
    param([Parameter(Mandatory)][string]$Directory)
    foreach ($name in @('nightfox-engine.exe', 'victory.exe')) {
        $path = Join-Path $Directory $name
        if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    }
    return $null
}

# Replace just the launcher, keeping the previous executable as a sibling
# backup. The installed engine, optional SDKs, configuration and ZIP stay put.
function Publish-NightFoxLauncher {
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination
    )
    if (!(Test-Path -LiteralPath $Source -PathType Leaf)) { throw "Launcher build missing: $Source" }
    $parent = Split-Path -Parent $Destination
    [IO.Directory]::CreateDirectory($parent) | Out-Null
    $suffix = [Guid]::NewGuid().ToString('N')
    $temp = Join-Path $parent ('.nightfox-launcher-' + $suffix + '.tmp')
    $backup = $Destination + '.backup-' + $suffix
    try {
        [IO.File]::Copy($Source, $temp, $false)
        if ([IO.File]::Exists($Destination)) {
            # Detect a launcher that is currently in use before replacement.
            $check = [IO.File]::Open($Destination, 'Open', 'ReadWrite', 'None')
            $check.Dispose()
            [IO.File]::Replace($temp, $Destination, $backup)
            Write-Host "Previous launcher preserved: $backup"
        } else {
            [IO.File]::Move($temp, $Destination)
        }
    } catch {
        throw "Cannot update launcher. Close NightFox and retry. $($_.Exception.Message)"
    } finally {
        if ([IO.File]::Exists($temp)) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
    }
}

# The compiled engine is not changed: the package uses the original NightFox
# filename. Both filenames are understood by the manager.
function Copy-NightFoxEngine {
    param([Parameter(Mandatory)][string]$Engine,[Parameter(Mandatory)][string]$Destination)
    if (!(Test-Path -LiteralPath $Engine -PathType Leaf)) { throw "Engine missing: $Engine" }
    [IO.Directory]::CreateDirectory($Destination) | Out-Null
    Copy-Item -LiteralPath $Engine -Destination (Join-Path $Destination 'nightfox-engine.exe') -Force
    $sourceDir = Split-Path -Parent $Engine
    foreach ($name in @('D3D12','fidelityfx')) {
        $source = Join-Path $sourceDir $name
        if (Test-Path -LiteralPath $source -PathType Container) {
            Copy-Item -LiteralPath $source -Destination $Destination -Recurse -Force
        }
    }
    foreach ($name in @('nightfox-engine-diag.exe','victory-diag.exe')) {
        $source = Join-Path $sourceDir $name
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $Destination 'nightfox-engine-diag.exe') -Force
            break
        }
    }
}
