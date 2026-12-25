namespace BackgroundEraserPro.Core.AI;

public sealed record ModelDescriptor(
    string Id,
    string DisplayName,
    string DefaultFileName,
    string Version,
    string LicenseName,
    string UpstreamRepository,
    string Description,
    long ApproximateSizeBytes,
    int InputWidth,
    int InputHeight,
    float[] Mean,
    float[] Std,
    bool ApplySigmoid,
    bool NormalizeMinMax,
    string RecommendedFor,
    string LicenseNotes,
    string? KnownSha256 = null);

public sealed record InstalledModelInfo(
    ModelDescriptor Descriptor,
    string FilePath,
    long FileSizeBytes,
    string Sha256Hash,
    bool IsValid,
    string? ValidationMessage,
    string InputTensorName,
    int[] InputShape,
    string OutputTensorName,
    int[] OutputShape,
    string? ProducerName,
    string? ModelVersion);

public static class ModelCatalog
{
    /// <summary>
    /// Commercially permissive (MIT / Apache-2.0) ONNX segmentation model profiles.
    /// Non-commercial models (such as BRIA RMBG-1.4/2.0/3.0 CC BY-NC 4.0) are intentionally excluded.
    /// Models are never downloaded silently.
    /// </summary>
    public static readonly IReadOnlyList<ModelDescriptor> BuiltInProfiles =
    [
        new ModelDescriptor(
            Id: "u2netp",
            DisplayName: "U-2-NetP (Fast, Lightweight)",
            DefaultFileName: "u2netp.onnx",
            Version: "1.0",
            LicenseName: "Apache License 2.0",
            UpstreamRepository: "https://github.com/xuebinqin/U-2-Net",
            Description: "Compact nested U-Net saliency segmentation model ideal for older CPUs and 4–8 GB RAM computers.",
            ApproximateSizeBytes: 4_574_861,
            InputWidth: 320,
            InputHeight: 320,
            Mean: [0.485f, 0.456f, 0.406f],
            Std: [0.229f, 0.224f, 0.225f],
            ApplySigmoid: false,
            NormalizeMinMax: true,
            RecommendedFor: "Everyday photos, low-RAM laptops, fast CPU batch jobs",
            LicenseNotes: "Upstream code and model architecture by Xuebin Qin et al. are Apache-2.0. Review AI_MODEL_INFORMATION.md regarding training dataset provenance before commercial bundling."),

        new ModelDescriptor(
            Id: "u2net",
            DisplayName: "U-2-Net (General Standard)",
            DefaultFileName: "u2net.onnx",
            Version: "1.0",
            LicenseName: "Apache License 2.0",
            UpstreamRepository: "https://github.com/xuebinqin/U-2-Net",
            Description: "Full nested U-Net model with stronger foreground separation than U-2-NetP on general objects.",
            ApproximateSizeBytes: 176_000_000,
            InputWidth: 320,
            InputHeight: 320,
            Mean: [0.485f, 0.456f, 0.406f],
            Std: [0.229f, 0.224f, 0.225f],
            ApplySigmoid: false,
            NormalizeMinMax: true,
            RecommendedFor: "General objects, products, animals on 8 GB+ RAM systems",
            LicenseNotes: "Apache License 2.0 (xuebinqin/U-2-Net)."),

        new ModelDescriptor(
            Id: "isnet-general",
            DisplayName: "IS-Net General (DIS High-Res)",
            DefaultFileName: "isnet-general-use.onnx",
            Version: "1.0",
            LicenseName: "Apache License 2.0",
            UpstreamRepository: "https://github.com/xuebinqin/DIS",
            Description: "High-resolution 1024×1024 Dichotomous Image Segmentation model delivering crisp silhouettes and fine borders.",
            ApproximateSizeBytes: 178_000_000,
            InputWidth: 1024,
            InputHeight: 1024,
            Mean: [0.5f, 0.5f, 0.5f],
            Std: [1.0f, 1.0f, 1.0f],
            ApplySigmoid: false,
            NormalizeMinMax: true,
            RecommendedFor: "Products, intricate edges, high-resolution cutouts (16 GB RAM recommended)",
            LicenseNotes: "Apache License 2.0 (xuebinqin/DIS)."),

        new ModelDescriptor(
            Id: "modnet",
            DisplayName: "MODNet (Portrait Matting)",
            DefaultFileName: "modnet.onnx",
            Version: "1.0",
            LicenseName: "Apache License 2.0",
            UpstreamRepository: "https://github.com/ZHKKKe/MODNet",
            Description: "Trimap-free portrait matting model tuned for people and hair strands.",
            ApproximateSizeBytes: 25_900_000,
            InputWidth: 512,
            InputHeight: 512,
            Mean: [0.5f, 0.5f, 0.5f],
            Std: [0.5f, 0.5f, 0.5f],
            ApplySigmoid: false,
            NormalizeMinMax: false,
            RecommendedFor: "Headshots, portraits, ID photos, hair edges",
            LicenseNotes: "Apache License 2.0 (ZHKKKe/MODNet; repository GIF files excluded)."),

        new ModelDescriptor(
            Id: "birefnet-general",
            DisplayName: "BiRefNet (Fine Detail, MIT)",
            DefaultFileName: "birefnet-general.onnx",
            Version: "1.0",
            LicenseName: "MIT License",
            UpstreamRepository: "https://github.com/ZhengPeng7/BiRefNet",
            Description: "Bilateral reference segmentation model providing high accuracy on fur, lace, and complex hair.",
            ApproximateSizeBytes: 220_000_000,
            InputWidth: 1024,
            InputHeight: 1024,
            Mean: [0.485f, 0.456f, 0.406f],
            Std: [0.229f, 0.224f, 0.225f],
            ApplySigmoid: true,
            NormalizeMinMax: false,
            RecommendedFor: "High-detail hair, fur, complex scenes (8–16 GB+ RAM)",
            LicenseNotes: "MIT License (ZhengPeng7/BiRefNet).")
    ];

    public static ModelDescriptor? FindById(string id) =>
        BuiltInProfiles.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    public static ModelDescriptor MatchByFileName(string filePath)
    {
        var name = Path.GetFileName(filePath).ToLowerInvariant();
        foreach (var profile in BuiltInProfiles)
        {
            if (name == profile.DefaultFileName.ToLowerInvariant() || name.Contains(profile.Id.ToLowerInvariant()))
                return profile;
        }
        return new ModelDescriptor(
            Id: $"custom-{Path.GetFileNameWithoutExtension(filePath).ToLowerInvariant()}",
            DisplayName: Path.GetFileNameWithoutExtension(filePath),
            DefaultFileName: Path.GetFileName(filePath),
            Version: "Custom",
            LicenseName: "User-Provided (Verify License)",
            UpstreamRepository: "Local File",
            Description: "Custom user-imported ONNX segmentation model.",
            ApproximateSizeBytes: File.Exists(filePath) ? new FileInfo(filePath).Length : 0,
            InputWidth: 320,
            InputHeight: 320,
            Mean: [0.485f, 0.456f, 0.406f],
            Std: [0.229f, 0.224f, 0.225f],
            ApplySigmoid: false,
            NormalizeMinMax: true,
            RecommendedFor: "Custom segmentation workflows",
            LicenseNotes: "Verify commercial rights for any custom model you import.");
    }
}
