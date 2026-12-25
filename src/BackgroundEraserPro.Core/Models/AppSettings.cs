namespace BackgroundEraserPro.Core.Models;

public sealed record RgbColor(byte R, byte G, byte B, byte A = 255)
{
    public static readonly RgbColor White = new(255, 255, 255, 255);
    public static readonly RgbColor Black = new(0, 0, 0, 255);
    public static readonly RgbColor Transparent = new(0, 0, 0, 0);
    public static readonly RgbColor Red = new(229, 57, 53, 255);
    public static readonly RgbColor Blue = new(13, 124, 255, 255);
    public static readonly RgbColor Green = new(46, 160, 67, 255);
    public static readonly RgbColor Gold = new(255, 210, 30, 255);

    public string ToHex(bool includeAlpha = false) =>
        includeAlpha ? $"#{A:X2}{R:X2}{G:X2}{B:X2}" : $"#{R:X2}{G:X2}{B:X2}";

    public static bool TryParseHex(string? hex, out RgbColor color)
    {
        color = White;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var s = hex.Trim().TrimStart('#');
        if (s.Length == 3)
        {
            s = $"{s[0]}{s[0]}{s[1]}{s[1]}{s[2]}{s[2]}";
        }
        if (s.Length == 6 &&
            byte.TryParse(s[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            color = new RgbColor(r, g, b, 255);
            return true;
        }
        if (s.Length == 8 &&
            byte.TryParse(s[0..2], System.Globalization.NumberStyles.HexNumber, null, out var a) &&
            byte.TryParse(s[2..4], System.Globalization.NumberStyles.HexNumber, null, out var r8) &&
            byte.TryParse(s[4..6], System.Globalization.NumberStyles.HexNumber, null, out var g8) &&
            byte.TryParse(s[6..8], System.Globalization.NumberStyles.HexNumber, null, out var b8))
        {
            color = new RgbColor(r8, g8, b8, a);
            return true;
        }
        return false;
    }
}

public sealed class AppSettings
{
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;
    public string Language { get; set; } = "en";
    public ExportImageFormat DefaultExportFormat { get; set; } = ExportImageFormat.Png;
    public string DefaultOutputDirectory { get; set; } = string.Empty;
    public int DefaultJpegQuality { get; set; } = 92;
    public int DefaultWebpQuality { get; set; } = 90;
    public string DefaultJpegBackgroundHex { get; set; } = "#FFFFFF";
    public BackgroundMode DefaultBackgroundMode { get; set; } = BackgroundMode.Transparent;
    public string AiModelsDirectory { get; set; } = string.Empty;
    public string SelectedAiModelId { get; set; } = "u2netp";
    public OnnxExecutionProvider PreferredExecutionProvider { get; set; } = OnnxExecutionProvider.Cpu;
    public int CpuThreadLimit { get; set; } = 0; // 0 = auto (safe bounded)
    public int MaxBatchConcurrency { get; set; } = 2;
    public int MemoryLimitMegabytes { get; set; } = 1024;
    public int UndoHistoryLimitMegabytes { get; set; } = 256;
    public int UndoMaxSteps { get; set; } = 30;
    public bool StripMetadataByDefault { get; set; } = false;
    public bool ShowNotifications { get; set; } = true;
    public bool PrivacyConfirmExternalOpen { get; set; } = true;
    public bool LowMemoryMode { get; set; } = false;
    public int MaxWorkingImageDimension { get; set; } = 8192;
    public ConflictResolution DefaultBatchConflictResolution { get; set; } = ConflictResolution.AutoRename;
}
