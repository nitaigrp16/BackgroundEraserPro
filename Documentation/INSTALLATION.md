# Installation Guide — Background Eraser Pro

## System Requirements

- **Operating System**: Windows 10 (version 1809 / build 17763 or later) or Windows 11 — **x64**
- **CPU**: Dual-core Intel Core i5 / AMD Ryzen or newer (CPU inference works without a dedicated GPU)
- **RAM**: 4 GB minimum (manual mode & U-2-NetP); 8 GB recommended; 16 GB recommended for 1024×1024 models (`isnet-general-use`, `birefnet-general`)
- **Storage**: ~250 MB for application; extra 5–220 MB per optional local `.onnx` AI model
- **Internet**: Not required for manual editing, export, batch processing, or inference with an already-installed local model.

## Option 1: Microsoft Store (MSIX)

Install directly from the Microsoft Store once published under `NitaiStudio.BackgroundEraserPro`. Updates and uninstallation are handled automatically by Windows.

## Option 2: Standalone Windows Installer (`.exe`)

1. Run `BackgroundEraserPro-Setup-1.0.0-x64.exe`.
2. Choose install location (defaults to `%LOCALAPPDATA%\Programs\NitaiStudio\Background Eraser Pro` or `Program Files` for all users).
3. Optionally enable the Desktop shortcut. `.bep` project files are registered automatically.
4. Launch from **Start Menu → Background Eraser Pro**.

## Uninstallation

- **MSIX**: Right-click app in Start Menu → **Uninstall**.
- **EXE**: **Settings → Apps → Installed apps → Background Eraser Pro → Uninstall**. User-exported photos and original images are never deleted.

## Optional Offline AI Model Setup

Background Eraser Pro ships with **zero silently downloaded models**. To enable Automatic AI Removal:
1. Obtain a commercially compatible `.onnx` model (see `AI_MODEL_INFORMATION.md`).
2. Open **Automatic AI Removal → Import .onnx...**.
3. The app validates tensor shapes, computes SHA-256 checksum, and copies it into `%LOCALAPPDATA%\NitaiStudio\BackgroundEraserPro\Models\`.
