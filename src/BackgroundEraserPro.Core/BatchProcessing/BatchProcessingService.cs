using BackgroundEraserPro.Core.BackgroundRemoval;
using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.Export;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.Core.Segmentation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BackgroundEraserPro.Core.BatchProcessing;

public enum BatchProcessingMode
{
    CornerColorAutoRemove,
    AutomaticAi,
    ConvertAndExportOnly,
    ReplaceBackgroundSolid,
    ProductPhotoWhite
}

public sealed partial class BatchItem : ObservableObject
{
    public string SourcePath { get; init; } = string.Empty;
    public string FileName => Path.GetFileName(SourcePath);

    [ObservableProperty] private ProcessingStatus _status = ProcessingStatus.Pending;
    [ObservableProperty] private int _progressPercent;
    [ObservableProperty] private string? _outputPath;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private long _outputSizeBytes;
    [ObservableProperty] private int _width;
    [ObservableProperty] private int _height;
}

public sealed class BatchJobOptions
{
    public BatchProcessingMode Mode { get; set; } = BatchProcessingMode.CornerColorAutoRemove;
    public string? AiModelPath { get; set; }
    public OnnxExecutionProvider ExecutionProvider { get; set; } = OnnxExecutionProvider.Cpu;
    public int CpuThreadLimit { get; set; }
    public float ColorTolerance { get; set; } = 22f;
    public float FeatherRadius { get; set; } = 1.0f;
    public ExportImageFormat OutputFormat { get; set; } = ExportImageFormat.Png;
    public string OutputDirectory { get; set; } = string.Empty;
    public string FileNameSuffix { get; set; } = "_nobg";
    public int Quality { get; set; } = 92;
    public string BackgroundHex { get; set; } = "#FFFFFF";
    public ConflictResolution ConflictResolution { get; set; } = ConflictResolution.AutoRename;
    public int MaxConcurrency { get; set; } = 2;
    public int MaxWorkingDimension { get; set; } = 8192;
    public ProjectEdgeState? EdgeRefinement { get; set; }
    public ProjectBackgroundState? BackgroundState { get; set; }
}

public sealed record BatchProgressSnapshot(
    int Total,
    int Completed,
    int Processing,
    int Failed,
    int Cancelled,
    int Remaining,
    string CurrentFileName,
    double OverallPercent,
    bool IsPaused);

public interface IBatchProcessingService
{
    Task<IReadOnlyList<BatchItem>> ProcessAsync(
        IReadOnlyList<BatchItem> items,
        BatchJobOptions options,
        IProgress<BatchProgressSnapshot>? progress = null,
        CancellationToken ct = default);
    void Pause();
    void Resume();
    bool IsPaused { get; }
}

/// <summary>
/// Memory-safe bounded-concurrency batch processor. Loads, processes, exports, and
/// immediately disposes each image document so hundreds of high-resolution photos
/// never accumulate in RAM simultaneously. Supports Pause, Resume, Cancel, and Retry.
/// </summary>
public sealed class BatchProcessingService : IBatchProcessingService
{
    private readonly IImageLoader _loader;
    private readonly IManualRemovalService _manualRemoval;
    private readonly IBackgroundSegmentationService _aiSegmentation;
    private readonly IEdgeRefinementService _edgeService;
    private readonly IExportService _exportService;
    private readonly ManualResetEventSlim _pauseGate = new(initialState: true);

    public bool IsPaused => !_pauseGate.IsSet;

    public BatchProcessingService(
        IImageLoader loader,
        IManualRemovalService manualRemoval,
        IBackgroundSegmentationService aiSegmentation,
        IEdgeRefinementService edgeService,
        IExportService exportService)
    {
        _loader = loader;
        _manualRemoval = manualRemoval;
        _aiSegmentation = aiSegmentation;
        _edgeService = edgeService;
        _exportService = exportService;
    }

    public void Pause() => _pauseGate.Reset();
    public void Resume() => _pauseGate.Set();

