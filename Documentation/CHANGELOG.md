# Changelog — Background Eraser Pro

## 1.0.0 — 2026-12-24 (Initial Commercial Release)

### Added
- Official Microsoft Store identity configuration (`NitaiStudio.BackgroundEraserPro`, PFN `NitaiStudio.BackgroundEraserPro_pd867tecq7eyy`).
- Layered .NET 10 solution: `BackgroundEraserPro.Core` (cross-platform engine), `BackgroundEraserPro` (WPF Windows x64 UI), and `BackgroundEraserPro.Tests` (xUnit suite).
- **Mode A — Manual Background Removal**: Eraser Brush, Restore Brush, Magic Eraser (contiguous flood fill & global), Eyedropper, Color Range Selection, Invert/Clear/Apply/Reset Mask, circular cursor preview, RLE-compressed memory-aware Undo/Redo.
- **Mode B — Automatic Offline AI Removal**: Genuine ONNX Runtime inference engine (`CPU` + graceful fallback from DirectML), model catalog restricted to MIT/Apache-2.0 architectures (`U-2-NetP`, `U-2-Net`, `IS-Net General`, `MODNet`, `BiRefNet`), tensor validation, SHA-256 verification, progress, cancellation.
- **Edge Refinement Studio**: Expand/Contract, Smooth, Feather, Fringe Removal, Edge Decontamination, Mask Blur/Contrast/Threshold, guided hair/fine-detail refinement.
- **Background Replacement & Product Photo Mode**: Transparent, solid color (presets/HEX/RGB), linear/radial gradients, custom blurred/fitted image backgrounds, foreground positioning/scaling, e-commerce Product Photo Mode with padding, alignment, custom canvas size, and soft shadow.
- **Batch Processing**: Bounded memory-safe concurrency, folder/multi-file import, pause/resume/cancel/retry failed, conflict modes.
- **Image Editing & Export**: Rotate 90°/180°, Flip H/V, Crop, Resize, Canvas Resize, Brightness/Contrast/Saturation/Exposure, EXIF orientation support; PNG (alpha), WEBP (alpha), TIFF (LZW alpha), BMP (32-bit BGRA), and JPG/JPEG (explicit matte fill check).
- **UI & Data**: All 13 Fluent-inspired screens, Dark/Light/System themes, 6 localization packs (`en`, `bn`, `hi`, `de`, `fr`, `es`), SQLite history & library (no pixel blobs), `.bep` local projects with grayscale mask sidecars.
- **Packaging & CI**: `AppxManifest.xml`, `build-msix.ps1`, Inno Setup 6 `.iss` script, MSIX visual assets, multi-resolution `app.ico`, `validate-identity.py`, GitHub Actions Windows CI workflow, and complete user/developer docs.
