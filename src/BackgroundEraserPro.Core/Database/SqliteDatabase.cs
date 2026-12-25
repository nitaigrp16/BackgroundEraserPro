using BackgroundEraserPro.Core.Models;
using Microsoft.Data.Sqlite;

namespace BackgroundEraserPro.Core.Database;

public interface ISqliteDatabase
{
    string DatabasePath { get; }
    Task InitializeAsync(CancellationToken ct = default);
    SqliteConnection OpenConnection();
}

public sealed class SqliteDatabase : ISqliteDatabase
{
    public string DatabasePath { get; }

    public SqliteDatabase(string? databasePath = null)
    {
        if (!string.IsNullOrWhiteSpace(databasePath))
        {
            DatabasePath = databasePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var dir = Path.Combine(appData, "NitaiStudio", "BackgroundEraserPro");
            DatabasePath = Path.Combine(dir, AppIdentity.DatabaseFileName);
        }
    }

    public SqliteConnection OpenConnection()
    {
        var dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var conn = new SqliteConnection($"Data Source={DatabasePath};Cache=Shared");
        conn.Open();
        return conn;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA foreign_keys = ON;

            CREATE TABLE IF NOT EXISTS processing_history (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                processed_at TEXT NOT NULL,
                source_file_name TEXT NOT NULL,
                source_path TEXT NOT NULL,
                output_file_name TEXT NOT NULL,
                output_path TEXT NOT NULL,
                method TEXT NOT NULL,
                output_format TEXT NOT NULL,
                width INTEGER NOT NULL,
                height INTEGER NOT NULL,
                output_size_bytes INTEGER NOT NULL,
                status TEXT NOT NULL,
                error_message TEXT,
                settings_json TEXT
            );

            CREATE TABLE IF NOT EXISTS image_library (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                file_path TEXT NOT NULL UNIQUE,
                file_name TEXT NOT NULL,
                format TEXT NOT NULL,
                width INTEGER NOT NULL,
                height INTEGER NOT NULL,
                file_size_bytes INTEGER NOT NULL,
                has_alpha INTEGER NOT NULL,
                added_at TEXT NOT NULL,
                last_opened_at TEXT,
                tags TEXT
            );

            CREATE TABLE IF NOT EXISTS recent_projects (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                project_name TEXT NOT NULL,
                project_path TEXT NOT NULL UNIQUE,
                source_image_path TEXT NOT NULL,
                width INTEGER NOT NULL,
                height INTEGER NOT NULL,
                last_modified_at TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_history_date ON processing_history(processed_at DESC);
            CREATE INDEX IF NOT EXISTS idx_library_added ON image_library(added_at DESC);
            CREATE INDEX IF NOT EXISTS idx_projects_mod ON recent_projects(last_modified_at DESC);
            """;
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}

public interface IHistoryRepository
{
    Task<long> AddAsync(HistoryRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<HistoryRecord>> QueryAsync(string? search = null, DateTimeOffset? fromDate = null, DateTimeOffset? toDate = null, int limit = 200, CancellationToken ct = default);
    Task DeleteAsync(long id, CancellationToken ct = default);
    Task ClearAllAsync(CancellationToken ct = default);
    Task<DashboardStats> GetStatsAsync(CancellationToken ct = default);
}

public sealed class HistoryRepository : IHistoryRepository
{
    private readonly ISqliteDatabase _db;

    public HistoryRepository(ISqliteDatabase db) => _db = db;

    public async Task<long> AddAsync(HistoryRecord record, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO processing_history
                (processed_at, source_file_name, source_path, output_file_name, output_path,
                 method, output_format, width, height, output_size_bytes, status, error_message, settings_json)
            VALUES ($at, $srcName, $srcPath, $outName, $outPath,
                    $method, $fmt, $w, $h, $bytes, $status, $err, $json);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$at", record.ProcessedAt.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$srcName", record.SourceFileName);
        cmd.Parameters.AddWithValue("$srcPath", record.SourcePath);
        cmd.Parameters.AddWithValue("$outName", record.OutputFileName);
        cmd.Parameters.AddWithValue("$outPath", record.OutputPath);
        cmd.Parameters.AddWithValue("$method", record.Method.ToString());
        cmd.Parameters.AddWithValue("$fmt", record.OutputFormat);
        cmd.Parameters.AddWithValue("$w", record.Width);
        cmd.Parameters.AddWithValue("$h", record.Height);
        cmd.Parameters.AddWithValue("$bytes", record.OutputSizeBytes);
        cmd.Parameters.AddWithValue("$status", record.Status.ToString());
        cmd.Parameters.AddWithValue("$err", (object?)record.ErrorMessage ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$json", (object?)record.SettingsJson ?? DBNull.Value);
        var id = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
        record.Id = id;
        return id;
    }

    public async Task<IReadOnlyList<HistoryRecord>> QueryAsync(string? search = null, DateTimeOffset? fromDate = null, DateTimeOffset? toDate = null, int limit = 200, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            clauses.Add("(source_file_name LIKE $q OR output_file_name LIKE $q OR method LIKE $q OR output_format LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{search.Trim()}%");
        }
        if (fromDate.HasValue)
        {
            clauses.Add("processed_at >= $from");
            cmd.Parameters.AddWithValue("$from", fromDate.Value.UtcDateTime.ToString("O"));
        }
        if (toDate.HasValue)
        {
            clauses.Add("processed_at <= $to");
            cmd.Parameters.AddWithValue("$to", toDate.Value.UtcDateTime.ToString("O"));
        }
        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"SELECT id, processed_at, source_file_name, source_path, output_file_name, output_path, method, output_format, width, height, output_size_bytes, status, error_message, settings_json FROM processing_history {where} ORDER BY processed_at DESC LIMIT $lim";
        cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 5000));

        var list = new List<HistoryRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new HistoryRecord
            {
                Id = reader.GetInt64(0),
                ProcessedAt = DateTimeOffset.Parse(reader.GetString(1)),
                SourceFileName = reader.GetString(2),
                SourcePath = reader.GetString(3),
                OutputFileName = reader.GetString(4),
                OutputPath = reader.GetString(5),
                Method = Enum.TryParse<ProcessingMethod>(reader.GetString(6), out var m) ? m : ProcessingMethod.ManualBrush,
                OutputFormat = reader.GetString(7),
                Width = reader.GetInt32(8),
                Height = reader.GetInt32(9),
                OutputSizeBytes = reader.GetInt64(10),
                Status = Enum.TryParse<ProcessingStatus>(reader.GetString(11), out var s) ? s : ProcessingStatus.Completed,
                ErrorMessage = reader.IsDBNull(12) ? null : reader.GetString(12),
                SettingsJson = reader.IsDBNull(13) ? null : reader.GetString(13)
            });
        }
        return list;
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM processing_history WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM processing_history";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<DashboardStats> GetStatsAsync(CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        var stats = new DashboardStats();

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT
                    COUNT(*),
                    SUM(CASE WHEN status = 'Completed' THEN 1 ELSE 0 END),
                    SUM(CASE WHEN status = 'Failed' THEN 1 ELSE 0 END),
                    SUM(CASE WHEN method = 'AutomaticAi' THEN 1 ELSE 0 END),
                    SUM(CASE WHEN method IN ('ManualBrush','MagicEraser','ColorRange') THEN 1 ELSE 0 END),
                    SUM(CASE WHEN method = 'Batch' THEN 1 ELSE 0 END),
                    COALESCE(SUM(CASE WHEN status = 'Completed' THEN output_size_bytes ELSE 0 END), 0)
                FROM processing_history
                """;
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                stats.TotalProcessed = r.IsDBNull(0) ? 0 : r.GetInt32(0);
                stats.CompletedCount = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                stats.FailedCount = r.IsDBNull(2) ? 0 : r.GetInt32(2);
                stats.AiProcessedCount = r.IsDBNull(3) ? 0 : r.GetInt32(3);
                stats.ManualProcessedCount = r.IsDBNull(4) ? 0 : r.GetInt32(4);
                stats.BatchProcessedCount = r.IsDBNull(5) ? 0 : r.GetInt32(5);
                stats.TotalOutputBytes = r.IsDBNull(6) ? 0 : r.GetInt64(6);
            }
        }

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT (SELECT COUNT(*) FROM recent_projects), (SELECT COUNT(*) FROM image_library)";
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                stats.TotalProjects = r.GetInt32(0);
                stats.TotalLibraryImages = r.GetInt32(1);
            }
        }
        return stats;
    }
}

