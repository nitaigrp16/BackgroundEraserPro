using BackgroundEraserPro.Core.BackgroundRemoval;
using BackgroundEraserPro.Core.BatchProcessing;
using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.Export;
using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.Core.ONNX;
using BackgroundEraserPro.Core.Segmentation;
using SkiaSharp;

namespace BackgroundEraserPro.Tests;

public sealed class EditingExportAndBatchTests
{
    private readonly SkiaImageLoader _loader = new();
    private readonly ImageEditingService _editor = new();
    private readonly ManualRemovalService _manual = new();
    private readonly EdgeRefinementService _edge = new();
    private readonly BackgroundReplacementService _bg = new();

    private ExportService CreateExporter() => new(_bg, _edge);

    [Fact]
    public void ImageEditing_Rotate_Flip_Crop_Resize_CanvasResize_Adjustments()
    {
        using var doc = TestHelpers.CreateTestDocument(120, 80);
        _editor.Rotate90Clockwise(doc);
        Assert.Equal(80, doc.Width);
        Assert.Equal(120, doc.Height);

        _editor.Rotate180(doc);
        Assert.Equal(80, doc.Width);

        _editor.FlipHorizontal(doc);
        _editor.FlipVertical(doc);

        _editor.Crop(doc, new CropRect(10, 10, 50, 60));
        Assert.Equal(50, doc.Width);
        Assert.Equal(60, doc.Height);

        _editor.Resize(doc, 100, 120);
        Assert.Equal(100, doc.Width);
        Assert.Equal(120, doc.Height);

        _editor.ResizeCanvas(doc, 140, 160, ProductAlignment.Center);
        Assert.Equal(140, doc.Width);
        Assert.Equal(160, doc.Height);

        _editor.SetAdjustments(doc, new ProjectAdjustmentState { Brightness = 0.1f, Contrast = 0.2f, Saturation = 0.3f, Exposure = 0.2f });
        using var adjusted = doc.RenderForegroundBitmap(applyAdjustments: true);
        Assert.Equal(140, adjusted.Width);

        Assert.True(doc.History.Undo()); // undo adjustment
        Assert.True(doc.History.Undo()); // undo canvas resize
        Assert.Equal(100, doc.Width);
    }

    [Fact]
    public void BackgroundReplacement_And_ProductPhotoMode_RenderAccurately()
    {
        using var doc = TestHelpers.CreateTestDocument(120, 120);
        _manual.ApplyMagicEraser(doc, 0, 0, new MagicEraserOptions(15, true, 0, false));

        // Solid color
        using var solid = _bg.Compose(doc, new ProjectBackgroundState { Mode = BackgroundMode.SolidColor, PrimaryColorHex = "#00FF00" });
        var corner = solid.GetPixel(2, 2);
        Assert.Equal(0, corner.Red);
        Assert.Equal(255, corner.Green);
        Assert.Equal(0, corner.Blue);

        // Linear & Radial gradient
        using var lin = _bg.Compose(doc, new ProjectBackgroundState { Mode = BackgroundMode.LinearGradient, PrimaryColorHex = "#0A1628", SecondaryColorHex = "#0D7CFF", GradientAngleDegrees = 90 });
        using var rad = _bg.Compose(doc, new ProjectBackgroundState { Mode = BackgroundMode.RadialGradient, PrimaryColorHex = "#FFFFFF", SecondaryColorHex = "#0D7CFF" });
        Assert.Equal(120, lin.Width);
        Assert.Equal(120, rad.Height);

        // Product photo mode white preset with custom canvas & shadow
        using var prod = _bg.Compose(doc, new ProjectBackgroundState
        {
            Mode = BackgroundMode.SolidColor,
            PrimaryColorHex = "#FFFFFF",
            ProductModeEnabled = true,
            ProductPaddingPixels = 20,
            SoftShadowEnabled = true,
            ShadowIntensity = 0.35f,
            ShadowBlur = 12f,
            CustomCanvasWidth = 240,
            CustomCanvasHeight = 240
        });
        Assert.Equal(240, prod.Width);
        Assert.Equal(240, prod.Height);
        Assert.Equal(255, prod.GetPixel(2, 2).Red); // pure white border
    }

