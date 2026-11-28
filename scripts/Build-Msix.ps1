param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$PackageName,
    [Parameter(Mandatory)][string]$Publisher,
    [Parameter(Mandatory)][string]$PublisherDisplayName,
    [Parameter(Mandatory)][string]$MakeAppx,
    [string]$Version = '0.3.3.0'
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+\.0$') { throw 'Use a four-part Store package version ending in .0.' }
if ($PackageName -notmatch '^[A-Za-z0-9.-]{3,50}$') { throw 'Use the Package/Identity/Name from Partner Center.' }
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$executablePath = (Resolve-Path -LiteralPath $Executable).Path
$outputDirectory = Join-Path $repository 'artifacts\msix'
$stage = Join-Path $outputDirectory ('stage-' + [Guid]::NewGuid().ToString('N'))
$assets = Join-Path $stage 'Assets'
$null = New-Item -ItemType Directory -Path $assets -Force

[xml]$manifest = Get-Content -LiteralPath (Join-Path $repository 'packaging\AppxManifest.xml') -Raw
$manifest.Package.Identity.SetAttribute('Name', $PackageName)
$manifest.Package.Identity.SetAttribute('Publisher', $Publisher)
$manifest.Package.Identity.SetAttribute('Version', $Version)
$manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$manifest.Save((Join-Path $stage 'AppxManifest.xml'))
Copy-Item -LiteralPath $executablePath -Destination (Join-Path $stage 'KnobMixer.exe')
Copy-Item -LiteralPath (Join-Path $repository 'LICENSE') -Destination (Join-Path $stage 'LICENSE')

Add-Type -AssemblyName System.Drawing
$logo = [Drawing.Image]::FromFile((Join-Path $repository 'src\KnobMixer\Assets\Brand\Knob.png'))
try {
    $logos = @{ 'StoreLogo.png' = 50; 'Square150x150Logo.png' = 150; 'Square44x44Logo.png' = 44 }
    foreach ($file in $logos.Keys) {
        $size = $logos[$file]
        $canvas = [Drawing.Bitmap]::new($size, $size)
        $graphics = [Drawing.Graphics]::FromImage($canvas)
        try {
            $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $graphics.DrawImage($logo, [Drawing.Rectangle]::new(0, 0, $size, $size))
            $canvas.Save((Join-Path $assets $file), [Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $graphics.Dispose()
            $canvas.Dispose()
        }
    }
}
finally { $logo.Dispose() }

$output = Join-Path $outputDirectory "$PackageName-$Version-x64.msix"
& $MakeAppx pack /d $stage /p $output /o
if ($LASTEXITCODE -ne 0) { throw 'MakeAppx could not create a validated package.' }
Get-Item -LiteralPath $output
