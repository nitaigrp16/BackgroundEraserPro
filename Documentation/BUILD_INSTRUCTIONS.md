# Build Instructions — Background Eraser Pro

## Prerequisites (Windows 10/11 x64 Release Packaging)

- **.NET 10 SDK** (`10.0.100` or newer)
- **Windows 10/11 SDK** (provides `makeappx.exe` and `signtool.exe`)
- **Inno Setup 6** (provides `ISCC.exe` for standalone `.exe` installer)
- **Python 3** (optional, for `Installer/validate-identity.py`)

## Build & Test Commands

```powershell
# 1. Verify official Microsoft Store identity & visual assets
python Installer/validate-identity.py

# 2. Restore & build Release x64
dotnet restore BackgroundEraserPro.sln
dotnet build BackgroundEraserPro.sln -c Release -p:Platform=x64 --no-restore

# 3. Run automated tests
dotnet test Tests/BackgroundEraserPro.Tests/BackgroundEraserPro.Tests.csproj -c Release --no-build

# Optional: run real ONNX inference test with a local Apache-2.0 u2netp.onnx
$env:BEP_TEST_ONNX_MODEL="C:\Models\u2netp.onnx"
dotnet test Tests/BackgroundEraserPro.Tests/BackgroundEraserPro.Tests.csproj -c Release --no-build
```

## Full Windows Packaging (EXE + MSIX)

Run on Windows x64:

```powershell
powershell -ExecutionPolicy Bypass -File .\Installer\generate-installer.ps1
```

Outputs:
- Self-contained app folder: `publish\win-x64\`
- Standalone EXE installer: `Installer\Output\BackgroundEraserPro-Setup-1.0.0-x64.exe`
- Store-ready MSIX package: `Installer\Output\NitaiStudio.BackgroundEraserPro_1.0.0.0_x64.msix`

## Automated CI/CD Packaging

`.github/workflows/build-and-package.yml` runs the entire build, test, publish, Inno Setup `.exe`, and MSIX generation pipeline on `windows-latest` and uploads downloadable artifacts.

## Cross-Compilation Note (Linux)

On Linux with .NET 10 SDK, `<EnableWindowsTargeting>true</EnableWindowsTargeting>` allows compiling `BackgroundEraserPro.Core.dll`, `BackgroundEraserPro.Tests.dll`, and `BackgroundEraserPro.dll` (including XAML compilation), and executing the full cross-platform test suite. Final executable icon embedding, Windows native subsystem header, `ISCC.exe` installer generation, and `makeappx.exe` MSIX packaging MUST be executed on Windows (or via the GitHub Actions Windows runner).
