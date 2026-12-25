using System.Text.Json;
using System.Text.Json.Serialization;
using BackgroundEraserPro.Core.Database;
using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.Data;

public interface ISettingsService
{
    AppSettings Current { get; }
    string SettingsFilePath { get; }
    event EventHandler<AppSettings>? SettingsChanged;
    Task<AppSettings> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(AppSettings settings, CancellationToken ct = default);
    Task<AppSettings> ResetToDefaultsAsync(CancellationToken ct = default);
}

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AppSettings Current { get; private set; } = new();
    public string SettingsFilePath { get; }
    public event EventHandler<AppSettings>? SettingsChanged;

    public SettingsService(string? settingsFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(settingsFilePath))
        {
            SettingsFilePath = settingsFilePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            SettingsFilePath = Path.Combine(appData, "NitaiStudio", "BackgroundEraserPro", AppIdentity.SettingsFileName);
        }
    }

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = await File.ReadAllTextAsync(SettingsFilePath, ct).ConfigureAwait(false);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
                if (loaded is not null)
                {
                    Current = loaded;
                    EnsureDefaultDirectories(Current);
                    SettingsChanged?.Invoke(this, Current);
                    return Current;
                }
            }
        }
        catch
        {
            // Fall back safely to defaults on unreadable JSON
        }

        Current = CreateDefaults();
        EnsureDefaultDirectories(Current);
        SettingsChanged?.Invoke(this, Current);
        return Current;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        EnsureDefaultDirectories(settings);
        Current = settings;
        var dir = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(settings, JsonOpts);
        var tempPath = SettingsFilePath + ".tmp";
        await File.WriteAllTextAsync(tempPath, json, ct).ConfigureAwait(false);
        File.Move(tempPath, SettingsFilePath, overwrite: true);
        SettingsChanged?.Invoke(this, Current);
    }

    public async Task<AppSettings> ResetToDefaultsAsync(CancellationToken ct = default)
    {
        var defaults = CreateDefaults();
        await SaveAsync(defaults, ct).ConfigureAwait(false);
        return defaults;
    }

    private static AppSettings CreateDefaults()
    {
        var s = new AppSettings();
        EnsureDefaultDirectories(s);
        return s;
    }

    private static void EnsureDefaultDirectories(AppSettings s)
    {
        if (string.IsNullOrWhiteSpace(s.DefaultOutputDirectory))
        {
            var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrWhiteSpace(pics)) pics = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            s.DefaultOutputDirectory = Path.Combine(pics, "BackgroundEraserPro");
        }
        if (string.IsNullOrWhiteSpace(s.AiModelsDirectory))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            s.AiModelsDirectory = Path.Combine(local, "NitaiStudio", "BackgroundEraserPro", "Models");
        }
    }
}

public interface IProjectService
{
    Task SaveProjectAsync(string projectPath, ProjectDocument project, AlphaMask? mask = null, CancellationToken ct = default);
    Task<(ProjectDocument Project, AlphaMask? Mask, bool SourceExists)> LoadProjectAsync(string projectPath, CancellationToken ct = default);
    Task<IReadOnlyList<RecentProjectEntry>> GetRecentProjectsAsync(int limit = 50, CancellationToken ct = default);
    Task RemoveRecentProjectAsync(long id, CancellationToken ct = default);
}

