using System.Text.Json;
using Microsoft.Data.Sqlite;
using XRay.Core.Models;

namespace XRay.Core.Storage;

/// <summary>
/// SQLite-based storage for inspection results
/// </summary>
public class ResultStore : IDisposable
{
    private readonly SqliteConnection _connection;
    private bool _disposed;

    public ResultStore(string? dbPath = null)
    {
        dbPath ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "XRay",
            "results.db"
        );

        // Ensure directory exists
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connection = new SqliteConnection($"Data Source={dbPath}");
        _connection.Open();

        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS inspections (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                file_path TEXT NOT NULL,
                file_name TEXT NOT NULL,
                file_hash TEXT NOT NULL,
                file_size INTEGER NOT NULL,
                detected_type TEXT,
                status TEXT NOT NULL,
                inspected_at TEXT NOT NULL,
                timing_ms INTEGER,
                pack_json TEXT NOT NULL,
                UNIQUE(file_hash, file_path)
            );

            CREATE INDEX IF NOT EXISTS idx_file_hash ON inspections(file_hash);
            CREATE INDEX IF NOT EXISTS idx_file_path ON inspections(file_path);
            CREATE INDEX IF NOT EXISTS idx_inspected_at ON inspections(inspected_at);
            CREATE INDEX IF NOT EXISTS idx_detected_type ON inspections(detected_type);
        ";
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Store an inspection result
    /// </summary>
    public async Task<long> StoreAsync(EvidencePack pack, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(pack, new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO inspections 
            (file_path, file_name, file_hash, file_size, detected_type, status, inspected_at, timing_ms, pack_json)
            VALUES 
            (@path, @name, @hash, @size, @type, @status, @at, @timing, @json);
            SELECT last_insert_rowid();
        ";

        cmd.Parameters.AddWithValue("@path", pack.File.Path);
        cmd.Parameters.AddWithValue("@name", pack.File.FileName);
        cmd.Parameters.AddWithValue("@hash", pack.File.Sha256);
        cmd.Parameters.AddWithValue("@size", pack.File.SizeBytes);
        cmd.Parameters.AddWithValue("@type", pack.File.DetectedType ?? "");
        cmd.Parameters.AddWithValue("@status", pack.Status);
        cmd.Parameters.AddWithValue("@at", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("@timing", pack.Telemetry.TimingMs);
        cmd.Parameters.AddWithValue("@json", json);

        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result);
    }

    /// <summary>
    /// Store multiple inspection results
    /// </summary>
    public async Task<int> StoreBatchAsync(IEnumerable<EvidencePack> packs, CancellationToken cancellationToken = default)
    {
        using var transaction = _connection.BeginTransaction();
        int count = 0;

        try
        {
            foreach (var pack in packs)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                await StoreAsync(pack, cancellationToken);
                count++;
            }

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }

        return count;
    }

    /// <summary>
    /// Get an inspection result by file hash
    /// </summary>
    public async Task<EvidencePack?> GetByHashAsync(string hash, CancellationToken cancellationToken = default)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT pack_json FROM inspections WHERE file_hash = @hash ORDER BY inspected_at DESC LIMIT 1";
        cmd.Parameters.AddWithValue("@hash", hash);

        var json = await cmd.ExecuteScalarAsync(cancellationToken) as string;
        if (string.IsNullOrEmpty(json))
            return null;

        return JsonSerializer.Deserialize<EvidencePack>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    /// <summary>
    /// Get an inspection result by file path
    /// </summary>
    public async Task<EvidencePack?> GetByPathAsync(string path, CancellationToken cancellationToken = default)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT pack_json FROM inspections WHERE file_path = @path ORDER BY inspected_at DESC LIMIT 1";
        cmd.Parameters.AddWithValue("@path", path);

        var json = await cmd.ExecuteScalarAsync(cancellationToken) as string;
        if (string.IsNullOrEmpty(json))
            return null;