public interface ILibraryRepository
{
    Task UpsertAsync(LibraryItem item, CancellationToken ct = default);
    Task<IReadOnlyList<LibraryItem>> QueryAsync(string? search = null, string? formatFilter = null, int limit = 300, CancellationToken ct = default);
    Task DeleteAsync(long id, CancellationToken ct = default);
    Task ClearAllAsync(CancellationToken ct = default);
}

public sealed class LibraryRepository : ILibraryRepository
{
    private readonly ISqliteDatabase _db;
    public LibraryRepository(ISqliteDatabase db) => _db = db;

    public async Task UpsertAsync(LibraryItem item, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO image_library (file_path, file_name, format, width, height, file_size_bytes, has_alpha, added_at, last_opened_at, tags)
            VALUES ($path, $name, $fmt, $w, $h, $bytes, $alpha, $added, $opened, $tags)
            ON CONFLICT(file_path) DO UPDATE SET
                file_name = excluded.file_name,
                format = excluded.format,
                width = excluded.width,
                height = excluded.height,
                file_size_bytes = excluded.file_size_bytes,
                has_alpha = excluded.has_alpha,
                last_opened_at = excluded.last_opened_at,
                tags = COALESCE(excluded.tags, image_library.tags);
            """;
        cmd.Parameters.AddWithValue("$path", item.FilePath);
        cmd.Parameters.AddWithValue("$name", item.FileName);
        cmd.Parameters.AddWithValue("$fmt", item.Format);
        cmd.Parameters.AddWithValue("$w", item.Width);
        cmd.Parameters.AddWithValue("$h", item.Height);
        cmd.Parameters.AddWithValue("$bytes", item.FileSizeBytes);
        cmd.Parameters.AddWithValue("$alpha", item.HasAlpha ? 1 : 0);
        cmd.Parameters.AddWithValue("$added", item.AddedAt.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$opened", (object?)item.LastOpenedAt?.UtcDateTime.ToString("O") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$tags", (object?)item.Tags ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LibraryItem>> QueryAsync(string? search = null, string? formatFilter = null, int limit = 300, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            clauses.Add("(file_name LIKE $q OR tags LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{search.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(formatFilter) && !formatFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("UPPER(format) = UPPER($fmt)");
            cmd.Parameters.AddWithValue("$fmt", formatFilter);
        }
        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"SELECT id, file_path, file_name, format, width, height, file_size_bytes, has_alpha, added_at, last_opened_at, tags FROM image_library {where} ORDER BY COALESCE(last_opened_at, added_at) DESC LIMIT $lim";
        cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 5000));

        var list = new List<LibraryItem>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new LibraryItem
            {
                Id = r.GetInt64(0),
                FilePath = r.GetString(1),
                FileName = r.GetString(2),
                Format = r.GetString(3),
                Width = r.GetInt32(4),
                Height = r.GetInt32(5),
                FileSizeBytes = r.GetInt64(6),
                HasAlpha = r.GetInt32(7) != 0,
                AddedAt = DateTimeOffset.Parse(r.GetString(8)),
                LastOpenedAt = r.IsDBNull(9) ? null : DateTimeOffset.Parse(r.GetString(9)),
                Tags = r.IsDBNull(10) ? null : r.GetString(10)
            });
        }
        return list;
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM image_library WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = _db.OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM image_library";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
