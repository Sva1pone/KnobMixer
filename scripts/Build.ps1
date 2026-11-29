param(
    [string]$Version = '0.3.5',
    [string]$Dotnet = 'dotnet',
    [string]$IsccPath,
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must have the form major.minor.patch' }
$repositoryDirectory = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$publishDirectory = Join-Path $repositoryDirectory 'artifacts\publish\win-x64'
$releaseDirectory = Join-Path $repositoryDirectory 'artifacts\release'
Push-Location $repositoryDirectory
try {
    if (-not $SkipTests) {
        & $Dotnet test tests/KnobMixer.Core.Tests/KnobMixer.Core.Tests.csproj -c Release --verbosity minimal
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
        & $Dotnet test tests/KnobMixer.Windows.Tests/KnobMixer.Windows.Tests.csproj -c Release --verbosity minimal
        if ($LASTEXITCODE -ne 0) { throw 'Windows settings tests failed' }
    }
    & $Dotnet publish src/KnobMixer/KnobMixer.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
    New-Item -ItemType Directory -Path $releaseDirectory -Force | Out-Null
    $portable = Join-Path $releaseDirectory "KnobMixer-$Version-win-x64.exe"
    Copy-Item -LiteralPath (Join-Path $publishDirectory 'KnobMixer.exe') -Destination $portable -Force
    if (-not $IsccPath) {
        $IsccPath = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $IsccPath) { $IsccPath = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
    }
    if (-not $IsccPath) { throw 'Inno Setup ISCC.exe was not found. Pass -IsccPath.' }
    & $IsccPath "/DAppVersion=$Version" "/O$releaseDirectory" packaging/KnobMixer.iss
    if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed' }
    $installer = Join-Path $releaseDirectory "KnobMixer-$Version-Setup.exe"
    $checksums = Get-Item -LiteralPath $installer, $portable | ForEach-Object {
        $hash = Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256
        '{0}  {1}' -f $hash.Hash.ToLowerInvariant(), $_.Name
    }
    $checksums | Set-Content -LiteralPath (Join-Path $releaseDirectory 'SHA256SUMS.txt') -Encoding ascii
    Get-ChildItem -LiteralPath $releaseDirectory | Select-Object Name,Length
}
finally { Pop-Location }
