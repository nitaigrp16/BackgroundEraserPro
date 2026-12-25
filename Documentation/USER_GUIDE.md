# User Guide — Background Eraser Pro

Welcome to **Background Eraser Pro** by NitaiStudio — *Remove. Refine. Create.*

## 1. Navigation Screens

1. **Dashboard** — Quick actions, real local SQLite statistics, recent `.bep` projects, recent exports, supported formats.
2. **Background Remover** — Unified canvas with zoom, pan, fit, 1:1, checkerboard toggle, split before/after slider, side-by-side comparison, full-screen preview, transforms, and color adjustments.
3. **Manual Eraser (Mode A)** — Eraser Brush, Restore Brush, Magic Eraser (contiguous/global), Eyedropper & Color Range selection, mask invert/apply/reset.
4. **Automatic AI Removal (Mode B)** — Local ONNX model manager, import/validation, CPU/DirectML provider selector, progress, cancellation, license summary.
5. **Batch Processing** — Multi-file & folder queue, bounded memory-safe concurrency, pause/resume/cancel/retry failed, conflict modes.
6. **Background Editor & Product Photo Mode** — Transparent, solid color (presets/HEX/RGB), linear/radial gradients, custom image background (fit/fill/stretch/center + blur), foreground scale/offset, plus e-commerce Product Photo Mode with padding, alignment, custom canvas size, and soft shadow.
7. **Edge Refinement Studio** — Non-destructive expand/contract, smooth, feather, fringe removal, edge decontamination, mask blur/contrast/threshold, and guided hair detail refinement.
8. **Image Library** — Searchable metadata index (no pixel blobs stored).
9. **Recent Projects** — Open, save, and manage `.bep` editable projects with graceful missing-source relinking.
10. **Processing History** — Search, reopen output, open folder, delete entry, clear all.
11. **Settings** — Dark/Light/System theme, 6 languages, export defaults, AI/memory/undo limits, system diagnostics, privacy summary.
12. **Help & Support** — Offline searchable guides and FAQ.
13. **About** — Official NitaiStudio identity, Store PFN/SID, licenses, website, and support contact.

## 2. Keyboard Shortcuts

- `Ctrl + O`: Import Image
- `Ctrl + S`: Save `.bep` Project
- `Ctrl + E`: Export Image
- `Ctrl + Z`: Undo
- `Ctrl + Y`: Redo
- `[` / `]`: Decrease / Increase Brush Size (Manual Eraser)
- `Mouse Wheel`: Zoom in/out at cursor
- `Right-Click Drag`: Pan canvas
- `Esc`: Exit full-screen preview

## 3. Transparency Safety

- The checkerboard is strictly a preview pattern — it is never written into exported transparent PNG, WEBP, or TIFF images.
- Exporting a transparent image to JPEG/JPG displays an explicit matte fill warning and never silently discards alpha.
- Original source files are never overwritten by default.
