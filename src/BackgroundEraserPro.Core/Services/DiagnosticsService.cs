using BackgroundEraserPro.Core.Models;

namespace BackgroundEraserPro.Core.Services;

public sealed record SystemDiagnosticsInfo(
    string OsDescription,
    string Architecture,
    int LogicalProcessors,
    long TotalMemoryBytes,
    long ProcessWorkingSetBytes,
    bool IsLowMemoryRecommended,
    string RecommendedAiModelId,
    int RecommendedBatchConcurrency,
    string DotNetVersion);

public interface IDiagnosticsService
{
    SystemDiagnosticsInfo GetSystemInfo();
    string GetPrivacySummary();
}

public sealed class DiagnosticsService : IDiagnosticsService
{
    public SystemDiagnosticsInfo GetSystemInfo()
    {
        var gcInfo = GC.GetGCMemoryInfo();
        long totalRam = gcInfo.TotalAvailableMemoryBytes;
        long workingSet = Environment.WorkingSet;
        bool lowRam = totalRam > 0 && totalRam <= 6L * 1024 * 1024 * 1024;
        string recModel = lowRam ? "u2netp" : (totalRam >= 14L * 1024 * 1024 * 1024 ? "isnet-general" : "u2netp");
        int recConc = lowRam ? 1 : Math.Clamp(Environment.ProcessorCount / 2, 1, 3);

        return new SystemDiagnosticsInfo(
            OsDescription: System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            Architecture: System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
            LogicalProcessors: Environment.ProcessorCount,
            TotalMemoryBytes: totalRam,
            ProcessWorkingSetBytes: workingSet,
            IsLowMemoryRecommended: lowRam,
            RecommendedAiModelId: recModel,
            RecommendedBatchConcurrency: recConc,
            DotNetVersion: Environment.Version.ToString());
    }

    public string GetPrivacySummary() =>
        $"{AppIdentity.ApplicationName} processes every image locally on your computer.\n" +
        "• Zero image uploads or cloud API calls.\n" +
        "• Zero telemetry, analytics, ads, or third-party tracking SDKs.\n" +
        "• Zero accounts, logins, or subscriptions.\n" +
        "• Local SQLite stores only metadata (filenames, output paths, timestamps, dimensions, settings) — never image pixel contents.\n" +
        "• AI models are never downloaded silently; you stay in full control of local .onnx files.";
}
