using System.Diagnostics;
using BackgroundEraserPro.Core.AI;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.Core.ONNX;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace BackgroundEraserPro.Core.Segmentation;

public sealed record SegmentationProgress(int Percent, string Stage);

public sealed record SegmentationResult(
    AlphaMask ForegroundMask,
    string ModelId,
    string ModelName,
    string ExecutionProviderUsed,
    bool UsedCpuFallback,
    TimeSpan Elapsed,
    int InferenceWidth,
    int InferenceHeight,
    double ForegroundCoverageRatio);

public interface IBackgroundSegmentationService : IDisposable
{
    Task<SegmentationResult> SegmentAsync(
        SKBitmap image,
        string modelPath,
        ModelDescriptor? descriptor = null,
        OnnxExecutionProvider preferredProvider = OnnxExecutionProvider.Cpu,
        int cpuThreadLimit = 0,
        bool refineEdges = true,
        IProgress<SegmentationProgress>? progress = null,
        CancellationToken ct = default);

    Task<SegmentationResult> RemoveBackgroundAsync(
        ImageDocument doc,
        string modelPath,
        ModelDescriptor? descriptor = null,
        OnnxExecutionProvider preferredProvider = OnnxExecutionProvider.Cpu,
        int cpuThreadLimit = 0,
        bool refineEdges = true,
        IProgress<SegmentationProgress>? progress = null,
        CancellationToken ct = default);

    void ReleaseCachedSession();
}

/// <summary>
/// Genuine offline ONNX Runtime image segmentation engine.
/// Preprocesses input images into normalized float32 tensors, runs local inference
/// with cancellation support, extracts/normalizes the foreground alpha mask, and
/// scales smoothly back to full image resolution. Never uploads images or calls cloud APIs.
/// </summary>
public sealed class OnnxBackgroundSegmentationService : IBackgroundSegmentationService
{
    private readonly IOnnxSessionFactory _sessionFactory;
    private readonly ILogger<OnnxBackgroundSegmentationService>? _logger;
    private readonly SemaphoreSlim _inferenceLock = new(1, 1);

    private string? _cachedModelPath;
    private OnnxExecutionProvider _cachedProvider;
    private int _cachedThreads;
    private ActiveSessionInfo? _cachedSession;
    private bool _disposed;

    public OnnxBackgroundSegmentationService(
        IOnnxSessionFactory sessionFactory,
        ILogger<OnnxBackgroundSegmentationService>? logger = null)
    {
        _sessionFactory = sessionFactory;
        _logger = logger;
    }

    public async Task<SegmentationResult> RemoveBackgroundAsync(
        ImageDocument doc,
        string modelPath,
        ModelDescriptor? descriptor = null,
        OnnxExecutionProvider preferredProvider = OnnxExecutionProvider.Cpu,
        int cpuThreadLimit = 0,
        bool refineEdges = true,
        IProgress<SegmentationProgress>? progress = null,
        CancellationToken ct = default)
    {
        var result = await SegmentAsync(
            doc.SourceBitmap, modelPath, descriptor, preferredProvider, cpuThreadLimit, refineEdges, progress, ct)
            .ConfigureAwait(false);

        var before = doc.Mask.Clone();
        doc.Mask.CopyFrom(result.ForegroundMask);
        var delta = AlphaMask.CreateDelta(before, doc.Mask, $"AI Background Removal ({result.ModelName})");
        if (delta is not null)
        {
            doc.History.Record(new MaskDeltaHistoryEntry(doc.Mask, delta));
            doc.IsDirty = true;
        }
        return result;
    }

