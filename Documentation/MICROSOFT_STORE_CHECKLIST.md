# Microsoft Store Submission Checklist — Background Eraser Pro

## 1. Identity Verification (`Installer/validate-identity.py`)

- [x] Application Name: `Background Eraser Pro`
- [x] Package/Identity/Name: `NitaiStudio.BackgroundEraserPro`
- [x] Package/Identity/Publisher: `CN=BEDDC7D9-AC5D-4D93-AEC9-C98C64F43592`
- [x] Package/Properties/PublisherDisplayName: `Nitai Studio`
- [x] Package Family Name (PFN): `NitaiStudio.BackgroundEraserPro_pd867tecq7eyy`
- [x] Package SID: `S-1-15-2-4261075937-2491962776-2326571305-428341359-1840685011-3633689302-4287667648`
- [x] ProcessorArchitecture: `x64`
- [x] `runFullTrust` restricted capability declared (required for WPF desktop app — provide justification in Partner Center submission notes)

## 2. Visual & Branding Assets (`Installer/Package/Assets/`)

- [x] `StoreLogo.png` (+ `scale-200`)
- [x] `Square44x44Logo.png` (+ `scale-200`, targetsize `16/24/32/48/256` & `altform-unplated`)
- [x] `Square71x71Logo.png` (+ `scale-200`)
- [x] `Square150x150Logo.png` (+ `scale-200`)
- [x] `Square310x310Logo.png` (+ `scale-200`)
- [x] `Wide310x150Logo.png` (+ `scale-200`)
- [x] `SplashScreen.png` (+ `scale-200`)
- [x] Prepare Store listing screenshots (`1920×1080`, 8 PNGs in `Installer/StoreScreenshots/`).

## 3. Windows Build & Packaging Steps (Run on Windows / GitHub Actions)

- [ ] Run `.github/workflows/build-and-package.yml` or `Installer\generate-installer.ps1` on Windows 10/11 x64.
- [ ] Confirm `publish\win-x64\BackgroundEraserPro.exe` embeds `Assets\app.ico` and launches with no console window.
- [ ] Run **Windows App Certification Kit (WACK)** against `NitaiStudio.BackgroundEraserPro_1.0.0.0_x64.msix`.
- [ ] Test install, launch, `.bep` file association, and clean uninstall for both `.msix` and `.exe`.
- [ ] Upload `.msix` to Microsoft Partner Center (Store handles final signing).

## 4. Compliance & Policy Notes

- [x] Privacy Policy included (`Documentation/PRIVACY_POLICY.md`) — host at `https://www.nitaistudio.org/privacy` for Partner Center URL field.
- [x] Support Email: `support@nitaistudio.org`
- [x] Zero ads, zero tracking, zero account requirement, zero cloud image uploads.
- [x] `runFullTrust` Justification text for Partner Center: *"Background Eraser Pro is a native .NET 10 WPF desktop image editor that processes local user-selected image files offline using SkiaSharp, LibTiff.NET, SQLite, and ONNX Runtime."*
- [x] Commercially permissive dependencies only (`MIT` / `BSD-3-Clause`). No non-commercial AI weights bundled.
