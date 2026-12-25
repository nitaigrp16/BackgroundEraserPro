using BackgroundEraserPro.Core.AI;
using BackgroundEraserPro.Core.Data;
using BackgroundEraserPro.Core.Database;
using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.Core.ONNX;
using BackgroundEraserPro.Core.Segmentation;
using SkiaSharp;

namespace BackgroundEraserPro.Tests;

public sealed class AiAndPersistenceTests
{
    [Fact]
    public async Task Database_History_Library_Settings_And_Projects_WorkEndToEnd()
    {
        var dir = TestHelpers.CreateTempDir();
        try
        {
            var dbPath = Path.Combine(dir, "test.db");
            var settingsPath = Path.Combine(dir, "settings.json");
            var db = new SqliteDatabase(dbPath);
            await db.InitializeAsync();

            var history = new HistoryRepository(db);
            var lib = new LibraryRepository(db);
            var projSvc = new ProjectService(db);
            var settingsSvc = new SettingsService(settingsPath);

            // History + search + stats
            var id1 = await history.AddAsync(new HistoryRecord
            {
                SourceFileName = "shoe.jpg",
                SourcePath = "/tmp/shoe.jpg",
                OutputFileName = "shoe_nobg.png",
                OutputPath = "/tmp/shoe_nobg.png",
                Method = ProcessingMethod.AutomaticAi,
                OutputFormat = "PNG",
                Width = 1000,
                Height = 1000,
                OutputSizeBytes = 123456,
                Status = ProcessingStatus.Completed
            });
            await history.AddAsync(new HistoryRecord
            {
                SourceFileName = "mug.png",
                SourcePath = "/tmp/mug.png",
                OutputFileName = "mug_nobg.webp",
                OutputPath = "/tmp/mug_nobg.webp",
                Method = ProcessingMethod.ManualBrush,
                OutputFormat = "WEBP",
                Width = 800,
                Height = 800,
                OutputSizeBytes = 54321,
                Status = ProcessingStatus.Completed
            });

            var filtered = await history.QueryAsync(search: "shoe");
            Assert.Single(filtered);
            var stats = await history.GetStatsAsync();
            Assert.Equal(2, stats.TotalProcessed);
            Assert.Equal(1, stats.AiProcessedCount);
            Assert.Equal(1, stats.ManualProcessedCount);
            Assert.Equal(177777, stats.TotalOutputBytes);

            await history.DeleteAsync(id1);
            Assert.Single(await history.QueryAsync());

            // Library upsert (metadata only, no blob)
            await lib.UpsertAsync(new LibraryItem { FilePath = "/tmp/shoe.jpg", FileName = "shoe.jpg", Format = "JPEG", Width = 1000, Height = 1000, FileSizeBytes = 50000 });
            Assert.Single(await lib.QueryAsync(formatFilter: "JPEG"));

            // Settings persistence round-trip
            var s = await settingsSvc.LoadAsync();
            s.Theme = AppThemeMode.Light;
            s.Language = "bn";
            s.DefaultJpegQuality = 88;
            await settingsSvc.SaveAsync(s);

            var reloadedSvc = new SettingsService(settingsPath);
            var reloaded = await reloadedSvc.LoadAsync();
            Assert.Equal(AppThemeMode.Light, reloaded.Theme);
            Assert.Equal("bn", reloaded.Language);
            Assert.Equal(88, reloaded.DefaultJpegQuality);

            // Project .bep save/load + mask sidecar + missing source graceful flag
            var mask = new AlphaMask(64, 64, 255);
            mask[5, 5] = 0;
            var projPath = Path.Combine(dir, "sample.bep");
            await projSvc.SaveProjectAsync(projPath, new ProjectDocument
            {
                ProjectName = "Sample",
                SourceImagePath = Path.Combine(dir, "does_not_exist.png"),
                OriginalWidth = 64,
                OriginalHeight = 64
            }, mask);

            var (loadedProj, loadedMask, sourceExists) = await projSvc.LoadProjectAsync(projPath);
            Assert.Equal("Sample", loadedProj.ProjectName);
            Assert.False(sourceExists); // gracefully flagged!
            Assert.NotNull(loadedMask);
            Assert.Equal(0, loadedMask![5, 5]);
            Assert.Equal(255, loadedMask[32, 32]);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void OfficialIdentity_MatchesStoreManifestContract()
    {
        Assert.Equal("Background Eraser Pro", AppIdentity.ApplicationName);
        Assert.Equal("NitaiStudio.BackgroundEraserPro", AppIdentity.PackageIdentityName);
        Assert.Equal("CN=BEDDC7D9-ACD5-4D93-AEC9-C98C64F43592", AppIdentity.PackagePublisher);
        Assert.Equal("Nitai Studio", AppIdentity.PublisherDisplayName);
        Assert.Equal("NitaiStudio.BackgroundEraserPro_pd867tecq7eyy", AppIdentity.PackageFamilyName);
        Assert.Equal("S-1-15-2-4261075937-2491962776-2326571305-428341359-1840685011-3633689302-4287667648", AppIdentity.PackageSid);
        Assert.Equal("https://www.nitaistudio.org", AppIdentity.Website);
        Assert.Equal("support@nitaistudio.org", AppIdentity.SupportEmail);
    }

    [Fact]
    public void OnnxPreprocessing_And_InvalidMissingModelValidation_WorkProperly()
    {
        var factory = new OnnxSessionFactory();
        var mgr = new AiModelManager(factory);

        var missing = mgr.ValidateModelFile("/tmp/definitely_missing_12345.onnx");
        Assert.False(missing.IsValid);

        var dir = TestHelpers.CreateTempDir();
        try
        {
            var fake = Path.Combine(dir, "bad.onnx");
            File.WriteAllBytes(fake, new byte[2048]);
            var invalid = mgr.ValidateModelFile(fake);
            Assert.False(invalid.IsValid);

            using var bmp = TestHelpers.CreateSubjectOnSolidBg(100, 100);
            var nchw = OnnxBackgroundSegmentationService.PreprocessImage(bmp, 320, 320, [0.485f, 0.456f, 0.406f], [0.229f, 0.224f, 0.225f], isNhwc: false);
            Assert.Equal([1, 3, 320, 320], nchw.Dimensions.ToArray());

            var nhwc = OnnxBackgroundSegmentationService.PreprocessImage(bmp, 320, 320, [0.5f, 0.5f, 0.5f], [0.5f, 0.5f, 0.5f], isNhwc: true);
            Assert.Equal([1, 320, 320, 3], nhwc.Dimensions.ToArray());

            // Verify all built-in catalog models are MIT or Apache-2.0 (no CC BY-NC RMBG)
            Assert.All(ModelCatalog.BuiltInProfiles, p =>
                Assert.True(p.LicenseName.Contains("Apache", StringComparison.OrdinalIgnoreCase) ||
                            p.LicenseName.Contains("MIT", StringComparison.OrdinalIgnoreCase)));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task OnnxRealInference_WithU2NetP_ProducesValidForegroundAlphaMask_WhenModelAvailable()
    {
        var modelPath = Environment.GetEnvironmentVariable("BEP_TEST_ONNX_MODEL");
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
        {
            // Model not bundled in repo; real inference runs whenever BEP_TEST_ONNX_MODEL is provided.
            return;
        }

        var factory = new OnnxSessionFactory();
        var mgr = new AiModelManager(factory);
        var validation = mgr.ValidateModelFile(modelPath);
        Assert.True(validation.IsValid, validation.ValidationMessage);

        using var service = new OnnxBackgroundSegmentationService(factory);
        var showcasePath = "/home/antigravity/upload/939f22d6-f5cc-4432-904f-e4443e3f4fce/Background_Eraser_Pro_Showcase-umqw59.jpg";
        using var bmp = File.Exists(showcasePath) ? SKBitmap.Decode(showcasePath) : TestHelpers.CreateSubjectOnSolidBg(320, 320);

        var result = await service.SegmentAsync(
            bmp,
            modelPath,
            ModelCatalog.FindById("u2netp"),
            OnnxExecutionProvider.DirectMlAutoFallback, // verifies graceful CPU fallback on Linux too!
            cpuThreadLimit: 2,
            refineEdges: true);

        Assert.Equal(bmp.Width, result.ForegroundMask.Width);
        Assert.Equal(bmp.Height, result.ForegroundMask.Height);
        Assert.True(result.UsedCpuFallback);
        Assert.True(result.ForegroundCoverageRatio > 0.05 && result.ForegroundCoverageRatio < 0.99,
            $"Unexpected foreground coverage ratio: {result.ForegroundCoverageRatio}");

        // Cancellation test
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<AppErrorException>(async () =>
            await service.SegmentAsync(bmp, modelPath, ct: cts.Token));
    }
}
