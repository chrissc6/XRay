using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Interface for file extractors - each extractor handles specific file types
/// </summary>
public interface IExtractor
{
    /// <summary>
    /// Name of the extractor for logging/telemetry
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Priority of the extractor (lower = higher priority)
    /// </summary>
    int Priority { get; }

    /// <summary>
    /// Check if this extractor can handle the given file
    /// </summary>
    bool CanHandle(string filePath, string detectedMimeType);

    /// <summary>
    /// Extract data from the file and populate the evidence pack
    /// </summary>
    Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default);
}