/// <summary>
/// Manages local .bep editable project files and recent-project index in SQLite.
/// Stores mask sidecars as lossless grayscale PNGs without duplicating original images.
/// </summary>
public sealed class ProjectService : IProjectService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ISqliteDatabase _db;

    public ProjectService(ISqliteDatabase db) => _db = db;

    public async Task SaveProjectAsync(string projectPath, ProjectDocument project, AlphaMask? mask = null, CancellationToken ct = default)
    {
        if (!projectPath.EndsWith(AppIdentity.ProjectFileExtension, StringComparison.OrdinalIgnoreCase))
            projectPath += AppIdentity.ProjectFileExtension;

        var dir = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
        Directory.CreateDirectory(dir);
        var stem = Path.GetFileNameWithoutExtension(projectPath);

        if (mask is not null)
        {
            var sidecarName = $"{stem}.mask.png";
            var sidecarPath = Path.Combine(dir, sidecarName);
            SaveMaskAsGrayscalePng(mask, sidecarPath);
            project.MaskSidecarFileName = sidecarName;
        }

        project.LastModifiedAt = DateTimeOffset.UtcNow;
        var json = JsonSerializer.Serialize(project, JsonOpts);
        var temp = projectPath + ".tmp";
        await File.WriteAllTextAsync(temp, json, ct).ConfigureAwait(false);
        File.Move(temp, projectPath, overwrite: true);

        await UpsertRecentAsync(project, projectPath, ct).ConfigureAwait(false);
    }

    public async Task<(ProjectDocument Project, AlphaMask? Mask, bool SourceExists)> LoadProjectAsync(string projectPath, CancellationToken ct = default)
    {
        if (!File.Exists(projectPath))
            throw new AppErrorException(
                AppErrorCode.MissingSourceImage,
                $"Project file not found: {projectPath}",
                "Verify the .bep project file has not been moved or deleted.");

        var json = await File.ReadAllTextAsync(projectPath, ct).ConfigureAwait(false);
        var project = JsonSerializer.Deserialize<ProjectDocument>(json, JsonOpts)
            ?? throw new AppErrorException(
                AppErrorCode.CorruptedImage,
                $"Could not parse project file: {Path.GetFileName(projectPath)}",
                "The project file may be damaged or incomplete.");

        AlphaMask? mask = null;
        if (!string.IsNullOrWhiteSpace(project.MaskSidecarFileName))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(projectPath))!;
            var sidecarPath = Path.Combine(dir, project.MaskSidecarFileName);
            if (File.Exists(sidecarPath))
            {
                mask = LoadMaskFromPng(sidecarPath);
            }
        }

        bool sourceExists = !string.IsNullOrWhiteSpace(project.SourceImagePath) && File.Exists(project.SourceImagePath);
        await UpsertRecentAsync(project, projectPath, ct).ConfigureAwait(false);
        return (project, mask, sourceExists);
    }

    public async Task<IReadOnlyList<RecentProjectEntry>> GetRecentProjectsAsync(int limit = 50, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, project_name, project_path, source_image_path, width, height, last_modified_at FROM recent_projects ORDER BY last_modified_at DESC LIMIT $lim";
        cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 500));

        var list = new List<RecentProjectEntry>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var srcPath = r.GetString(3);
            list.Add(new RecentProjectEntry
            {
                Id = r.GetInt64(0),
                ProjectName = r.GetString(1),
                ProjectPath = r.GetString(2),
                SourceImagePath = srcPath,
                Width = r.GetInt32(4),
                Height = r.GetInt32(5),
                LastModifiedAt = DateTimeOffset.Parse(r.GetString(6)),
                SourceExists = !string.IsNullOrWhiteSpace(srcPath) && File.Exists(srcPath)
            });
        }
        return list;
    }

    public async Task RemoveRecentProjectAsync(long id, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM recent_projects WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task UpsertRecentAsync(ProjectDocument project, string projectPath, CancellationToken ct)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO recent_projects (project_name, project_path, source_image_path, width, height, last_modified_at)
            VALUES ($name, $path, $src, $w, $h, $mod)
            ON CONFLICT(project_path) DO UPDATE SET
                project_name = excluded.project_name,
                source_image_path = excluded.source_image_path,
                width = excluded.width,
                height = excluded.height,
                last_modified_at = excluded.last_modified_at;
            """;
        cmd.Parameters.AddWithValue("$name", project.ProjectName);
        cmd.Parameters.AddWithValue("$path", Path.GetFullPath(projectPath));
        cmd.Parameters.AddWithValue("$src", project.SourceImagePath);
        cmd.Parameters.AddWithValue("$w", project.OriginalWidth);
        cmd.Parameters.AddWithValue("$h", project.OriginalHeight);
        cmd.Parameters.AddWithValue("$mod", project.LastModifiedAt.UtcDateTime.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static void SaveMaskAsGrayscalePng(AlphaMask mask, string path)
    {
        using var bmp = new SKBitmap(new SKImageInfo(mask.Width, mask.Height, SKColorType.Gray8, SKAlphaType.Opaque));
        var dst = bmp.GetPixelSpan();
        mask.Data.CopyTo(dst);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }

    private static AlphaMask LoadMaskFromPng(string path)
    {
        using var bmp = SKBitmap.Decode(path)
            ?? throw new InvalidDataException($"Unable to load mask sidecar: {path}");
        using var rgba = bmp.Copy(SKColorType.Rgba8888);
        var mask = new AlphaMask(rgba.Width, rgba.Height, 255);
        var span = rgba.GetPixelSpan();
        for (int i = 0; i < mask.Length; i++)
            mask.Data[i] = span[i * 4]; // R channel == gray value
        return mask;
    }
}
