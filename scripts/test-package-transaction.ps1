# Offline tests for package replacement, backup preservation and rollback.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'package-transaction.ps1')
$root = Join-Path ([IO.Path]::GetTempPath()) ('nightfox-package-test-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($root) | Out-Null
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}
try {
    $dir = Join-Path $root 'package'
    $zip = Join-Path $root 'package.zip'
    $stage = Join-Path $root 'stage'
    $stageZip = Join-Path $root 'stage.zip'
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    [IO.File]::WriteAllText((Join-Path $dir 'user-config.txt'), 'preserve me')
    [IO.File]::WriteAllText($zip, 'old ZIP fixture')
    [IO.File]::WriteAllText((Join-Path $stage 'NightFox.exe'), 'new executable fixture')
    [IO.File]::WriteAllText($stageZip, 'new ZIP fixture')
    Publish-NightFoxPackage -StagedDirectory $stage -StagedZip $stageZip -Directory $dir -Zip $zip
    Assert ([IO.File]::ReadAllText((Join-Path $dir 'NightFox.exe')) -eq 'new executable fixture') 'New package not published'
    Assert ([IO.File]::ReadAllText($zip) -eq 'new ZIP fixture') 'New ZIP not published'
    $backups = @([IO.Directory]::GetDirectories($root, 'package.backup-*'))
    $zipBackups = @([IO.Directory]::GetFiles($root, 'package.zip.backup-*'))
    Assert ($backups.Count -eq 1 -and $zipBackups.Count -eq 1) 'Old package/ZIP were not preserved'
    Assert ([IO.File]::ReadAllText((Join-Path $backups[0] 'user-config.txt')) -eq 'preserve me') 'Local user file lost'
    Assert ([IO.File]::ReadAllText($zipBackups[0]) -eq 'old ZIP fixture') 'Old ZIP lost'

    # Missing staged ZIP must leave the published package unchanged.
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    $failed = $false
    try { Publish-NightFoxPackage -StagedDirectory $stage -StagedZip $stageZip -Directory $dir -Zip $zip }
    catch { $failed = $true }
    Assert $failed 'Incomplete stage was accepted'
    Assert ([IO.File]::Exists((Join-Path $dir 'NightFox.exe'))) 'Current package was removed'

    # Force the last ZIP rename to fail by placing a directory there.
    # This happens after directory publication, so exercises rollback.
    [IO.File]::WriteAllText((Join-Path $stage 'candidate.txt'), 'candidate')
    [IO.File]::WriteAllText($stageZip, 'candidate ZIP')
    $blocked = Join-Path $root 'blocked.zip'
    [IO.Directory]::CreateDirectory($blocked) | Out-Null
    $failed = $false
    try { Publish-NightFoxPackage -StagedDirectory $stage -StagedZip $stageZip -Directory $dir -Zip $blocked }
    catch { $failed = $true }
    Assert $failed 'Blocked ZIP destination did not fail'
    Assert ([IO.File]::ReadAllText((Join-Path $dir 'NightFox.exe')) -eq 'new executable fixture') 'Rollback did not restore package'
    Assert ([IO.File]::Exists((Join-Path $stage 'candidate.txt'))) 'Failed candidate not returned to stage'
    Assert ([IO.Directory]::Exists($blocked)) 'Unrelated directory overwritten'
    Write-Host 'NightFox package transaction tests passed.'
} finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
