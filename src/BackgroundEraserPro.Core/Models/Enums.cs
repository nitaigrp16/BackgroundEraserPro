namespace BackgroundEraserPro.Core.Models;

public enum AppThemeMode
{
    System,
    Dark,
    Light
}

public enum NavigationPage
{
    Dashboard,
    BackgroundRemover,
    ManualEraser,
    AutomaticAiRemoval,
    BatchProcessing,
    BackgroundEditor,
    EdgeRefinement,
    ImageLibrary,
    RecentProjects,
    ProcessingHistory,
    Settings,
    HelpAndSupport,
    About
}

public enum ProcessingMethod
{
    ManualBrush,
    MagicEraser,
    ColorRange,
    AutomaticAi,
    EdgeRefined,
    BackgroundReplaced,
    ProductPhoto,
    ImageEdit,
    Batch
}

public enum SupportedImageFormat
{
    Png,
    Jpg,
    Jpeg,
    Webp,
    Bmp,
    Tiff,
    Gif,
    Ico
}

public enum ExportImageFormat
{
    Png,
    Jpg,
    Jpeg,
    Webp,
    Bmp,
    Tiff
}

public enum ManualToolType
{
    None,
    EraserBrush,
    RestoreBrush,
    MagicEraser,
    ColorPicker,
    Pan
}

public enum BackgroundMode
{
    Transparent,
    SolidColor,
    LinearGradient,
    RadialGradient,
    Image
}

public enum BackgroundImageFit
{
    Fill,
    Fit,
    Stretch,
    Center
}

public enum ProductAlignment
{
    Center,
    TopCenter,
    BottomCenter,
    CenterLeft,
    CenterRight
}

public enum ProcessingStatus
{
    Pending,
    Processing,
    Paused,
    Completed,
    Failed,
    Cancelled
}

public enum ConflictResolution
{
    AutoRename,
    Skip,
    Overwrite
}

public enum OnnxExecutionProvider
{
    Cpu,
    DirectMlAutoFallback,
    Auto
}

public enum AppErrorCode
{
    Unknown,
    UnsupportedFormat,
    CorruptedImage,
    MissingSourceImage,
    MissingAiModel,
    InvalidAiModel,
    InferenceFailed,
    InsufficientMemory,
    InsufficientDiskSpace,
    AccessDenied,
    InvalidExportDirectory,
    EncodingFailed,
    TransparencyLossWarning,
    Cancelled
}