    [Fact]
    public async Task Export_PngPreservesTrueAlpha_JpegRejectsSilentAlphaLoss_WebpBmpTiffEncodeGenuinely()
    {
        var dir = TestHelpers.CreateTempDir();
        try
        {
            var exporter = CreateExporter();
            var srcPath = Path.Combine(dir, "source.png");
            using var srcBmp = TestHelpers.CreateSubjectOnSolidBg(100, 100);
            TestHelpers.SavePng(srcBmp, srcPath);
            var originalHash = Sha256Helper.ComputeFileHash(srcPath);

            using var doc = await _loader.LoadAsync(srcPath);
            _manual.ApplyMagicEraser(doc, 0, 0, new MagicEraserOptions(15, true, 0, false));

            // 1. PNG genuine alpha channel verification
            var pngRes = await exporter.ExportDocumentAsync(doc, new ExportOptions
            {
                Format = ExportImageFormat.Png,
                OutputDirectory = dir,
                FileNameWithoutExtension = "cutout"
            });
            Assert.True(pngRes.Success && pngRes.PreservedTransparency);
            using var pngDecoded = SKBitmap.Decode(pngRes.OutputPath);
            Assert.Equal(0, pngDecoded.GetPixel(2, 2).Alpha);      // GENUINE TRANSPARENCY
            Assert.Equal(255, pngDecoded.GetPixel(50, 40).Alpha);  // OPAQUE FOREGROUND

            // 2. JPEG MUST refuse silent transparency drop without matte color
            await Assert.ThrowsAsync<AppErrorException>(async () =>
                await exporter.ExportDocumentAsync(doc, new ExportOptions
                {
                    Format = ExportImageFormat.Jpg,
                    OutputDirectory = dir,
                    FileNameWithoutExtension = "no_matte",
                    JpegMatteColor = null,
                    AllowDefaultWhiteMatte = false
                }));

            // 3. JPEG with explicit white matte succeeds & has JPEG magic bytes FF D8 FF
            var jpgRes = await exporter.ExportDocumentAsync(doc, new ExportOptions
            {
                Format = ExportImageFormat.Jpeg,
                OutputDirectory = dir,
                FileNameWithoutExtension = "with_matte",
                Quality = 90,
                JpegMatteColor = RgbColor.White
            });
            Assert.True(jpgRes.AppliedMatteForOpaqueFormat);
            var jpgBytes = await File.ReadAllBytesAsync(jpgRes.OutputPath);
            Assert.True(jpgBytes[0] == 0xFF && jpgBytes[1] == 0xD8 && jpgBytes[2] == 0xFF);
            using var jpgDecoded = SKBitmap.Decode(jpgRes.OutputPath);
            Assert.True(jpgDecoded.GetPixel(2, 2).Red > 245); // flattened on white

            // 4. WEBP transparent export
            var webpRes = await exporter.ExportDocumentAsync(doc, new ExportOptions
            {
                Format = ExportImageFormat.Webp,
                OutputDirectory = dir,
                FileNameWithoutExtension = "cutout_webp",
                Quality = 90
            });
            Assert.True(webpRes.PreservedTransparency);
            var webpBytes = await File.ReadAllBytesAsync(webpRes.OutputPath);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(webpBytes, 0, 4));
            Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(webpBytes, 8, 4));

            // 5. BMP 32-bit export
            var bmpRes = await exporter.ExportDocumentAsync(doc, new ExportOptions
            {
                Format = ExportImageFormat.Bmp,
                OutputDirectory = dir,
                FileNameWithoutExtension = "cutout_bmp"
            });
            var bmpBytes = await File.ReadAllBytesAsync(bmpRes.OutputPath);
            Assert.Equal((byte)'B', bmpBytes[0]);
            Assert.Equal((byte)'M', bmpBytes[1]);

            // 6. TIFF RGBA LZW round-trip via BitMiracle.LibTiff.NET
            var tifRes = await exporter.ExportDocumentAsync(doc, new ExportOptions
            {
                Format = ExportImageFormat.Tiff,
                OutputDirectory = dir,
                FileNameWithoutExtension = "cutout_tiff",
                TargetWidth = 64,
                TargetHeight = 64
            });
            Assert.True(tifRes.PreservedTransparency);
            using var tifDoc = await _loader.LoadAsync(tifRes.OutputPath);
            Assert.Equal(64, tifDoc.Width);
            Assert.Equal(0, tifDoc.Mask[1, 1]);

            // 7. Original source file NEVER modified
            Assert.Equal(originalHash, Sha256Helper.ComputeFileHash(srcPath));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task BatchProcessing_HandlesValid_CorruptIsolation_Conflicts_Cancellation_And_OriginalIntegrity()
    {
        var dir = TestHelpers.CreateTempDir();
        var outDir = Path.Combine(dir, "out");
        try
        {
            var img1 = Path.Combine(dir, "a.png");
            var img2 = Path.Combine(dir, "b.png");
            var bad = Path.Combine(dir, "corrupt.png");
            using (var b1 = TestHelpers.CreateSubjectOnSolidBg(90, 90)) TestHelpers.SavePng(b1, img1);
            using (var b2 = TestHelpers.CreateSubjectOnSolidBg(90, 90)) TestHelpers.SavePng(b2, img2);
            await File.WriteAllBytesAsync(bad, [0x00, 0x01, 0x02, 0x03]); // corrupt bytes

            var hash1 = Sha256Helper.ComputeFileHash(img1);

            using var ai = new OnnxBackgroundSegmentationService(new OnnxSessionFactory());
            var batch = new BatchProcessingService(_loader, _manual, ai, _edge, CreateExporter());

            var items = new List<BatchItem>
            {
                new() { SourcePath = img1 },
                new() { SourcePath = bad },
                new() { SourcePath = img2 }
            };

            var opts = new BatchJobOptions
            {
                Mode = BatchProcessingMode.CornerColorAutoRemove,
                ColorTolerance = 18f,
                OutputFormat = ExportImageFormat.Png,
                OutputDirectory = outDir,
                FileNameSuffix = "_nobg",
                ConflictResolution = ConflictResolution.AutoRename,
                MaxConcurrency = 2
            };

            await batch.ProcessAsync(items, opts);
            Assert.Equal(ProcessingStatus.Completed, items[0].Status);
            Assert.Equal(ProcessingStatus.Failed, items[1].Status); // corrupt isolated cleanly!
            Assert.Equal(ProcessingStatus.Completed, items[2].Status);

            // Auto-rename conflict test: run again on a.png
            var dupItem = new List<BatchItem> { new() { SourcePath = img1 } };
            await batch.ProcessAsync(dupItem, opts);
            Assert.EndsWith("_nobg_1.png", dupItem[0].OutputPath);

            // Verify cancellation stops queued items cleanly
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var cancelItems = new List<BatchItem> { new() { SourcePath = img1 } };
            await batch.ProcessAsync(cancelItems, opts, ct: cts.Token);
            Assert.Equal(ProcessingStatus.Cancelled, cancelItems[0].Status);

            // Verify original source unchanged
            Assert.Equal(hash1, Sha256Helper.ComputeFileHash(img1));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
