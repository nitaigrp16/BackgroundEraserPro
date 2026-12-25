using BackgroundEraserPro.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace BackgroundEraserPro.Core.ONNX;

public sealed record ActiveSessionInfo(
    InferenceSession Session,
    string ActiveProviderName,
    bool UsedFallbackToCpu);

public interface IOnnxSessionFactory
{
    ActiveSessionInfo CreateSession(string modelPath, OnnxExecutionProvider preferredProvider, int cpuThreadLimit = 0);
}

/// <summary>
/// Creates ONNX Runtime InferenceSessions with bounded CPU threads, memory-efficient
/// options, and automatic graceful fallback to CPU execution provider.
/// </summary>
public sealed class OnnxSessionFactory : IOnnxSessionFactory
{
    private readonly ILogger<OnnxSessionFactory>? _logger;

    public OnnxSessionFactory(ILogger<OnnxSessionFactory>? logger = null)
    {
        _logger = logger;
    }

    public ActiveSessionInfo CreateSession(string modelPath, OnnxExecutionProvider preferredProvider, int cpuThreadLimit = 0)
    {
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            throw new AppErrorException(
                AppErrorCode.MissingAiModel,
                $"AI model file not found: {modelPath}",
                "Import a compatible ONNX model in Automatic AI Removal → Model Setup.");

        int safeThreads = cpuThreadLimit > 0
            ? Math.Clamp(cpuThreadLimit, 1, Environment.ProcessorCount)
            : Math.Clamp(Environment.ProcessorCount - 1, 1, 4);

        var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_EXTENDED,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            IntraOpNumThreads = safeThreads,
            InterOpNumThreads = 1,
            EnableCpuMemArena = true,
            EnableMemoryPattern = true
        };

        string providerUsed = "CPU";
        bool usedFallback = false;

        if (preferredProvider is OnnxExecutionProvider.DirectMlAutoFallback or OnnxExecutionProvider.Auto)
        {
            // DirectML is only available when running on Windows with DirectML NuGet runtime present.
            // Try cleanly via reflection if compiled/installed; otherwise fall back silently to CPU.
            if (OperatingSystem.IsWindows() && TryAppendDirectMl(options))
            {
                providerUsed = "DirectML (GPU)";
            }
            else
            {
                usedFallback = true;
                providerUsed = "CPU (Fallback)";
                _logger?.LogInformation("Hardware GPU provider unavailable; falling back to CPU execution provider ({Threads} threads).", safeThreads);
            }
        }

        try
        {
            var session = new InferenceSession(modelPath, options);
            return new ActiveSessionInfo(session, providerUsed, usedFallback);
        }
        catch (Exception ex) when (providerUsed != "CPU" && providerUsed != "CPU (Fallback)")
        {
            _logger?.LogWarning(ex, "GPU session initialization failed; retrying with CPU fallback.");
            options.Dispose();
            var cpuOpts = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_EXTENDED,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                IntraOpNumThreads = safeThreads,
                InterOpNumThreads = 1
            };
            var session = new InferenceSession(modelPath, cpuOpts);
            return new ActiveSessionInfo(session, "CPU (Fallback)", true);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or InvalidDataException)
        {
            options.Dispose();
            throw new AppErrorException(
                AppErrorCode.InvalidAiModel,
                $"Invalid or incompatible ONNX model '{Path.GetFileName(modelPath)}': {ex.Message}",
                "Replace the file with a verified U-2-Net, IS-Net, MODNet, or BiRefNet ONNX model.",
                ex);
        }
    }

    private static bool TryAppendDirectMl(SessionOptions options)
    {
        try
        {
            var method = typeof(SessionOptions).GetMethod("AppendExecutionProvider_DML", [typeof(int)]);
            if (method is null) return false;
            method.Invoke(options, [0]);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
