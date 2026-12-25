namespace BackgroundEraserPro.Core.Models;

/// <summary>
/// Serialized local project format (.bep). Stores original image reference and
/// editing parameters plus optional external mask sidecar — never duplicates the
/// full original image bytes inside the JSON file.
/// </summary>
public sealed class ProjectDocument
{
    public string SchemaVersion { get; set; } = "1.0";
    public string AppIdentityName { get; set; } = AppIdentity.PackageIdentityName;
    public string ProjectName { get; set; } = "Untitled Project";
    public string SourceImagePath { get; set; } = string.Empty;
    public string? MaskSidecarFileName { get; set; }
    public string? SourceSha256 { get; set; }
    public int OriginalWidth { get; set; }
    public int OriginalHeight { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastModifiedAt { get; set; } = DateTimeOffset.UtcNow;
    public string LastActivePage { get; set; } = nameof(NavigationPage.BackgroundRemover);
    public ProjectTransformState Transform { get; set; } = new();
    public ProjectAdjustmentState Adjustments { get; set; } = new();
    public ProjectEdgeState EdgeRefinement { get; set; } = new();
    public ProjectBackgroundState Background { get; set; } = new();
    public ProjectExportState Export { get; set; } = new();
}

public sealed class ProjectTransformState
{
    public int RotationDegrees { get; set; }
    public bool FlipHorizontal { get; set; }
    public bool FlipVertical { get; set; }
    public int? CropX { get; set; }
    public int? CropY { get; set; }
    public int? CropWidth { get; set; }
    public int? CropHeight { get; set; }
    public int? TargetWidth { get; set; }
    public int? TargetHeight { get; set; }
}

public sealed class ProjectAdjustmentState
{
    public float Brightness { get; set; } // -1..1
    public float Contrast { get; set; }   // -1..1
    public float Saturation { get; set; } // -1..1
    public float Exposure { get; set; }   // -2..2 EV
}

public sealed class ProjectEdgeState
{
    public float SmoothRadius { get; set; }
    public float FeatherRadius { get; set; }
    public int ExpandContractPixels { get; set; }
    public float DecontaminateStrength { get; set; }
    public float FringeRemovalStrength { get; set; }
    public float MaskBlurRadius { get; set; }
    public float MaskContrast { get; set; }
    public float MaskThreshold { get; set; } // 0 = disabled
    public bool HairRefinementEnabled { get; set; }
}

public sealed class ProjectBackgroundState
{
    public BackgroundMode Mode { get; set; } = BackgroundMode.Transparent;
    public string PrimaryColorHex { get; set; } = "#FFFFFF";
    public string SecondaryColorHex { get; set; } = "#0D7CFF";
    public float GradientAngleDegrees { get; set; } = 135f;
    public string? BackgroundImagePath { get; set; }
    public BackgroundImageFit ImageFit { get; set; } = BackgroundImageFit.Fill;
    public float BackgroundBlurRadius { get; set; }
    public float ForegroundOffsetX { get; set; }
    public float ForegroundOffsetY { get; set; }
    public float ForegroundScale { get; set; } = 1.0f;
    public bool ProductModeEnabled { get; set; }
    public int ProductPaddingPixels { get; set; } = 32;
    public bool SoftShadowEnabled { get; set; }
    public float ShadowIntensity { get; set; } = 0.35f;
    public float ShadowBlur { get; set; } = 18f;
    public ProductAlignment ProductAlignment { get; set; } = ProductAlignment.Center;
    public int? CustomCanvasWidth { get; set; }
    public int? CustomCanvasHeight { get; set; }
}

public sealed class ProjectExportState
{
    public ExportImageFormat Format { get; set; } = ExportImageFormat.Png;
    public int Quality { get; set; } = 92;
    public string FallbackBackgroundHex { get; set; } = "#FFFFFF";
    public bool StripMetadata { get; set; }
    public string OutputDirectory { get; set; } = string.Empty;
    public string OutputFileNameSuffix { get; set; } = "_nobg";
}
