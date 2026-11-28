param([string]$Version = '0.3.1')
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
$repositoryDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$installDirectory = [IO.Path]::GetFullPath((Join-Path $repositoryDirectory 'artifacts\installer-check'))
if (-not $installDirectory.StartsWith(($repositoryDirectory + '\artifacts\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Unexpected installer test directory'
}
$profileDirectory = Join-Path $env:LOCALAPPDATA 'KnobMixer'
$settingsFile = Join-Path $profileDirectory 'settings.json'
$savedSettings = if (Test-Path -LiteralPath $settingsFile) { [IO.File]::ReadAllBytes($settingsFile) } else { $null }
$setup = Join-Path $repositoryDirectory "artifacts\release\KnobMixer-$Version-Setup.exe"
$process = $null
try {
    $installer = Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/DIR="' + $installDirectory + '"')) -WindowStyle Hidden -Wait -PassThru
    if ($installer.ExitCode -ne 0) { throw 'Installation failed' }
    $executable = Join-Path $installDirectory 'KnobMixer.exe'
    if (-not (Test-Path -LiteralPath $executable)) { throw 'Installed executable missing' }
    $process = Start-Process -FilePath $executable -ArgumentList '--background' -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 2
    if ($process.HasExited) { throw 'Installed application did not remain running' }
    $uninstaller = Join-Path $installDirectory 'unins000.exe'
    $removal = Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -WindowStyle Hidden -Wait -PassThru
    if ($removal.ExitCode -ne 0) { throw 'Uninstall failed' }
    if (-not $process.WaitForExit(5000)) { throw 'Application still running after uninstall' }
    if (Test-Path -LiteralPath $executable) { throw 'Executable left behind after uninstall' }
    $result = @{ success = $true; installed = $true; stoppedRunningApplication = $true; uninstalled = $true }
    New-Item -ItemType Directory -Path (Join-Path $repositoryDirectory 'artifacts\verification') -Force | Out-Null
    $result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $repositoryDirectory 'artifacts\verification\installer-running.json')
    $result | ConvertTo-Json
}
finally {
    if ($process -and -not $process.HasExited) {
        $executable = Join-Path $installDirectory 'KnobMixer.exe'
        if (Test-Path -LiteralPath $executable) {
            Start-Process -FilePath $executable -ArgumentList '--shutdown' -WindowStyle Hidden -Wait | Out-Null
        }
    }
    if ($savedSettings) {
        New-Item -ItemType Directory -Path $profileDirectory -Force | Out-Null
        [IO.File]::WriteAllBytes($settingsFile, $savedSettings)
    }
}
