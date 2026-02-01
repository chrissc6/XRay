using System.Text;
using Microsoft.Data.Sqlite;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from SQLite database files (.db, .sqlite, .sqlite3)
/// </summary>
public class DatabaseExtractor : IExtractor
{
    public string Name => "DatabaseExtractor";
    public int Priority => 22;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".db", ".sqlite", ".sqlite3", ".db3"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/x-sqlite3",
        "application/vnd.sqlite3"
    };

    // SQLite file signature: "SQLite format 3\0"
    private static readonly byte[] SqliteSignature = Encoding.ASCII.GetBytes("SQLite format 3");

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        if (SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType))
        {
            return true;
        }

        // Also check file signature for files without proper extension
        try
        {
            using var fs = File.OpenRead(filePath);
            var buffer = new byte[16];
            if (fs.Read(buffer, 0, 16) >= 16)
            {
                return buffer.Take(15).SequenceEqual(SqliteSignature.Take(15));
            }
        }
        catch
        {
            // Ignore read errors
        }

        return false;
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var connectionString = $"Data Source={filePath};Mode=ReadOnly";
                using var connection = new SqliteConnection(connectionString);
                connection.Open();

                // Extract database metadata
                ExtractDatabaseMetadata(connection, pack);

                // Extract schema information
                var tables = ExtractSchema(connection, pack, cancellationToken);

                // Extract table data if not metadata-only mode
                if (options.Mode != ExtractionMode.Metadata)
                {
                    ExtractTableData(connection, tables, pack, options, cancellationToken);
                }
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 26)
            {
                pack.Errors.Add("DatabaseExtractor: Database file is not a valid SQLite database");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 11)
            {
                pack.Errors.Add("DatabaseExtractor: Database file appears to be corrupt");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex)
            {
                pack.Errors.Add($"DatabaseExtractor: SQLite error - {ex.Message}");
            }
            catch (IOException ex)
            {
                pack.Errors.Add($"DatabaseExtractor: I/O error reading database - {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                pack.Errors.Add($"DatabaseExtractor: Access denied - {ex.Message}");
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"DatabaseExtractor: Unexpected error - {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractDatabaseMetadata(SqliteConnection connection, EvidencePack pack)
    {
        try
        {
            // Get SQLite version
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT sqlite_version()";
            var version = cmd.ExecuteScalar()?.ToString();
            pack.Metadata["sqliteVersion"] = version;

            // Get page count and size
            cmd.CommandText = "PRAGMA page_count";
            var pageCount = cmd.ExecuteScalar();
            pack.Metadata["pageCount"] = pageCount;

            cmd.CommandText = "PRAGMA page_size";
            var pageSize = cmd.ExecuteScalar();
            pack.Metadata["pageSize"] = pageSize;

            // Get encoding
            cmd.CommandText = "PRAGMA encoding";
            var encoding = cmd.ExecuteScalar()?.ToString();
            pack.Metadata["encoding"] = encoding;

            // Get application ID (if set)
            cmd.CommandText = "PRAGMA application_id";
            var appId = cmd.ExecuteScalar();
            if (appId != null && Convert.ToInt32(appId) != 0)
            {
                pack.Metadata["applicationId"] = appId;
            }

            // Get user version (if set)
            cmd.CommandText = "PRAGMA user_version";
            var userVersion = cmd.ExecuteScalar();
            if (userVersion != null && Convert.ToInt32(userVersion) != 0)
            {
                pack.Metadata["userVersion"] = userVersion;
            }

            // Check integrity
            cmd.CommandText = "PRAGMA integrity_check(1)";
            var integrity = cmd.ExecuteScalar()?.ToString();
            pack.Metadata["integrityCheck"] = integrity == "ok" ? "passed" : integrity;
        }
        catch (Exception ex)
        {
            pack.Warnings.Add($"Could not extract some database metadata: {ex.Message}");
        }
    }

    private static List<TableInfo> ExtractSchema(SqliteConnection connection, EvidencePack pack, CancellationToken cancellationToken)
    {
        var tables = new List<TableInfo>();

        try
        {
            using var cmd = connection.CreateCommand();
            
            // Get all tables
            cmd.CommandText = @"
                SELECT name, type 
                FROM sqlite_master 
                WHERE type IN ('table', 'view') 
                AND name NOT LIKE 'sqlite_%'
                ORDER BY type, name";

            using var reader = cmd.ExecuteReader();
            while (reader.Read() && !cancellationToken.IsCancellationRequested)
            {
                var tableName = reader.GetString(0);
                var tableType = reader.GetString(1);
                
                tables.Add(new TableInfo
                {
                    Name = tableName,
                    Type = tableType
                });
            }
            reader.Close();

            // Get column info for each table
            foreach (var table in tables)
            {
                if (cancellationToken.IsCancellationRequested) break;

                cmd.CommandText = $"PRAGMA table_info(\"{table.Name.Replace("\"", "\"\"")}\")";
                using var colReader = cmd.ExecuteReader();
                
                while (colReader.Read())
                {
                    table.Columns.Add(new ColumnInfo
                    {
                        Name = colReader.GetString(1),
                        Type = colReader.GetString(2),
                        NotNull = colReader.GetInt32(3) == 1,
                        DefaultValue = colReader.IsDBNull(4) ? null : colReader.GetValue(4)?.ToString(),
                        IsPrimaryKey = colReader.GetInt32(5) == 1
                    });
                }
                colReader.Close();

                // Get row count
                try
                {
                    cmd.CommandText = $"SELECT COUNT(*) FROM \"{table.Name.Replace("\"", "\"\"")}\"";
                    table.RowCount = Convert.ToInt32(cmd.ExecuteScalar());
                }
                catch
                {
                    table.RowCount = -1; // Unknown
                }
            }

            // Get indexes
            var indexes = new List<string>();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index' AND name NOT LIKE 'sqlite_%'";
            using var idxReader = cmd.ExecuteReader();
            while (idxReader.Read())
            {
                indexes.Add(idxReader.GetString(0));
            }

            // Add schema to metadata
            pack.Metadata["tableCount"] = tables.Count(t => t.Type == "table");
            pack.Metadata["viewCount"] = tables.Count(t => t.Type == "view");
            pack.Metadata["indexCount"] = indexes.Count;
            pack.Metadata["tables"] = tables.Select(t => new
            {
                t.Name,
                t.Type,
                t.RowCount,
                Columns = t.Columns.Select(c => new { c.Name, c.Type, c.IsPrimaryKey, c.NotNull })
            }).ToList();
        }
        catch (Exception ex)
        {
            pack.Warnings.Add($"Could not extract full schema: {ex.Message}");
        }

        return tables;
    }

    private static void ExtractTableData(SqliteConnection connection, List<TableInfo> tables, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        using var cmd = connection.CreateCommand();
        var maxRowsPerTable = Math.Min(options.MaxTableRows, 100); // Limit for databases

        foreach (var table in tables.Where(t => t.Type == "table"))
        {
            if (cancellationToken.IsCancellationRequested) break;

            try
            {
                var tableData = new TableData
                {
                    Name = table.Name,
                    Headers = table.Columns.Select(c => c.Name).ToList(),
                    ColumnCount = table.Columns.Count,
                    RowCount = table.RowCount
                };

                // Select data with limit
                var safeTableName = table.Name.Replace("\"", "\"\"");
                cmd.CommandText = $"SELECT * FROM \"{safeTableName}\" LIMIT {maxRowsPerTable}";

                using var reader = cmd.ExecuteReader();
                while (reader.Read() && !cancellationToken.IsCancellationRequested)
                {
                    var row = new List<object?>();
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        var value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                        
                        // Handle byte arrays (BLOBs)
                        if (value is byte[] blob)
                        {
                            value = blob.Length <= 100 
                                ? $"[BLOB: {blob.Length} bytes, {Convert.ToHexString(blob.Take(20).ToArray())}...]"
                                : $"[BLOB: {blob.Length} bytes]";
                        }
                        
                        row.Add(value);
                    }
                    tableData.Rows.Add(row);
                }

                if (table.RowCount > maxRowsPerTable)
                {
                    pack.Telemetry.Truncated = true;
                    pack.Warnings.Add($"Table '{table.Name}' truncated at {maxRowsPerTable} rows (total: {table.RowCount}).");
                }

                pack.Content.Tables.Add(tableData);
            }
            catch (Exception ex)
            {
                pack.Warnings.Add($"Could not extract data from table '{table.Name}': {ex.Message}");
            }
        }

        // Add text summary
        var summary = new StringBuilder();
        summary.AppendLine($"SQLite Database: {tables.Count} tables/views");
        summary.AppendLine();
        
        foreach (var table in tables)
        {
            summary.AppendLine($"- {table.Name} ({table.Type}): {table.RowCount} rows, {table.Columns.Count} columns");
            foreach (var col in table.Columns.Take(10))
            {
                var pk = col.IsPrimaryKey ? " [PK]" : "";
                var nn = col.NotNull ? " NOT NULL" : "";
                summary.AppendLine($"    • {col.Name}: {col.Type}{pk}{nn}");
            }
            if (table.Columns.Count > 10)
            {
                summary.AppendLine($"    ... and {table.Columns.Count - 10} more columns");
            }
        }

        pack.Content.TextChunks.Add(new TextChunk
        {
            Text = summary.ToString(),
            Location = new ChunkLocation { Section = "schema" }
        });
    }

    private class TableInfo
    {
        public string Name { get; set; } = "";
        public string Type { get; set; } = "table";
        public int RowCount { get; set; }
        public List<ColumnInfo> Columns { get; set; } = new();
    }

    private class ColumnInfo
    {
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public bool NotNull { get; set; }
        public string? DefaultValue { get; set; }
        public bool IsPrimaryKey { get; set; }
    }
}
