# Third-Party Licenses & Notices — Background Eraser Pro

**Copyright © 2026 NitaiStudio. Made in India.**

All bundled dependencies were verified to use **commercially permissive OSI-approved licenses** (MIT / BSD-3-Clause). No AGPL/GPL dependencies and no SixLabors.ImageSharp split-license packages are included.

## Bundled NuGet Dependencies

| Package | Version | License | Purpose |
|---|---|---|---|
| `SkiaSharp` | `3.119.4` | MIT | Cross-platform 2D image decode, encode, compositing, gradients, blur |
| `SkiaSharp.NativeAssets.Win32` | `3.119.4` | MIT | Native Windows Skia binary (Windows app build) |
| `SkiaSharp.NativeAssets.Linux.NoDependencies` | `3.119.4` | MIT | Linux test runner native Skia binary (test project only, not shipped in MSIX) |
| `BitMiracle.LibTiff.NET` | `2.4.660` | BSD-3-Clause | TIFF decode & RGBA/RGB LZW encode |
| `Microsoft.ML.OnnxRuntime` | `1.32.0` | MIT | Local offline ONNX AI inference engine |
| `Microsoft.Data.Sqlite` | `10.0.16` | MIT | Local SQLite database access (metadata only) |
| `CommunityToolkit.Mvvm` | `8.4.2` | MIT | MVVM ObservableObject & RelayCommand |
| `Microsoft.Extensions.DependencyInjection` | `10.0.16` | MIT | Dependency injection container |
| `Microsoft.Extensions.Logging` | `10.0.16` | MIT | Structured logging abstractions |
| `Microsoft.Extensions.Logging.Console` | `10.0.16` | MIT | Console logging provider |

## Excluded Dependencies (Deliberate Commercial Hygiene)

- **SixLabors.ImageSharp v3/v4**: Excluded because the Six Labors Split License requires a paid commercial license for closed-source businesses with ≥ $1M USD annual gross revenue. Replaced cleanly with **SkiaSharp (MIT)** + **BitMiracle.LibTiff.NET (BSD-3-Clause)**.
- **BRIA RMBG-1.4 / 2.0 / 3.0 weights**: Excluded from default catalog because their model cards restrict commercial use (`CC BY-NC 4.0` / separate commercial license required).

## Test-Only Packages (Not Redistributed)

- `Microsoft.NET.Test.Sdk` (`18.13.0`, MIT)
- `xunit` (`2.9.3`, Apache-2.0)
- `xunit.runner.visualstudio` (`4.0.2`, Apache-2.0)

## AI Models

No `.onnx` model weights are bundled in the source repository or downloaded silently. See `AI_MODEL_INFORMATION.md` for full licensing and dataset provenance details on supported MIT / Apache-2.0 architectures.
