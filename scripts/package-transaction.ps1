# Publish a fully staged NightFox package. Existing user files and the previous
# ZIP are retained in a timestamped sibling backup, never recursively deleted.
# Inputs must be on the same volume (all are siblings under target/).
function Publish-NightFoxPackage {
    param([string]$StagedDirectory, [string]$StagedZip, [string]$Directory, [string]$Zip)
    if (![IO.Directory]::Exists($StagedDirectory) -or ![IO.File]::Exists($StagedZip)) {
        throw 'The staged package is incomplete. Existing package untouched.'
    }
    $suffix = '.backup-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
    $backupDirectory = $Directory + $suffix
    $backupZip = $Zip + $suffix
    $oldDir = $false
    $oldZip = $false
    $newDir = $false
    $newZip = $false
    try {
        if ([IO.Directory]::Exists($Directory)) {
            [IO.Directory]::Move($Directory, $backupDirectory)
            $oldDir = $true
        }
        if ([IO.File]::Exists($Zip)) {
            [IO.File]::Move($Zip, $backupZip)
            $oldZip = $true
        }
        [IO.Directory]::Move($StagedDirectory, $Directory)
        $newDir = $true
        [IO.File]::Move($StagedZip, $Zip)
        $newZip = $true
    } catch {
        $reason = $_.Exception.Message
        # Try each rollback independently. Never remove an existing backup
        # or overwrite files if another process has occupied the target.
        $rollback = @()
        if ($newZip) {
            try { [IO.File]::Move($Zip, $StagedZip) }
            catch { $rollback += $_.Exception.Message }
        }
        if ($newDir) {
            try { [IO.Directory]::Move($Directory, $StagedDirectory) }
            catch { $rollback += $_.Exception.Message }
        }
        if ($oldDir) {
            try { [IO.Directory]::Move($backupDirectory, $Directory) }
            catch { $rollback += $_.Exception.Message }
        }
        if ($oldZip) {
            try { [IO.File]::Move($backupZip, $Zip) }
            catch { $rollback += $_.Exception.Message }
        }
        if ($rollback.Count -gt 0) {
            throw "Package publication failed: $reason. Rollback incomplete: $($rollback -join '; '). Backups, if present: $backupDirectory and $backupZip"
        }
        throw "Package publication failed; previous files restored: $reason. Close NightFox and retry."
    }
    if ($oldDir) { Write-Host "Previous package preserved: $backupDirectory" }
    if ($oldZip) { Write-Host "Previous ZIP preserved: $backupZip" }
}
