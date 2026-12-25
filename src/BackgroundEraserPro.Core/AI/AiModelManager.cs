using BackgroundEraserPro.Core.Helpers;
using BackgroundEraserPro.Core.Models;
using BackgroundEraserPro.Core.ONNX;
using Microsoft.Extensions.Logging;

namespace BackgroundEraserPro.Core.AI;

public interface IAiModelManager
{
    string GetModelsDirectory(string? configuredDirectory = null);
    IReadOnlyList<InstalledModelInfo> DiscoverInstalledModels(string? directory = null);
    InstalledModelInfo ValidateModelFile(string modelPath, ModelDescriptor? descriptorOverride = null);
    Task<InstalledModelInfo> ImportModelFileAsync(string sourcePath, string? targetDirectory = null, CancellationToken ct = default);
    bool DeleteModelFile(string modelPath);
}

/// <summary>
/// Manages local offline ONNX models without ever downloading models silently.
/// Discovers, validates tensor metadata, computes SHA-256 checksums, and imports local files.
/// </summary>
public sealed class AiModelManager : IAiModelManager
{
    private readonly IOnnxSessionFactory _sessionFactory;
    private readonly ILogger<AiModelManager>? _logger;

    public AiModelManager(IOnnxSessionFactory sessionFactory, ILogger<AiModelManager>? logger = null)
    {
        _sessionFactory = sessionFactory;
        _logger = logger;
    }

    public string GetModelsDirectory(string? configuredDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredDirectory))
            return configuredDirectory;

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(appData, "NitaiStudio", "BackgroundEraserPro", "Models");
    }

    public IReadOnlyList<InstalledModelInfo> DiscoverInstalledModels(string? directory = null)
    {
        var dir = GetModelsDirectory(directory);
        if (!Directory.Exists(dir))
            return [];

        var results = new List<InstalledModelInfo>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.onnx", SearchOption.TopDirectoryOnly).OrderBy(f => f))
        {
            try
            {
                results.Add(ValidateModelFile(file));
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Skipping unreadable ONNX model file {File}", file);
                var fi = new FileInfo(file);
                results.Add(new InstalledModelInfo(
                    Descriptor: ModelCatalog.MatchByFileName(file),
                    FilePath: file,
                    FileSizeBytes: fi.Exists ? fi.Length : 0,
                    Sha256Hash: string.Empty,
                    IsValid: false,
                    ValidationMessage: ex.Message,
                    InputTensorName: string.Empty,
                    InputShape: [],
                    OutputTensorName: string.Empty,
                    OutputShape: [],
                    ProducerName: null,
                    ModelVersion: null));
            }
        }
        return results;
    }

    public InstalledModelInfo ValidateModelFile(string modelPath, ModelDescriptor? descriptorOverride = null)
    {
        var descriptor = descriptorOverride ?? ModelCatalog.MatchByFileName(modelPath);
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
        {
            return new InstalledModelInfo(
                descriptor, modelPath ?? string.Empty, 0, string.Empty,
                false, "Model file does not exist.",
                string.Empty, [], string.Empty, [], null, null);
        }

        var fi = new FileInfo(modelPath);
        if (fi.Length < 1024)
        {
            return new InstalledModelInfo(
                descriptor, modelPath, fi.Length, Sha256Helper.ComputeFileHash(modelPath),
                false, "File is too small to be a valid ONNX segmentation model.",
                string.Empty, [], string.Empty, [], null, null);
        }

        string sha = Sha256Helper.ComputeFileHash(modelPath);

        try
        {
            var info = _sessionFactory.CreateSession(modelPath, OnnxExecutionProvider.Cpu, 1);
            using var session = info.Session;

            var firstInput = session.InputMetadata.FirstOrDefault();
            var firstOutput = session.OutputMetadata.FirstOrDefault();
            if (string.IsNullOrEmpty(firstInput.Key) || string.IsNullOrEmpty(firstOutput.Key))
            {
                return new InstalledModelInfo(
                    descriptor, modelPath, fi.Length, sha,
                    false, "ONNX model does not declare input and output tensors.",
                    string.Empty, [], string.Empty, [], null, null);
            }

            if (firstInput.Value.Dimensions.Length != 4)
            {
                return new InstalledModelInfo(
                    descriptor, modelPath, fi.Length, sha,
                    false, $"Expected 4D image input tensor (NCHW or NHWC), found rank {firstInput.Value.Dimensions.Length}.",
                    firstInput.Key, firstInput.Value.Dimensions, firstOutput.Key, firstOutput.Value.Dimensions,
                    session.ModelMetadata.ProducerName, session.ModelMetadata.Version.ToString());
            }

            return new InstalledModelInfo(
                descriptor, modelPath, fi.Length, sha,
                true, "Valid ONNX segmentation model ready for offline inference.",
                firstInput.Key, firstInput.Value.Dimensions,
                firstOutput.Key, firstOutput.Value.Dimensions,
                session.ModelMetadata.ProducerName,
                session.ModelMetadata.Version.ToString());
        }
        catch (Exception ex)
        {
            return new InstalledModelInfo(
                descriptor, modelPath, fi.Length, sha,
                false, ex.Message,
                string.Empty, [], string.Empty, [], null, null);
        }
    }

    public async Task<InstalledModelInfo> ImportModelFileAsync(string sourcePath, string? targetDirectory = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            throw new AppErrorException(
                AppErrorCode.MissingAiModel,
                $"Selected model file not found: {sourcePath}",
                "Browse to an existing local .onnx segmentation model file.");

        if (!string.Equals(Path.GetExtension(sourcePath), ".onnx", StringComparison.OrdinalIgnoreCase))
            throw new AppErrorException(
                AppErrorCode.InvalidAiModel,
                "Only .onnx model files are supported.",
                "Select a valid ONNX segmentation model file (e.g., u2netp.onnx, u2net.onnx, isnet-general-use.onnx, modnet.onnx, birefnet-general.onnx).");

        // Validate before copying into app storage
        var validated = await Task.Run(() => ValidateModelFile(sourcePath), ct).ConfigureAwait(false);
        if (!validated.IsValid)
            throw new AppErrorException(
                AppErrorCode.InvalidAiModel,
                $"Model validation failed: {validated.ValidationMessage}",
                "Ensure the file is a complete, uncorrupted ONNX segmentation model.");

        var dir = GetModelsDirectory(targetDirectory);
        Directory.CreateDirectory(dir);
        var destPath = Path.Combine(dir, Path.GetFileName(sourcePath));
        if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
        {
            await using var src = File.OpenRead(sourcePath);
            await using var dst = File.Create(destPath);
            await src.CopyToAsync(dst, ct).ConfigureAwait(false);
        }

        return validated with { FilePath = destPath };
    }

    public bool DeleteModelFile(string modelPath)
    {
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            return false;
        File.Delete(modelPath);
        return true;
    }
}
