namespace BackgroundEraserPro.Core.Models;

public sealed class AppErrorException : Exception
{
    public AppErrorCode Code { get; }
    public string RecoverySuggestion { get; }

    public AppErrorException(AppErrorCode code, string message, string recoverySuggestion, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        RecoverySuggestion = recoverySuggestion;
    }
}

public sealed class HistoryRecord
{
    public long Id { get; set; }
    public DateTimeOffset ProcessedAt { get; set; } = DateTimeOffset.UtcNow;
    public string SourceFileName { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string OutputFileName { get; set; } = string.Empty;
    public string OutputPath { get; set; } = string.Empty;
    public ProcessingMethod Method { get; set; }
    public string OutputFormat { get; set; } = "PNG";
    public int Width { get; set; }
    public int Height { get; set; }
    public long OutputSizeBytes { get; set; }
    public ProcessingStatus Status { get; set; }
    public string? ErrorMessage { get; set; }
    public string? SettingsJson { get; set; }
}

public sealed class LibraryItem
{
    public long Id { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public long FileSizeBytes { get; set; }
    public bool HasAlpha { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastOpenedAt { get; set; }
    public string? Tags { get; set; }
}

public sealed class RecentProjectEntry
{
    public long Id { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string ProjectPath { get; set; } = string.Empty;
    public string SourceImagePath { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTimeOffset LastModifiedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool SourceExists { get; set; } = true;
}

public sealed class DashboardStats
{
    public int TotalProcessed { get; set; }
    public int CompletedCount { get; set; }
    public int FailedCount { get; set; }
    public int AiProcessedCount { get; set; }
    public int ManualProcessedCount { get; set; }
    public int BatchProcessedCount { get; set; }
    public int TotalProjects { get; set; }
    public int TotalLibraryImages { get; set; }
    public long TotalOutputBytes { get; set; }
}
