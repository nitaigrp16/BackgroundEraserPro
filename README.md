# Background Eraser Pro

**Remove. Refine. Create.**  
**By NitaiStudio | Made in India**

Professional Windows 10/11 (x64) desktop background removal, edge refinement, background replacement, product photo composition, and batch image editing software built with **.NET 10**, **WPF**, **MVVM**, **SkiaSharp (MIT)**, **BitMiracle.LibTiff.NET (BSD-3-Clause)**, **ONNX Runtime (MIT)**, and **SQLite (MIT)**.

---

## Official Application Identity

| Field | Value |
|---|---|
| Application Name | Background Eraser Pro |
| Package Identity Name | `NitaiStudio.BackgroundEraserPro` |
| Publisher | `CN=BEDDC7D9-ACD5-4D93-AEC9-C98C64F43592` |
| Publisher Display Name | Nitai Studio |
| Package Family Name (PFN) | `NitaiStudio.BackgroundEraserPro_pd867tecq7eyy` |
| Package SID | `S-1-15-2-4261075937-2491962776-2326571305-428341359-1840685011-3633689302-4287667648` |
| Developer | NitaiStudio |
| Website | https://www.nitaistudio.org |
| Support | support@nitaistudio.org |

---

## Key Capabilities

- **Mode A — Manual & Traditional Background Removal (Zero AI model needed)**: Eraser Brush, Restore Brush, Magic Eraser (contiguous flood fill & global), Eyedropper & Color Range selection, Invert/Clear/Apply/Reset mask, circular cursor preview, RLE-compressed memory-aware Undo/Redo.
- **Mode B — Automatic Offline AI Removal**: Local ONNX Runtime inference (`CPU` default + automatic fallback), commercially permissive model profiles (`U-2-NetP`, `U-2-Net`, `IS-Net General`, `MODNet`, `BiRefNet`), local `.onnx` import & validation, SHA-256 verification, progress, cancellation. No silent model downloads and no cloud uploads.
- **Edge Refinement Studio**: Expand/contract, smooth, feather, color fringe removal, edge color decontamination, mask blur/contrast/threshold, and guided hair/fine-detail refinement.
- **Background Replacement & Product Photo Mode**: Transparent, solid colors (presets, HEX, RGB), linear/radial gradients, custom image backgrounds (fit/fill/stretch/center + blur), foreground scale/offset, plus e-commerce Product Photo Mode with pure white/transparent presets, padding, alignment, custom canvas sizes, and soft drop shadows.
- **Batch Processing Engine**: Multi-file & folder import, bounded memory-safe concurrency, pause/resume/cancel/retry failed, conflict handling (`AutoRename`, `Skip`, `Overwrite`), live counters.
- **Image Editing & Export**: Rotate 90°/180°, Flip H/V, Crop, Resize, Canvas Resize, Brightness/Contrast/Saturation/Exposure, EXIF orientation handling. Genuine encoding for PNG (alpha), WEBP (alpha), TIFF (LZW alpha), BMP (32-bit BGRA), and JPG/JPEG (explicit matte fill required — never silently drops transparency).
- **Local Privacy-First Storage**: SQLite processing history, image library (metadata only — zero pixel blobs), `.bep` editable projects with grayscale mask sidecars, Dark/Light/System themes, and 6 localized language packs (`en`, `bn`, `hi`, `de`, `fr`, `es`).

---

## Project Layout

```text
BackgroundEraserPro/
├── BackgroundEraserPro.sln
├── Directory.Build.props
├── Directory.Packages.props
├── .github/workflows/build-and-package.yml
├── src/
│   ├── BackgroundEraserPro.Core/       # Cross-platform .NET 10 engine
│   └── BackgroundEraserPro/            # WPF Windows x64 desktop app (13 screens)
├── Tests/
│   └── BackgroundEraserPro.Tests/      # xUnit automated test suite
├── Installer/
│   ├── BackgroundEraserPro.iss         # Inno Setup 6 standalone EXE installer
│   ├── generate-installer.ps1          # Windows end-to-end build & packaging script
│   ├── validate-identity.py            # Automated identity & manifest validator
│   └── Package/                        # AppxManifest.xml, build-msix.ps1, MSIX assets
└── Documentation/                      # User guide, build docs, privacy, licenses, Store checklist
```

---

## Quick Verification

```bash
# Validate Store identity and MSIX assets
python3 Installer/validate-identity.py

# Build Core + WPF (Release x64)
dotnet build src/BackgroundEraserPro/BackgroundEraserPro.csproj -c Release -p:Platform=x64

# Run automated tests (optionally set BEP_TEST_ONNX_MODEL to a local u2netp.onnx path)
dotnet test Tests/BackgroundEraserPro.Tests/BackgroundEraserPro.Tests.csproj -c Release
```

Windows MSIX and EXE installer generation instructions are in [Documentation/BUILD_INSTRUCTIONS.md](Documentation/BUILD_INSTRUCTIONS.md).

Copyright © 2026 NitaiStudio. Made in India.
