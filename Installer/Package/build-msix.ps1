param(
    [Parameter(Mandatory = $true)][string]$PublishDir,
    [string]$OutputDir = "$PSScriptRoot\..\Output",
    [string]$Version = "1.0.0.0"
)

$ErrorActionPreference = "Stop"

# 1. Validate official Store identity before packaging
$manifestPath = Join-Path $PSScriptRoot "AppxManifest.xml"
[xml]$manifest = Get-Content $manifestPath -Raw
$expectedName = "NitaiStudio.BackgroundEraserPro"
$expectedPublisher = "CN=BEDDC7D9-ACD5-4D93-AEC9-C98C64F43592"
$expectedDisplayPublisher = "Nitai Studio"

if ($manifest.Package.Identity.Name -ne $expectedName) {
    throw "IDENTITY MISMATCH: Expected '$expectedName', got '$($manifest.Package.Identity.Name)'"
}
if ($manifest.Package.Identity.Publisher -ne $expectedPublisher) {
    throw "PUBLISHER MISMATCH: Expected '$expectedPublisher', got '$($manifest.Package.Identity.Publisher)'"
}
if ($manifest.Package.Properties.PublisherDisplayName -ne $expectedDisplayPublisher) {
    throw "PUBLISHER DISPLAY NAME MISMATCH: Expected '$expectedDisplayPublisher'"
}

Write-Host "Identity verified: $expectedName | $expectedPublisher | $expectedDisplayPublisher" -ForegroundColor Green

# 2. Stage layout
$stagingDir = Join-Path $env:TEMP "BackgroundEraserPro_MSIX_Stage"
if (Test-Path $stagingDir) { Remove-Item $stagingDir -Recurse -Force }
New-Item -ItemType Directory -Path $stagingDir | Out-Null
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

Copy-Item "$PublishDir\*" $stagingDir -Recurse -Force
Copy-Item $manifestPath (Join-Path $stagingDir "AppxManifest.xml") -Force
Copy-Item (Join-Path $PSScriptRoot "Assets") (Join-Path $stagingDir "Assets") -Recurse -Force

# 3. Locate makeappx.exe from Windows SDK
$makeAppx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -like "*\x64\makeappx.exe" } |
    Sort-Object FullName -Descending |
    Select-Object -First 1

if (-not $makeAppx) {
    throw "makeappx.exe not found. Install the Windows 10/11 SDK."
}

$msixPath = Join-Path $OutputDir "NitaiStudio.BackgroundEraserPro_${Version}_x64.msix"
if (Test-Path $msixPath) { Remove-Item $msixPath -Force }

& $makeAppx.FullName pack /d $stagingDir /p $msixPath /o
if ($LASTEXITCODE -ne 0) {
    throw "makeappx pack failed with exit code $LASTEXITCODE"
}

Write-Host "MSIX package created: $msixPath" -ForegroundColor Cyan
Write-Host "Note: Sign with your trusted certificate for sideloading, or upload directly to Microsoft Partner Center (Store signs automatically)." -ForegroundColor Yellow
