using System.Text.Json;
using System.Text.Json.Serialization;
using DiffPlex;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;
using XRay.Core.Models;

namespace XRay.Core.Comparison;

/// <summary>
/// Compares two Evidence Packs and produces a diff report
/// </summary>
public class FileDiffer
{
    private readonly FileInspector _inspector;

    public FileDiffer()
    {
        _inspector = new FileInspector();
    }

    /// <summary>
    /// Compare two files and produce a diff report
    /// </summary>
    public async Task<DiffReport> DiffFilesAsync(
        string file1Path, 
        string file2Path, 
        ExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new ExtractionOptions { Mode = ExtractionMode.Full };

        // Inspect both files
        var pack1Task = _inspector.InspectAsync(file1Path, options, cancellationToken);
        var pack2Task = _inspector.InspectAsync(file2Path, options, cancellationToken);

        await Task.WhenAll(pack1Task, pack2Task);

        var pack1 = pack1Task.Result;
        var pack2 = pack2Task.Result;

        return DiffPacks(pack1, pack2);
    }

    /// <summary>
    /// Compare two Evidence Packs directly
    /// </summary>
    public DiffReport DiffPacks(EvidencePack pack1, EvidencePack pack2)
    {
        var report = new DiffReport
        {
            File1 = new FileSummary
            {
                Path = pack1.File.Path,
                FileName = pack1.File.FileName,
                Size = pack1.File.SizeBytes,
                Hash = pack1.File.Sha256,
                Type = pack1.File.DetectedType
            },
            File2 = new FileSummary
            {
                Path = pack2.File.Path,
                FileName = pack2.File.FileName,
                Size = pack2.File.SizeBytes,
                Hash = pack2.File.Sha256,
                Type = pack2.File.DetectedType
            },
            GeneratedAt = DateTime.UtcNow
        };

        // Quick check: identical files?
        if (pack1.File.Sha256 == pack2.File.Sha256)
        {
            report.Identical = true;
            report.Summary = "Files are identical (same SHA-256 hash)";
            return report;
        }

        report.Identical = false;

        // Compare metadata
        report.MetadataDiff = CompareMetadata(pack1.Metadata, pack2.Metadata);

        // Compare text content
        report.TextDiff = CompareTextContent(pack1, pack2);

        // Compare tables
        report.TableDiff = CompareTables(pack1, pack2);

        // Compare structure
        report.StructureDiff = CompareStructure(pack1, pack2);

        // Generate summary
        report.Summary = GenerateSummary(report);

        return report;
    }

    private MetadataDiff CompareMetadata(Dictionary<string, object?> meta1, Dictionary<string, object?> meta2)
    {
        var diff = new MetadataDiff();

        var allKeys = meta1.Keys.Union(meta2.Keys).Distinct();

        foreach (var key in allKeys)
        {
            var has1 = meta1.TryGetValue(key, out var val1);
            var has2 = meta2.TryGetValue(key, out var val2);

            if (has1 && !has2)
            {
                diff.Removed.Add(new MetadataChange { Key = key, OldValue = val1?.ToString() });
            }
            else if (!has1 && has2)
            {
                diff.Added.Add(new MetadataChange { Key = key, NewValue = val2?.ToString() });
            }
            else if (has1 && has2)
            {
                var str1 = JsonSerializer.Serialize(val1);
                var str2 = JsonSerializer.Serialize(val2);
                if (str1 != str2)
                {
                    diff.Changed.Add(new MetadataChange 
                    { 
                        Key = key, 
                        OldValue = val1?.ToString(), 
                        NewValue = val2?.ToString() 
                    });
                }
            }
        }

        return diff;
    }

    private TextDiff CompareTextContent(EvidencePack pack1, EvidencePack pack2)
    {
        var diff = new TextDiff();

        // Combine all text chunks into single strings
        var text1 = string.Join("\n", pack1.Content.TextChunks.Select(c => c.Text));
        var text2 = string.Join("\n", pack2.Content.TextChunks.Select(c => c.Text));

        if (string.IsNullOrEmpty(text1) && string.IsNullOrEmpty(text2))
        {
            diff.HasChanges = false;
            return diff;
        }

        // Use DiffPlex for side-by-side diff
        var diffBuilder = new InlineDiffBuilder(new Differ());
        var diffResult = diffBuilder.BuildDiffModel(text1, text2);

        diff.HasChanges = diffResult.Lines.Any(l => l.Type != ChangeType.Unchanged);
        diff.LinesAdded = diffResult.Lines.Count(l => l.Type == ChangeType.Inserted);
        diff.LinesRemoved = diffResult.Lines.Count(l => l.Type == ChangeType.Deleted);
        diff.LinesModified = diffResult.Lines.Count(l => l.Type == ChangeType.Modified);

        // Store a preview of changes (first 50 changed lines)
        diff.ChangePreview = diffResult.Lines
            .Where(l => l.Type != ChangeType.Unchanged)
            .Take(50)
            .Select(l => new LineDiff
            {
                Type = l.Type.ToString(),
                Text = l.Text,
                Position = l.Position
            })
            .ToList();

        return diff;
    }

