namespace XRay.Core.Models;

/// <summary>
/// Options for controlling extraction behavior
/// </summary>
public class ExtractionOptions
{
    /// <summary>
    /// The extraction mode (summary, full, metadata, text, tables, forensic)
    /// </summary>
    public ExtractionMode Mode { get; set; } = ExtractionMode.Summary;

    /// <summary>
    /// Maximum bytes to read from a file
    /// </summary>
    public long MaxBytes { get; set; } = 100 * 1024 * 1024; // 100 MB default

    /// <summary>
    /// Timeout per extractor in milliseconds
    /// </summary>
    public int TimeoutMs { get; set; } = 30000; // 30 seconds default

    /// <summary>
    /// Maximum embedded files to extract from documents
    /// </summary>
    public int MaxEmbedded { get; set; } = 100;

    /// <summary>
    /// Maximum files to extract from archives
    /// </summary>
    public int ZipMaxFiles { get; set; } = 1000;

    /// <summary>
    /// Maximum total bytes to extract from archives
    /// </summary>
    public long ZipMaxTotalBytes { get; set; } = 500 * 1024 * 1024; // 500 MB

    /// <summary>
    /// Maximum recursion depth for nested containers
    /// </summary>
    public int MaxDepth { get; set; } = 5;

    /// <summary>
    /// Whether to process containers recursively
    /// </summary>
    public bool Recursive { get; set; } = true;

    /// <summary>
    /// Maximum rows to include in table output (per table)
    /// </summary>
    public int MaxTableRows { get; set; } = 1000;

    /// <summary>
    /// Maximum text chunks to include
    /// </summary>
    public int MaxTextChunks { get; set; } = 1000;
}

public enum ExtractionMode
{
    /// <summary>
    /// Quick overview - basic info and first chunks
    /// </summary>
    Summary,

    /// <summary>
    /// Extract everything possible
    /// </summary>
    Full,

    /// <summary>
    /// Metadata only - super fast, safe
    /// </summary>
    Metadata,

    /// <summary>
    /// Text content only
    /// </summary>
    Text,

    /// <summary>
    /// Tables only (Excel/CSV)
    /// </summary>
    Tables,

    /// <summary>
    /// Best-effort: strings scan, container scan, file signature
    /// </summary>
    Forensic
}