    public async Task<SegmentationResult> SegmentAsync(
        SKBitmap image,
        string modelPath,
        ModelDescriptor? descriptor = null,
        OnnxExecutionProvider preferredProvider = OnnxExecutionProvider.Cpu,
        int cpuThreadLimit = 0,
        bool refineEdges = true,
        IProgress<SegmentationProgress>? progress = null,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (image is null || image.Width <= 0 || image.Height <= 0)
            throw new AppErrorException(
                AppErrorCode.CorruptedImage,
                "Invalid image supplied to AI segmentation engine.",
                "Load a valid image before running Automatic AI Removal.");

        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            throw new AppErrorException(
                AppErrorCode.MissingAiModel,
                "No local ONNX AI model is installed or selected.",
                "Open Automatic AI Removal → Model Setup to import a commercially compatible .onnx model (e.g., u2netp.onnx). Manual background removal remains fully available offline.");

        var profile = descriptor ?? ModelCatalog.MatchByFileName(modelPath);
        bool lockAcquired = false;
        try
        {
            await _inferenceLock.WaitAsync(ct).ConfigureAwait(false);
            lockAcquired = true;
            return await Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                ct.ThrowIfCancellationRequested();

                progress?.Report(new SegmentationProgress(10, "Loading local AI model..."));
                var active = GetOrCreateSession(modelPath, preferredProvider, cpuThreadLimit);
                var session = active.Session;

                var inputMeta = session.InputMetadata.First();
                string inputName = inputMeta.Key;
                int[] dims = inputMeta.Value.Dimensions;
                bool isNhwc = dims.Length == 4 && dims[3] == 3 && dims[1] != 3;

                int modelW = profile.InputWidth;
                int modelH = profile.InputHeight;
                if (isNhwc)
                {
                    if (dims[1] > 0) modelH = dims[1];
                    if (dims[2] > 0) modelW = dims[2];
                }
                else
                {
                    if (dims.Length == 4 && dims[2] > 0) modelH = dims[2];
                    if (dims.Length == 4 && dims[3] > 0) modelW = dims[3];
                }

                ct.ThrowIfCancellationRequested();
                progress?.Report(new SegmentationProgress(30, $"Preprocessing image ({modelW}×{modelH})..."));
                var inputTensor = PreprocessImage(image, modelW, modelH, profile.Mean, profile.Std, isNhwc);

                ct.ThrowIfCancellationRequested();
                progress?.Report(new SegmentationProgress(55, $"Running offline inference ({active.ActiveProviderName})..."));

                using var runOptions = new RunOptions();
                using var cancelReg = ct.Register(() =>
                {
                    try { runOptions.Terminate = true; } catch { /* ignore */ }
                });

                using var results = session.Run(
                    [NamedOnnxValue.CreateFromTensor(inputName, inputTensor)],
                    session.OutputMetadata.Keys.Take(1).ToArray(),
                    runOptions);

                ct.ThrowIfCancellationRequested();
                progress?.Report(new SegmentationProgress(80, "Generating and refining alpha mask..."));

                var outputTensor = results.First().AsTensor<float>();
                var rawMask = ExtractMaskFromTensor(outputTensor, profile.ApplySigmoid, profile.NormalizeMinMax);
                var upscaledMask = rawMask.ResizeBilinear(image.Width, image.Height);

                if (refineEdges)
                {
                    // Gentle smoothing reduces low-resolution aliasing artifacts from 320x320 saliency masks
                    upscaledMask = MaskOperations.GaussianBlur(upscaledMask, 0.8f);
                    upscaledMask = MaskOperations.ApplyContrastAndThreshold(upscaledMask, 0.12f, 0f);
                }

                sw.Stop();
                double coverage = upscaledMask.ComputeForegroundRatio();
                progress?.Report(new SegmentationProgress(100, $"Done in {sw.Elapsed.TotalSeconds:0.0}s ({active.ActiveProviderName})"));

                _logger?.LogInformation(
                    "ONNX segmentation completed in {ElapsedMs}ms using {Model} via {Provider} (fg ratio {Coverage:P1}).",
                    sw.ElapsedMilliseconds, profile.Id, active.ActiveProviderName, coverage);

                return new SegmentationResult(
                    upscaledMask,
                    profile.Id,
                    profile.DisplayName,
                    active.ActiveProviderName,
                    active.UsedFallbackToCpu,
                    sw.Elapsed,
                    modelW,
                    modelH,
                    coverage);
            }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw new AppErrorException(
                AppErrorCode.Cancelled,
                "Automatic AI background removal was cancelled.",
                "You can re-run AI removal or continue editing manually.");
        }
        catch (AppErrorException)
        {
            throw;
        }
        catch (OnnxRuntimeException ex) when (ct.IsCancellationRequested || ex.Message.Contains("Terminate", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppErrorException(
                AppErrorCode.Cancelled,
                "Automatic AI background removal was cancelled.",
                "You can re-run AI removal at any time.",
                ex);
        }
        catch (OutOfMemoryException ex)
        {
            ReleaseCachedSession();
            throw new AppErrorException(
                AppErrorCode.InsufficientMemory,
                "Not enough memory to run AI segmentation on this computer.",
                "Use the lightweight U-2-NetP model or switch to Manual Background Removal.",
                ex);
        }
        catch (Exception ex)
        {
            throw new AppErrorException(
                AppErrorCode.InferenceFailed,
                $"AI background removal failed: {ex.Message}",
                "Verify the model file is compatible or switch to Manual Background Removal.",
                ex);
        }
        finally
        {
            if (lockAcquired)
                _inferenceLock.Release();
        }
    }