    private TableDiff CompareTables(EvidencePack pack1, EvidencePack pack2)
    {
        var diff = new TableDiff();

        var tables1 = pack1.Content.Tables.ToDictionary(t => t.Name);
        var tables2 = pack2.Content.Tables.ToDictionary(t => t.Name);

        var allTableNames = tables1.Keys.Union(tables2.Keys).Distinct();

        foreach (var name in allTableNames)
        {
            var has1 = tables1.TryGetValue(name, out var table1);
            var has2 = tables2.TryGetValue(name, out var table2);

            if (has1 && !has2)
            {
                diff.RemovedTables.Add(name);
            }
            else if (!has1 && has2)
            {
                diff.AddedTables.Add(name);
            }
            else if (has1 && has2)
            {
                var tableDiff = CompareTable(table1!, table2!);
                if (tableDiff.HasChanges)
                {
                    diff.ModifiedTables.Add(tableDiff);
                }
            }
        }

        return diff;
    }

    private TableChanges CompareTable(TableData table1, TableData table2)
    {
        var changes = new TableChanges { TableName = table1.Name };

        // Compare row counts
        changes.RowCountDelta = table2.RowCount - table1.RowCount;
        changes.ColumnCountDelta = table2.ColumnCount - table1.ColumnCount;

        // Compare headers
        var headers1 = new HashSet<string>(table1.Headers);
        var headers2 = new HashSet<string>(table2.Headers);
        
        changes.AddedColumns = headers2.Except(headers1).ToList();
        changes.RemovedColumns = headers1.Except(headers2).ToList();

        // Simple row comparison (by index for now)
        int commonRows = Math.Min(table1.Rows.Count, table2.Rows.Count);
        int changedRows = 0;

        for (int i = 0; i < commonRows; i++)
        {
            var row1 = JsonSerializer.Serialize(table1.Rows[i]);
            var row2 = JsonSerializer.Serialize(table2.Rows[i]);
            if (row1 != row2)
            {
                changedRows++;
            }
        }

        changes.ModifiedRowCount = changedRows;
        changes.HasChanges = changes.RowCountDelta != 0 || 
                             changes.ColumnCountDelta != 0 || 
                             changes.ModifiedRowCount > 0 ||
                             changes.AddedColumns.Any() ||
                             changes.RemovedColumns.Any();

        return changes;
    }

    private StructureDiff CompareStructure(EvidencePack pack1, EvidencePack pack2)
    {
        var diff = new StructureDiff();

        // Compare image counts
        diff.ImageCountDelta = pack2.Content.Images.Count - pack1.Content.Images.Count;

        // Compare attachment counts
        diff.AttachmentCountDelta = pack2.Content.Attachments.Count - pack1.Content.Attachments.Count;

        // Compare children (for archives)
        diff.ChildCountDelta = pack2.Children.Count - pack1.Children.Count;

        // Type changed?
        diff.TypeChanged = pack1.File.DetectedType != pack2.File.DetectedType;
        if (diff.TypeChanged)
        {
            diff.OldType = pack1.File.DetectedType;
            diff.NewType = pack2.File.DetectedType;
        }

        // Size delta
        diff.SizeDelta = pack2.File.SizeBytes - pack1.File.SizeBytes;

        return diff;
    }

    private string GenerateSummary(DiffReport report)
    {
        var parts = new List<string>();

        if (report.Identical)
            return "Files are identical";

        // Size change
        if (report.StructureDiff.SizeDelta != 0)
        {
            var direction = report.StructureDiff.SizeDelta > 0 ? "larger" : "smaller";
            parts.Add($"Size: {Math.Abs(report.StructureDiff.SizeDelta):N0} bytes {direction}");
        }

        // Type change
        if (report.StructureDiff.TypeChanged)
        {
            parts.Add($"Type changed: {report.StructureDiff.OldType} -> {report.StructureDiff.NewType}");
        }

        // Metadata changes
        var metaChanges = report.MetadataDiff.Added.Count + 
                         report.MetadataDiff.Removed.Count + 
                         report.MetadataDiff.Changed.Count;
        if (metaChanges > 0)
        {
            parts.Add($"Metadata: {metaChanges} change(s)");
        }

        // Text changes
        if (report.TextDiff.HasChanges)
        {
            parts.Add($"Text: +{report.TextDiff.LinesAdded}/-{report.TextDiff.LinesRemoved} lines");
        }

        // Table changes
        var tableChanges = report.TableDiff.AddedTables.Count + 
                          report.TableDiff.RemovedTables.Count + 
                          report.TableDiff.ModifiedTables.Count;
        if (tableChanges > 0)
        {
            parts.Add($"Tables: {tableChanges} change(s)");
        }

        return parts.Any() ? string.Join("; ", parts) : "Minor differences detected";
    }
}

