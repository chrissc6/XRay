using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using XRay.Core.Models;

namespace XRay.Core.Export;

/// <summary>
/// Exports EvidencePacks in formats optimized for RAG and agent consumption
/// </summary>
public class AgentExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Export as a structured document for embedding/RAG pipelines
    /// </summary>
    public static AgentDocument ToAgentDocument(EvidencePack pack)
    {
        var doc = new AgentDocument
        {
            Id = pack.File.Sha256.Length >= 16 ? pack.File.Sha256[..16] : pack.File.Sha256,
            Source = pack.File.Path,
            FileName = pack.File.FileName,
            FileType = pack.File.DetectedType,
            FileSize = pack.File.SizeBytes,
            ExtractedAt = pack.File.Modified ?? DateTime.UtcNow,
            Checksum = pack.File.Sha256
        };

        // Build chunks for embedding
        var chunks = new List<DocumentChunk>();
        int chunkIndex = 0;

        // Add metadata as a chunk
        if (pack.Metadata.Any())
        {
            var metaText = string.Join("\n", pack.Metadata.Select(kv => $"{kv.Key}: {kv.Value}"));
            chunks.Add(new DocumentChunk
            {
                Id = $"{doc.Id}_meta",
                Index = chunkIndex++,
                Type = "metadata",
                Content = metaText,
                TokenEstimate = EstimateTokens(metaText)
            });
        }

        // Add text chunks
        foreach (var textChunk in pack.Content.TextChunks)
        {
            // Split large text into smaller chunks (~500 tokens each)
            var textParts = SplitIntoChunks(textChunk.Text, maxTokens: 500);
            foreach (var part in textParts)
            {
                var source = textChunk.Location?.Sheet ?? textChunk.Location?.Page?.ToString() ?? null;
                chunks.Add(new DocumentChunk
                {
                    Id = $"{doc.Id}_text_{chunkIndex}",
                    Index = chunkIndex++,
                    Type = "text",
                    Source = source,
                    Content = part,
                    TokenEstimate = EstimateTokens(part)
                });
            }
        }

        // Add tables as structured chunks
        foreach (var table in pack.Content.Tables)
        {
            var tableContent = FormatTableForRag(table);
            chunks.Add(new DocumentChunk
            {
                Id = $"{doc.Id}_table_{chunkIndex}",
                Index = chunkIndex++,
                Type = "table",
                Source = table.Name,
                Content = tableContent,
                TokenEstimate = EstimateTokens(tableContent),
                Metadata = new Dictionary<string, object>
                {
                    ["tableName"] = table.Name,
                    ["rowCount"] = table.RowCount,
                    ["columnCount"] = table.ColumnCount,
                    ["headers"] = table.Headers
                }
            });
        }

        doc.Chunks = chunks;
        doc.TotalChunks = chunks.Count;
        doc.TotalTokens = chunks.Sum(c => c.TokenEstimate);

        return doc;
    }

    /// <summary>
    /// Export as JSONL format for batch processing/fine-tuning
    /// </summary>
    public static string ToJsonLines(IEnumerable<EvidencePack> packs)
    {
        var sb = new StringBuilder();
        foreach (var pack in packs)
        {
            var doc = ToAgentDocument(pack);
            foreach (var chunk in doc.Chunks)
            {
                var line = new
                {
                    id = chunk.Id,
                    source = doc.Source,
                    type = chunk.Type,
                    content = chunk.Content,
                    metadata = new
                    {
                        fileName = doc.FileName,
                        fileType = doc.FileType,
                        chunkIndex = chunk.Index,
                        totalChunks = doc.TotalChunks
                    }
                };
                sb.AppendLine(JsonSerializer.Serialize(line, JsonOptions));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Export as Q&A context format for direct agent consumption
    /// </summary>
    public static string ToQaContext(EvidencePack pack)
    {
        var sb = new StringBuilder();

        sb.AppendLine($"=== FILE: {pack.File.FileName} ===");
        sb.AppendLine($"Type: {pack.File.DetectedType}");
        sb.AppendLine($"Size: {pack.File.SizeBytes:N0} bytes");
        sb.AppendLine($"Path: {pack.File.Path}");
        sb.AppendLine();

        if (pack.Metadata.Any())
        {
            sb.AppendLine("--- METADATA ---");
            foreach (var kv in pack.Metadata.Take(20)) // Limit metadata
            {
                sb.AppendLine($"{kv.Key}: {kv.Value}");
            }
            sb.AppendLine();
        }

        if (pack.Content.TextChunks.Any())
        {
            sb.AppendLine("--- CONTENT ---");
            foreach (var chunk in pack.Content.TextChunks)
            {
                var source = chunk.Location?.Sheet ?? chunk.Location?.Page?.ToString();
                if (!string.IsNullOrWhiteSpace(source))
                    sb.AppendLine($"[{source}]");
                sb.AppendLine(TruncateText(chunk.Text, 5000));
                sb.AppendLine();
            }
        }

        if (pack.Content.Tables.Any())
        {
            sb.AppendLine("--- TABLES ---");
            foreach (var table in pack.Content.Tables)
            {
                sb.AppendLine($"Table: {table.Name} ({table.RowCount} rows, {table.ColumnCount} columns)");
                sb.AppendLine($"Columns: {string.Join(", ", table.Headers)}");
                
                // Show sample data
                if (table.Rows.Any())
                {
                    sb.AppendLine("Sample rows:");
                    foreach (var row in table.Rows.Take(5))
                    {
                        sb.AppendLine("  " + string.Join(" | ", row.Take(10).Select(c => c?.ToString() ?? "")));
                    }
                    if (table.RowCount > 5)
                        sb.AppendLine($"  ... and {table.RowCount - 5} more rows");
                }
                sb.AppendLine();
            }
        }

        if (pack.Warnings.Any())
        {
            sb.AppendLine("--- WARNINGS ---");
            foreach (var warning in pack.Warnings)
                sb.AppendLine($"⚠ {warning}");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Export multiple packs as a combined context
    /// </summary>
    public static string ToQaContext(IEnumerable<EvidencePack> packs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# EXTRACTED DOCUMENTS");
        sb.AppendLine();

        int docNum = 1;
        foreach (var pack in packs)
        {
            sb.AppendLine($"## Document {docNum++}");
            sb.AppendLine(ToQaContext(pack));
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static List<string> SplitIntoChunks(string text, int maxTokens)
    {
        var chunks = new List<string>();
        if (string.IsNullOrEmpty(text)) return chunks;

        // Rough approximation: 1 token ≈ 4 characters
        int maxChars = maxTokens * 4;
        
        var paragraphs = text.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries);
        var currentChunk = new StringBuilder();

        foreach (var para in paragraphs)
        {
            if (currentChunk.Length + para.Length > maxChars && currentChunk.Length > 0)
            {
                chunks.Add(currentChunk.ToString().Trim());
                currentChunk.Clear();
            }
            
            if (para.Length > maxChars)
            {
                // Split very long paragraphs
                for (int i = 0; i < para.Length; i += maxChars)
                {
                    var part = para.Substring(i, Math.Min(maxChars, para.Length - i));
                    chunks.Add(part.Trim());
                }
            }
            else
            {
                currentChunk.AppendLine(para);
            }
        }

        if (currentChunk.Length > 0)
            chunks.Add(currentChunk.ToString().Trim());

        return chunks;
    }

    private static string FormatTableForRag(TableData table)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Table: {table.Name}");
        sb.AppendLine($"Columns: {string.Join(", ", table.Headers)}");
        sb.AppendLine();

        // Format as markdown table (limited rows)
        sb.AppendLine("| " + string.Join(" | ", table.Headers) + " |");
        sb.AppendLine("| " + string.Join(" | ", table.Headers.Select(_ => "---")) + " |");

        foreach (var row in table.Rows.Take(50))
        {
            var cells = row.Select(c => (c?.ToString() ?? "").Replace("|", "\\|").Replace("\n", " "));
            sb.AppendLine("| " + string.Join(" | ", cells) + " |");
        }

        if (table.RowCount > 50)
            sb.AppendLine($"... ({table.RowCount - 50} more rows)");

        return sb.ToString();
    }

    private static int EstimateTokens(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        // Rough approximation: 1 token ≈ 4 characters
        return (int)Math.Ceiling(text.Length / 4.0);
    }

    private static string TruncateText(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
            return text;
        return text[..maxLength] + $"... [truncated, {text.Length - maxLength} more chars]";
    }
}

/// <summary>
/// Document structure optimized for RAG/embedding pipelines
/// </summary>
public class AgentDocument
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FileType { get; set; } = "";
    public long FileSize { get; set; }
    public DateTime ExtractedAt { get; set; }
    public string Checksum { get; set; } = "";
    public int TotalChunks { get; set; }
    public int TotalTokens { get; set; }
    public List<DocumentChunk> Chunks { get; set; } = new();
}

/// <summary>
/// Individual chunk for embedding
/// </summary>
public class DocumentChunk
{
    public string Id { get; set; } = "";
    public int Index { get; set; }
    public string Type { get; set; } = ""; // metadata, text, table
    public string? Source { get; set; }
    public string Content { get; set; } = "";
    public int TokenEstimate { get; set; }
    public Dictionary<string, object>? Metadata { get; set; }
}
