# Privacy Policy — Background Eraser Pro

**Effective Date**: December 24, 2026  
**Developer**: NitaiStudio (`Nitai Studio`)  
**Website**: https://www.nitaistudio.org  
**Support**: support@nitaistudio.org

## Our Privacy Guarantee

Background Eraser Pro is designed from the ground up as a **100% local, offline desktop application**.

- **No Image Uploads**: Images are decoded, edited, segmented, and exported exclusively on your Windows computer. Zero image bytes are ever sent to any external server or cloud API.
- **No Accounts or Tracking**: No registration, login, analytics SDK, crash-reporting upload, advertising SDK, subscription, or in-app purchases.
- **No Silent Network Requests**: AI segmentation models are never downloaded silently in the background. You explicitly choose and import any local `.onnx` file.

## What Is Stored Locally on Your Device

Stored solely inside `%LOCALAPPDATA%\NitaiStudio\BackgroundEraserPro\`:
1. `settings.json` — UI preferences (theme, language, default export folder/format, memory/undo caps).
2. `background_eraser_pro.db` (SQLite) — Metadata only: source/output filenames & paths, processing method, format, dimensions, byte sizes, timestamps, and status. **Full image contents are never stored in the database.**
3. `Logs\` — Local diagnostic text logs (never transmitted over the network).
4. `Models\` — Local `.onnx` model files explicitly imported by you.

You may delete history records anytime from **Processing History → Clear All History** or **Settings → Clear Processing History**.

## External Links

Only when you explicitly click the website or support email buttons inside **Help & Support** or **About** does Windows open your default browser or email client.
