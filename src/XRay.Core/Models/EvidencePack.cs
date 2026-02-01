using System.Reflection;
using System.Text.Json.Serialization;

namespace XRay.Core.Models;

/// <summary>
/// The normalized output from inspecting any file - the "Evidence Pack"
/// </summary>
public class EvidencePack
{
    /// <summary>
    /// Schema version for the EvidencePack format. Increment when making breaking changes.
    /// </summary>
    [JsonPropertyName("schemaVersion")]
    [JsonPropertyOrder(-2)]
    public string SchemaVersion { get; set; } = "1.0";

    /// <summary>
    /// Version of the XRay tool that generated this pack.
    /// </summary>
    [JsonPropertyName("toolVersion")]
    [JsonPropertyOrder(-1)]
    public string ToolVersion { get; set; } = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";

    [JsonPropertyName("file")]
    public FileDetails File { get; set; } = new();

    [JsonPropertyName("metadata")]
    public Dictionary<string, object?> Metadata { get; set; } = new();

    [JsonPropertyName("content")]
    public ContentData Content { get; set; } = new();

    [JsonPropertyName("analysis")]
    public AnalysisData Analysis { get; set; } = new();

    [JsonPropertyName("telemetry")]
    public TelemetryData Telemetry { get; set; } = new();

    [JsonPropertyName("errors")]
    public List<string> Errors { get; set; } = new();

    [JsonPropertyName("warnings")]
    public List<string> Warnings { get; set; } = new();

    [JsonPropertyName("status")]
    public string Status { get; set; } = "success";

    /// <summary>
    /// Child evidence packs for files extracted from containers (archives, embedded files)
    /// </summary>
    [JsonPropertyName("children")]
    public List<EvidencePack> Children { get; set; } = new();
}

public class FileDetails
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("extension")]
    public string Extension { get; set; } = string.Empty;

    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("detectedType")]
    public string DetectedType { get; set; } = string.Empty;

    [JsonPropertyName("detectedTypeConfidence")]
    public double DetectedTypeConfidence { get; set; }

    [JsonPropertyName("created")]
    public DateTime? Created { get; set; }

    [JsonPropertyName("modified")]
    public DateTime? Modified { get; set; }
}

public class ContentData
{
    [JsonPropertyName("textChunks")]
    public List<TextChunk> TextChunks { get; set; } = new();

    [JsonPropertyName("tables")]
    public List<TableData> Tables { get; set; } = new();

    [JsonPropertyName("images")]
    public List<ImageInfo> Images { get; set; } = new();

    [JsonPropertyName("attachments")]
    public List<AttachmentInfo> Attachments { get; set; } = new();
}

public class TextChunk
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public ChunkLocation? Location { get; set; }
}

public class ChunkLocation
{
    [JsonPropertyName("page")]
    public int? Page { get; set; }

    [JsonPropertyName("paragraph")]
    public int? Paragraph { get; set; }

    [JsonPropertyName("sheet")]
    public string? Sheet { get; set; }

    [JsonPropertyName("cell")]
    public string? Cell { get; set; }

    [JsonPropertyName("lineNumber")]
    public int? LineNumber { get; set; }

    [JsonPropertyName("section")]
    public string? Section { get; set; }
}

public class TableData
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("headers")]
    public List<string> Headers { get; set; } = new();

    [JsonPropertyName("rows")]
    public List<List<object?>> Rows { get; set; } = new();

    [JsonPropertyName("rowCount")]
    public int RowCount { get; set; }

    [JsonPropertyName("columnCount")]
    public int ColumnCount { get; set; }
}

public class ImageInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("format")]
    public string Format { get; set; } = string.Empty;

    [JsonPropertyName("width")]
    public int? Width { get; set; }

    [JsonPropertyName("height")]
    public int? Height { get; set; }

    [JsonPropertyName("exif")]
    public Dictionary<string, string> Exif { get; set; } = new();
}

public class AttachmentInfo
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }
}

public class AnalysisData
{
    [JsonPropertyName("stringsPreview")]
    public List<string> StringsPreview { get; set; } = new();

    [JsonPropertyName("containerInfo")]
    public ContainerInfo? ContainerInfo { get; set; }

    [JsonPropertyName("fileSignature")]
    public string? FileSignature { get; set; }

    [JsonPropertyName("hexPreview")]
    public string? HexPreview { get; set; }
}

public class ContainerInfo
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("entries")]
    public List<string> Entries { get; set; } = new();

    [JsonPropertyName("entryCount")]
    public int EntryCount { get; set; }
}

public class TelemetryData
{
    [JsonPropertyName("extractorsUsed")]
    public List<string> ExtractorsUsed { get; set; } = new();

    [JsonPropertyName("timingMs")]
    public long TimingMs { get; set; }

    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }

    [JsonPropertyName("safetyTriggered")]
    public List<string> SafetyTriggered { get; set; } = new();
}