// ===== DIFF REPORT MODELS =====

public class DiffReport
{
    [JsonPropertyName("file1")]
    public FileSummary File1 { get; set; } = new();

    [JsonPropertyName("file2")]
    public FileSummary File2 { get; set; } = new();

    [JsonPropertyName("identical")]
    public bool Identical { get; set; }

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = "";

    [JsonPropertyName("generatedAt")]
    public DateTime GeneratedAt { get; set; }

    [JsonPropertyName("metadataDiff")]
    public MetadataDiff MetadataDiff { get; set; } = new();

    [JsonPropertyName("textDiff")]
    public TextDiff TextDiff { get; set; } = new();

    [JsonPropertyName("tableDiff")]
    public TableDiff TableDiff { get; set; } = new();

    [JsonPropertyName("structureDiff")]
    public StructureDiff StructureDiff { get; set; } = new();
}

public class FileSummary
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("hash")]
    public string Hash { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "";
}

public class MetadataDiff
{
    [JsonPropertyName("added")]
    public List<MetadataChange> Added { get; set; } = new();

    [JsonPropertyName("removed")]
    public List<MetadataChange> Removed { get; set; } = new();

    [JsonPropertyName("changed")]
    public List<MetadataChange> Changed { get; set; } = new();
}

public class MetadataChange
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = "";

    [JsonPropertyName("oldValue")]
    public string? OldValue { get; set; }

    [JsonPropertyName("newValue")]
    public string? NewValue { get; set; }
}

public class TextDiff
{
    [JsonPropertyName("hasChanges")]
    public bool HasChanges { get; set; }

    [JsonPropertyName("linesAdded")]
    public int LinesAdded { get; set; }

    [JsonPropertyName("linesRemoved")]
    public int LinesRemoved { get; set; }

    [JsonPropertyName("linesModified")]
    public int LinesModified { get; set; }

    [JsonPropertyName("changePreview")]
    public List<LineDiff> ChangePreview { get; set; } = new();
}

public class LineDiff
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("text")]
    public string Text { get; set; } = "";

    [JsonPropertyName("position")]
    public int? Position { get; set; }
}

public class TableDiff
{
    [JsonPropertyName("addedTables")]
    public List<string> AddedTables { get; set; } = new();

    [JsonPropertyName("removedTables")]
    public List<string> RemovedTables { get; set; } = new();

    [JsonPropertyName("modifiedTables")]
    public List<TableChanges> ModifiedTables { get; set; } = new();
}

public class TableChanges
{
    [JsonPropertyName("tableName")]
    public string TableName { get; set; } = "";

    [JsonPropertyName("hasChanges")]
    public bool HasChanges { get; set; }

    [JsonPropertyName("rowCountDelta")]
    public int RowCountDelta { get; set; }

    [JsonPropertyName("columnCountDelta")]
    public int ColumnCountDelta { get; set; }

    [JsonPropertyName("addedColumns")]
    public List<string> AddedColumns { get; set; } = new();

    [JsonPropertyName("removedColumns")]
    public List<string> RemovedColumns { get; set; } = new();

    [JsonPropertyName("modifiedRowCount")]
    public int ModifiedRowCount { get; set; }
}

public class StructureDiff
{
    [JsonPropertyName("sizeDelta")]
    public long SizeDelta { get; set; }

    [JsonPropertyName("typeChanged")]
    public bool TypeChanged { get; set; }

    [JsonPropertyName("oldType")]
    public string? OldType { get; set; }

    [JsonPropertyName("newType")]
    public string? NewType { get; set; }

    [JsonPropertyName("imageCountDelta")]
    public int ImageCountDelta { get; set; }

    [JsonPropertyName("attachmentCountDelta")]
    public int AttachmentCountDelta { get; set; }

    [JsonPropertyName("childCountDelta")]
    public int ChildCountDelta { get; set; }
}