        return JsonSerializer.Deserialize<EvidencePack>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    /// <summary>
    /// Search inspections
    /// </summary>
    public async Task<List<InspectionSummary>> SearchAsync(
        string? fileType = null,
        string? status = null,
        DateTime? since = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var results = new List<InspectionSummary>();

        using var cmd = _connection.CreateCommand();
        var conditions = new List<string>();
        
        if (!string.IsNullOrEmpty(fileType))
        {
            conditions.Add("detected_type LIKE @type");
            cmd.Parameters.AddWithValue("@type", $"%{fileType}%");
        }

        if (!string.IsNullOrEmpty(status))
        {
            conditions.Add("status = @status");
            cmd.Parameters.AddWithValue("@status", status);
        }

        if (since.HasValue)
        {
            conditions.Add("inspected_at >= @since");
            cmd.Parameters.AddWithValue("@since", since.Value.ToString("O"));
        }

        var where = conditions.Any() ? $"WHERE {string.Join(" AND ", conditions)}" : "";
        cmd.CommandText = $@"
            SELECT id, file_path, file_name, file_hash, file_size, detected_type, status, inspected_at, timing_ms
            FROM inspections
            {where}
            ORDER BY inspected_at DESC
            LIMIT @limit
        ";
        cmd.Parameters.AddWithValue("@limit", limit);

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new InspectionSummary
            {
                Id = reader.GetInt64(0),
                FilePath = reader.GetString(1),
                FileName = reader.GetString(2),
                FileHash = reader.GetString(3),
                FileSize = reader.GetInt64(4),
                DetectedType = reader.IsDBNull(5) ? null : reader.GetString(5),
                Status = reader.GetString(6),
                InspectedAt = DateTime.Parse(reader.GetString(7)),
                TimingMs = reader.IsDBNull(8) ? 0 : reader.GetInt64(8)
            });
        }

        return results;
    }

    /// <summary>
    /// Get statistics about stored inspections
    /// </summary>
    public async Task<StorageStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        var stats = new StorageStats();

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = @"
            SELECT 
                COUNT(*) as total,
                SUM(CASE WHEN status = 'success' THEN 1 ELSE 0 END) as success,
                SUM(CASE WHEN status = 'error' THEN 1 ELSE 0 END) as errors,
                SUM(file_size) as total_bytes,
                AVG(timing_ms) as avg_timing
            FROM inspections
        ";

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            stats.TotalInspections = reader.GetInt64(0);
            stats.SuccessCount = reader.IsDBNull(1) ? 0 : reader.GetInt64(1);
            stats.ErrorCount = reader.IsDBNull(2) ? 0 : reader.GetInt64(2);
            stats.TotalBytesProcessed = reader.IsDBNull(3) ? 0 : reader.GetInt64(3);
            stats.AverageTimingMs = reader.IsDBNull(4) ? 0 : reader.GetDouble(4);
        }

        // Get type breakdown
        cmd.CommandText = @"
            SELECT detected_type, COUNT(*) as count 
            FROM inspections 
            GROUP BY detected_type 
            ORDER BY count DESC 
            LIMIT 10
        ";

        using var reader2 = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader2.ReadAsync(cancellationToken))
        {
            var type = reader2.IsDBNull(0) ? "unknown" : reader2.GetString(0);
            stats.TypeBreakdown[type] = reader2.GetInt64(1);
        }

        return stats;
    }

    /// <summary>
    /// Delete old inspection records
    /// </summary>
    public async Task<int> PruneAsync(DateTime olderThan, CancellationToken cancellationToken = default)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "DELETE FROM inspections WHERE inspected_at < @before";
        cmd.Parameters.AddWithValue("@before", olderThan.ToString("O"));

        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _connection?.Dispose();
            _disposed = true;
        }
    }
}

/// <summary>
/// Summary of an inspection (without full JSON)
/// </summary>
public class InspectionSummary
{
    public long Id { get; set; }
    public string FilePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileHash { get; set; } = "";
    public long FileSize { get; set; }
    public string? DetectedType { get; set; }
    public string Status { get; set; } = "";
    public DateTime InspectedAt { get; set; }
    public long TimingMs { get; set; }
}

/// <summary>
/// Statistics about stored inspections
/// </summary>
public class StorageStats
{
    public long TotalInspections { get; set; }
    public long SuccessCount { get; set; }
    public long ErrorCount { get; set; }
    public long TotalBytesProcessed { get; set; }
    public double AverageTimingMs { get; set; }
    public Dictionary<string, long> TypeBreakdown { get; set; } = new();
}