    public async Task<IReadOnlyList<BatchItem>> ProcessAsync(
        IReadOnlyList<BatchItem> items,
        BatchJobOptions options,
        IProgress<BatchProgressSnapshot>? progress = null,
        CancellationToken ct = default)
    {
        _pauseGate.Set();
        int total = items.Count;
        int concurrency = Math.Clamp(options.MaxConcurrency, 1, Math.Max(1, Math.Min(4, Environment.ProcessorCount)));
        if (options.Mode == BatchProcessingMode.AutomaticAi)
            concurrency = 1; // Serializes ONNX model inference safely to stay within 4–8 GB RAM

        int completed = 0, processing = 0, failed = 0, cancelled = 0;
        string currentFile = string.Empty;
        var gate = new SemaphoreSlim(concurrency, concurrency);

        void Report()
        {
            int c = Volatile.Read(ref completed);
            int p = Volatile.Read(ref processing);
            int f = Volatile.Read(ref failed);
            int x = Volatile.Read(ref cancelled);
            int rem = Math.Max(0, total - c - p - f - x);
            double pct = total == 0 ? 100 : (c + f + x) * 100.0 / total;
            progress?.Report(new BatchProgressSnapshot(total, c, p, f, x, rem, currentFile, pct, IsPaused));
        }

        // Only process Pending or Failed (supports retrying failed items cleanly)
        var pendingItems = items.Where(i => i.Status is ProcessingStatus.Pending or ProcessingStatus.Failed or ProcessingStatus.Cancelled).ToList();
        foreach (var item in pendingItems)
        {
            item.Status = ProcessingStatus.Pending;
            item.ProgressPercent = 0;
            item.ErrorMessage = null;
        }
        Report();

        var tasks = pendingItems.Select(async item =>
        {
            try
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                item.Status = ProcessingStatus.Cancelled;
                Interlocked.Increment(ref cancelled);
                Report();
                return;
            }

            try
            {
                // Cooperative pause gate between items
                await Task.Run(() => _pauseGate.Wait(ct), ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();

                currentFile = item.FileName;
                item.Status = ProcessingStatus.Processing;
                item.ProgressPercent = 10;
                Interlocked.Increment(ref processing);
                Report();

                using var doc = await _loader.LoadAsync(item.SourcePath, options.MaxWorkingDimension, ct).ConfigureAwait(false);
                item.Width = doc.Width;
                item.Height = doc.Height;
                item.ProgressPercent = 30;

                switch (options.Mode)
                {
                    case BatchProcessingMode.CornerColorAutoRemove:
                    {
                        var corners = new (int X, int Y)[]
                        {
                            (0, 0),
                            (doc.Width - 1, 0),
                            (0, doc.Height - 1),
                            (doc.Width - 1, doc.Height - 1)
                        };
                        var magicOpts = new MagicEraserOptions(options.ColorTolerance, Contiguous: true, options.FeatherRadius, SmoothEdges: true);
                        foreach (var (cx, cy) in corners)
                        {
                            ct.ThrowIfCancellationRequested();
                            if (doc.Mask[cx, cy] > 10)
                                _manualRemoval.ApplyMagicEraser(doc, cx, cy, magicOpts);
                        }
                        break;
                    }

                    case BatchProcessingMode.AutomaticAi:
                        await _aiSegmentation.RemoveBackgroundAsync(
                            doc,
                            options.AiModelPath ?? string.Empty,
                            preferredProvider: options.ExecutionProvider,
                            cpuThreadLimit: options.CpuThreadLimit,
                            refineEdges: true,
                            ct: ct).ConfigureAwait(false);
                        break;

                    case BatchProcessingMode.ReplaceBackgroundSolid:
                        doc.Background = new ProjectBackgroundState
                        {
                            Mode = BackgroundMode.SolidColor,
                            PrimaryColorHex = options.BackgroundHex
                        };
                        break;

                    case BatchProcessingMode.ProductPhotoWhite:
                        doc.Background = new ProjectBackgroundState
                        {
                            Mode = BackgroundMode.SolidColor,
                            PrimaryColorHex = "#FFFFFF",
                            ProductModeEnabled = true,
                            ProductPaddingPixels = 32,
                            SoftShadowEnabled = true,
                            ShadowIntensity = 0.30f,
                            ShadowBlur = 16f
                        };
                        break;

                    case BatchProcessingMode.ConvertAndExportOnly:
                        break;
                }

                if (options.EdgeRefinement is not null)
                {
                    _edgeService.ApplyRefinementToDocument(doc, options.EdgeRefinement);
                }

                if (options.BackgroundState is not null)
                {
                    doc.Background = options.BackgroundState;
                }

                item.ProgressPercent = 75;
                ct.ThrowIfCancellationRequested();

                RgbColor.TryParseHex(options.BackgroundHex, out var matteColor);
                var exportOpts = new ExportOptions
                {
                    Format = options.OutputFormat,
                    OutputDirectory = options.OutputDirectory,
                    FileNameWithoutExtension = Path.GetFileNameWithoutExtension(item.SourcePath) + options.FileNameSuffix,
                    Quality = options.Quality,
                    JpegMatteColor = matteColor,
                    AllowDefaultWhiteMatte = true,
                    ConflictResolution = options.ConflictResolution,
                    ProtectSourceFile = true
                };

                var result = await _exportService.ExportDocumentAsync(doc, exportOpts, ct: ct).ConfigureAwait(false);
                item.OutputPath = result.OutputPath;
                item.OutputSizeBytes = result.FileSizeBytes;
                item.Width = result.Width;
                item.Height = result.Height;
                item.ProgressPercent = 100;
                item.Status = ProcessingStatus.Completed;
                Interlocked.Increment(ref completed);
            }
            catch (OperationCanceledException)
            {
                item.Status = ProcessingStatus.Cancelled;
                item.ErrorMessage = "Cancelled by user.";
                Interlocked.Increment(ref cancelled);
            }
            catch (AppErrorException ex) when (ex.Code == AppErrorCode.Cancelled)
            {
                item.Status = ProcessingStatus.Cancelled;
                item.ErrorMessage = ex.Message;
                Interlocked.Increment(ref cancelled);
            }
            catch (Exception ex)
            {
                item.Status = ProcessingStatus.Failed;
                item.ErrorMessage = ex.Message;
                Interlocked.Increment(ref failed);
            }
            finally
            {
                if (Volatile.Read(ref processing) > 0)
                    Interlocked.Decrement(ref processing);
                gate.Release();
                Report();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return items;
    }
}
