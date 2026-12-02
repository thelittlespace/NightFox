$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'launcher-output.ps1')
$root = Join-Path ([IO.Path]::GetTempPath()) ('nightfox-output-test-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($root) | Out-Null
function Assert-Equal($Actual,$Expected) {
    if ($Actual -ne $Expected) { throw "Expected $Expected; got $Actual" }
}
try {
    $src = Join-Path $root 'source'
    $dst = Join-Path $root 'package'
    [IO.Directory]::CreateDirectory($src) | Out-Null
    [IO.Directory]::CreateDirectory($dst) | Out-Null
    $engine = Join-Path $src 'victory.exe'
    $manager = Join-Path $src 'NightFox.exe'
    [IO.File]::WriteAllText($engine,'engine')
    [IO.File]::WriteAllText($manager,'launcher v1')
    [IO.File]::WriteAllText((Join-Path $src 'victory-diag.exe'),'diagnostic')
    Assert-Equal (Find-NightFoxEngine -Directory $src) $engine
    Copy-NightFoxEngine -Engine $engine -Destination $dst
    $packagedEngine = Join-Path $dst 'nightfox-engine.exe'
    Assert-Equal (Find-NightFoxEngine -Directory $dst) $packagedEngine
    Assert-Equal ([IO.File]::ReadAllText($packagedEngine)) 'engine'
    Assert-Equal ([IO.File]::ReadAllText((Join-Path $dst 'nightfox-engine-diag.exe'))) 'diagnostic'
    $exe = Join-Path $dst 'NightFox.exe'
    $zip = "$dst.zip"
    [IO.File]::WriteAllText($zip,'existing zip')
    Publish-NightFoxLauncher -Source $manager -Destination $exe
    [IO.File]::WriteAllText($manager,'launcher v2')
    Publish-NightFoxLauncher -Source $manager -Destination $exe
    Assert-Equal ([IO.File]::ReadAllText($exe)) 'launcher v2'
    Assert-Equal ([IO.File]::ReadAllText($packagedEngine)) 'engine'
    Assert-Equal ([IO.File]::ReadAllText($zip)) 'existing zip'
    $backups = @(Get-ChildItem -LiteralPath $dst -Filter 'NightFox.exe.backup-*')
    Assert-Equal $backups.Count 1
    Assert-Equal ([IO.File]::ReadAllText($backups[0].FullName)) 'launcher v1'
    $errors = $null; $tokens = $null
    [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'build-launcher.ps1'),[ref]$tokens,[ref]$errors) | Out-Null
    Assert-Equal @($errors).Count 0
    Write-Host 'NightFox launcher output tests passed.'
} finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