    public static DenseTensor<float> PreprocessImage(
        SKBitmap source,
        int targetWidth,
        int targetHeight,
        float[] mean,
        float[] std,
        bool isNhwc = false)
    {
        var resizeInfo = new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var resized = source.Resize(resizeInfo, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            ?? throw new InvalidOperationException("Failed to resize input image for ONNX preprocessing.");

        var pixels = resized.GetPixelSpan();
        int hw = targetWidth * targetHeight;

        float m0 = mean.Length > 0 ? mean[0] : 0.485f;
        float m1 = mean.Length > 1 ? mean[1] : 0.456f;
        float m2 = mean.Length > 2 ? mean[2] : 0.406f;
        float s0 = std.Length > 0 && std[0] != 0 ? std[0] : 0.229f;
        float s1 = std.Length > 1 && std[1] != 0 ? std[1] : 0.224f;
        float s2 = std.Length > 2 && std[2] != 0 ? std[2] : 0.225f;

        if (isNhwc)
        {
            var tensor = new DenseTensor<float>([1, targetHeight, targetWidth, 3]);
            var buf = tensor.Buffer.Span;
            for (int i = 0; i < hw; i++)
            {
                int sp = i * 4;
                int dp = i * 3;
                buf[dp] = (pixels[sp] / 255f - m0) / s0;
                buf[dp + 1] = (pixels[sp + 1] / 255f - m1) / s1;
                buf[dp + 2] = (pixels[sp + 2] / 255f - m2) / s2;
            }
            return tensor;
        }
        else
        {
            var tensor = new DenseTensor<float>([1, 3, targetHeight, targetWidth]);
            var buf = tensor.Buffer.Span;
            int gOff = hw;
            int bOff = hw * 2;
            for (int i = 0; i < hw; i++)
            {
                int sp = i * 4;
                buf[i] = (pixels[sp] / 255f - m0) / s0;
                buf[gOff + i] = (pixels[sp + 1] / 255f - m1) / s1;
                buf[bOff + i] = (pixels[sp + 2] / 255f - m2) / s2;
            }
            return tensor;
        }
    }

    public static AlphaMask ExtractMaskFromTensor(Tensor<float> tensor, bool applySigmoid, bool normalizeMinMax)
    {
        var dims = tensor.Dimensions;
        int outH, outW;
        bool nhwc = false;
        if (dims.Length == 4)
        {
            if (dims[1] == 1 || dims[1] <= 4 && dims[3] > 4)
            {
                outH = dims[2];
                outW = dims[3];
            }
            else
            {
                nhwc = true;
                outH = dims[1];
                outW = dims[2];
            }
        }
        else if (dims.Length == 3)
        {
            outH = dims[1];
            outW = dims[2];
        }
        else if (dims.Length == 2)
        {
            outH = dims[0];
            outW = dims[1];
        }
        else
        {
            throw new InvalidOperationException($"Unsupported ONNX output tensor rank: {dims.Length}.");
        }

        var values = new float[outH * outW];
        float min = float.MaxValue, max = float.MinValue;
        for (int y = 0; y < outH; y++)
        {
            for (int x = 0; x < outW; x++)
            {
                float v = dims.Length switch
                {
                    4 when !nhwc => tensor[0, 0, y, x],
                    4 when nhwc => tensor[0, y, x, 0],
                    3 => tensor[0, y, x],
                    _ => tensor[y, x]
                };

                if (applySigmoid)
                    v = 1f / (1f + MathF.Exp(-Math.Clamp(v, -40f, 40f)));
                if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;

                values[y * outW + x] = v;
                if (v < min) min = v;
                if (v > max) max = v;
            }
        }

        var mask = new AlphaMask(outW, outH, 0);
        bool doMinMax = normalizeMinMax && (max - min) > 1e-5f;
        float invSpan = doMinMax ? 1f / (max - min) : 1f;

        for (int i = 0; i < values.Length; i++)
        {
            float v = doMinMax ? (values[i] - min) * invSpan : Math.Clamp(values[i], 0f, 1f);
            mask.Data[i] = Helpers.PixelMath.ClampByte(v * 255f);
        }
        return mask;
    }

    private ActiveSessionInfo GetOrCreateSession(string modelPath, OnnxExecutionProvider preferred, int cpuThreadLimit)
    {
        if (_cachedSession is not null &&
            string.Equals(_cachedModelPath, modelPath, StringComparison.OrdinalIgnoreCase) &&
            _cachedProvider == preferred &&
            _cachedThreads == cpuThreadLimit)
        {
            return _cachedSession;
        }

        ReleaseCachedSession();
        var created = _sessionFactory.CreateSession(modelPath, preferred, cpuThreadLimit);
        _cachedSession = created;
        _cachedModelPath = modelPath;
        _cachedProvider = preferred;
        _cachedThreads = cpuThreadLimit;
        return created;
    }

    public void ReleaseCachedSession()
    {
        if (_cachedSession is not null)
        {
            _cachedSession.Session.Dispose();
            _cachedSession = null;
            _cachedModelPath = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseCachedSession();
        _inferenceLock.Dispose();
    }
}
