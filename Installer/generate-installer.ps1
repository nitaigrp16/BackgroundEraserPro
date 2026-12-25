param(
    [string]$Configuration = "Release"
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Push-Location $Root
try {
    Write-Host "=== 1. Restoring & Building Background Eraser Pro (x64) ===" -ForegroundColor Cyan
    dotnet restore BackgroundEraserPro.sln
    dotnet build BackgroundEraserPro.sln -c $Configuration -p:Platform=x64 --no-restore

    Write-Host "=== 2. Running Automated Tests ===" -ForegroundColor Cyan
    dotnet test Tests\BackgroundEraserPro.Tests\BackgroundEraserPro.Tests.csproj -c $Configuration --no-build

    Write-Host "=== 3. Publishing Self-Contained win-x64 ===" -ForegroundColor Cyan
    dotnet publish src\BackgroundEraserPro\BackgroundEraserPro.csproj -c $Configuration -r win-x64 -p:Platform=x64 --self-contained true -p:PublishReadyToRun=false -o publish\win-x64

    Write-Host "=== 4. Building Standalone EXE Installer (Inno Setup 6) ===" -ForegroundColor Cyan
    $iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
    if (Test-Path $iscc) {
        & $iscc "Installer\BackgroundEraserPro.iss"
    } else {
        Write-Warning "Inno Setup 6 not found at $iscc. Install Inno Setup 6 to produce the .exe installer."
    }

    Write-Host "=== 5. Building Microsoft Store MSIX Package ===" -ForegroundColor Cyan
    & "$PSScriptRoot\Package\build-msix.ps1" -PublishDir "$Root\publish\win-x64" -OutputDir "$Root\Installer\Output"
}
finally {
    Pop-Location
}
