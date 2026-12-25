namespace BackgroundEraserPro.Core.Services;

public sealed record HelpTopic(string Id, string Title, string Category, string Content);

public interface IHelpContentService
{
    IReadOnlyList<HelpTopic> GetTopics();
    IReadOnlyList<HelpTopic> Search(string? query);
}

public sealed class HelpContentService : IHelpContentService
{
    private static readonly IReadOnlyList<HelpTopic> Topics =
    [
        new("getting-started", "Getting Started", "Basics",
            "Welcome to Background Eraser Pro by NitaiStudio.\n\n" +
            "1. Import a photo from Dashboard, Background Remover, or drag & drop directly onto the canvas.\n" +
            "2. Choose Mode A (Manual & Traditional — works immediately with no AI model) or Mode B (Automatic Offline AI using a local ONNX model).\n" +
            "3. Refine edges using Smooth, Feather, Expand/Contract, Color Fringe Removal, and Hair Detail Refinement.\n" +
            "4. Keep a transparent background or switch to Background Editor / Product Photo Mode.\n" +
            "5. Export to PNG, WEBP, TIFF, BMP, or JPEG (with explicit matte color warning).\n\n" +
            "All processing runs 100% locally on your Windows PC. Your original files are never modified."),

        new("importing-images", "Importing Images", "Basics",
            "Supported import formats: JPG, JPEG, PNG, WEBP, BMP, TIFF, GIF (first frame), and ICO.\n\n" +
            "• Single or multiple selection via Open Image.\n" +
            "• Drag & drop images directly into the editor or Batch queue.\n" +
            "• Folder import in Batch Processing.\n" +
            "• EXIF orientation metadata is automatically applied so portrait smartphone photos appear upright.\n" +
            "• Corrupted, truncated, or misnamed files are detected safely with clear recovery messages.\n" +
            "• Original files are never overwritten."),

        new("automatic-ai", "Automatic Background Removal (Offline AI)", "Removal",
            "Automatic AI removal runs completely offline using ONNX Runtime on your CPU (with optional GPU acceleration fallback).\n\n" +
            "Compatible commercial-friendly model profiles (MIT / Apache-2.0):\n" +
            "• U-2-NetP (u2netp.onnx, ~4.4 MB) — Fast, lightweight, great for 4–8 GB RAM laptops.\n" +
            "• U-2-Net (u2net.onnx, ~176 MB) — Higher general accuracy.\n" +
            "• IS-Net General (isnet-general-use.onnx, ~178 MB) — Crisp 1024×1024 edges.\n" +
            "• MODNet (modnet.onnx, ~25 MB) — Optimized for portraits & hair.\n" +
            "• BiRefNet (birefnet-general.onnx, MIT) — High-detail cutouts.\n\n" +
            "Background Eraser Pro never silently downloads models from the internet. Place or import a local .onnx model in Automatic AI Removal → Model Setup. You can cancel long-running inference at any time, and manual removal always remains available without a model."),

        new("manual-removal", "Manual Background Removal", "Removal",
            "Manual tools work immediately with zero AI model required:\n\n" +
            "• Eraser Brush — Left-click & drag to paint transparency. Adjust Size, Hardness, Opacity, and Feathering.\n" +
            "• Restore Brush — Paint back accidentally erased pixels with full brush controls.\n" +
            "• Magic Eraser — Click any background pixel to remove similar colors. Toggle Contiguous (flood fill) or Global (entire image), adjust Tolerance, Feather, and Edge Smooth.\n" +
            "• Color Selection & Eyedropper — Sample a color, preview the range selection mask, invert/clear selection, then Remove Selected Background.\n" +
            "• Mask Controls — Invert Mask, Apply Mask, or Reset Mask to original alpha at any time.\n\n" +
            "Keyboard shortcuts: Ctrl+Z (Undo), Ctrl+Y (Redo), [ / ] (Brush size), + / - (Zoom), 0 (Fit to Screen)."),

        new("edge-refinement", "Edge Refinement Studio", "Editing",
            "Polish cutouts without harming your original RGB image:\n\n" +
            "• Expand / Contract — Grow or shrink the mask boundary (in pixels) to kill stubborn borders.\n" +
            "• Smooth Edges — Round jagged stair-stepping along curved silhouettes.\n" +
            "• Feather Edges — Apply soft optical falloff for natural compositing.\n" +
            "• Hair & Fine Details — Luminance-guided transition refinement on semi-transparent bands.\n" +
            "• Color Fringe Removal & Edge Decontamination — Neutralize colored background spill trapped around bright hair or product rims.\n" +
            "• Mask Blur, Contrast & Threshold — Fine-tune alpha softness or harden into a crisp binary cutout."),

        new("replacing-backgrounds", "Replacing Backgrounds & Product Photo Mode", "Editing",
            "Open Background Editor to place your cutout on:\n\n" +
            "• Transparent — Preserves full alpha channel for PNG/WEBP/TIFF.\n" +
            "• Solid Color — Presets (White, Black, Red, Blue, Green), HEX input, RGB sliders.\n" +
            "• Gradients — Linear (adjustable angle) or Radial with dual custom colors.\n" +
            "• Custom Image — Fit, Fill, Stretch, Center + adjustable Gaussian background blur.\n\n" +
            "Enable Product Photo Mode for e-commerce listings:\n" +
            "• Pure White or Transparent presets, tight product auto-fit, custom canvas dimensions, padding, alignment, and soft realistic drop shadow with intensity/blur controls."),

        new("batch-processing", "Batch Processing", "Workflow",
            "Process dozens or hundreds of images safely without exhausting RAM:\n\n" +
            "1. Add individual files or import an entire folder.\n" +
            "2. Choose processing mode (Corner Color Auto-Remove, Automatic AI, Solid Background Replace, White Product Photo, or Convert Only).\n" +
            "3. Set output format, suffix, conflict handling (Auto-Rename / Skip / Overwrite), and destination folder.\n" +
            "4. Use Start, Pause, Resume, Cancel, and Retry Failed.\n\n" +
            "Each full-resolution image is loaded, processed, exported, and immediately released from memory. Original files are preserved untouched."),

        new("export-transparent-png", "Exporting Transparent PNG & Formats", "Export",
            "The checkerboard shown on the editing canvas is strictly a visual preview aid — it is NEVER baked into exported transparent files.\n\n" +
            "• PNG — Recommended lossless format with genuine 8-bit alpha channel.\n" +
            "• WEBP — Modern compact format supporting transparency and quality slider.\n" +
            "• TIFF — LZW-compressed archival format with unassociated alpha.\n" +
            "• BMP — 32-bit BGRA bitmap.\n" +
            "• JPG / JPEG — Does NOT support transparency. When exporting a transparent image to JPEG, Background Eraser Pro explicitly requires a matte fill color (default white) and never silently drops alpha."),

        new("troubleshooting", "Troubleshooting", "Support",
            "• AI Model Missing: Import a compatible .onnx file in Automatic AI Removal → Model Setup, or use Manual Eraser / Magic Eraser immediately.\n" +
            "• Slow Performance / Low RAM (4 GB): Select U-2-NetP, enable Low Memory Mode in Settings, set Batch Concurrency to 1, and lower Undo Memory Limit.\n" +
            "• Corrupted Image Error: Try opening/re-saving the file in Windows Photos or Paint to verify integrity.\n" +
            "• Access Denied on Export: Choose a user-writable folder such as Pictures\\BackgroundEraserPro.\n" +
            "• Missing Source in Recent Project: .bep projects reference your original photo path to stay tiny. If you moved the original file, use Relink Source."),

        new("faq", "Frequently Asked Questions (FAQ)", "Support",
            "Q: Does Background Eraser Pro upload my photos anywhere?\nA: Never. Everything runs 100% locally on your computer with zero cloud APIs or tracking.\n\n" +
            "Q: Do I need an account or subscription?\nA: No. No account, no subscription, no ads, and no in-app purchases.\n\n" +
            "Q: Can I use it without internet?\nA: Yes! Manual tools, editing, batch processing, and export work completely offline. Local ONNX models also run offline once placed on your computer.\n\n" +
            "Q: Why does a .bep project warn if I delete the original photo?\nA: To avoid duplicating huge original image files, .bep projects save only your editing settings, original file reference, and compact grayscale mask.\n\n" +
            "Q: Who develops Background Eraser Pro?\nA: NitaiStudio (Made in India) — https://www.nitaistudio.org | support@nitaistudio.org")
    ];

    public IReadOnlyList<HelpTopic> GetTopics() => Topics;

    public IReadOnlyList<HelpTopic> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return Topics;
        var q = query.Trim();
        return Topics
            .Where(t => t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        t.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        t.Content.Contains(q, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
