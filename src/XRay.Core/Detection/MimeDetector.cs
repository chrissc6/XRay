using MimeDetective;
using MimeDetective.Definitions;
using MimeDetective.Definitions.Licensing;

namespace XRay.Core.Detection;

/// <summary>
/// Interface for MIME type detection
/// </summary>
public interface IMimeDetector
{
    /// <summary>
    /// Detect the MIME type of a file
    /// </summary>
    /// <param name="filePath">Path to the file</param>
    /// <returns>Detected MIME type and confidence score (0.0-1.0)</returns>
    (string MimeType, double Confidence) Detect(string filePath);

    /// <summary>
    /// Detect the MIME type from a stream
    /// </summary>
    /// <param name="stream">Stream containing file content</param>
    /// <param name="fileName">Optional filename for extension-based fallback</param>
    /// <returns>Detected MIME type and confidence score (0.0-1.0)</returns>
    (string MimeType, double Confidence) Detect(Stream stream, string? fileName = null);
}

/// <summary>
/// MIME type detector using the Mime-Detective library
/// </summary>
public class MimeDetector : IMimeDetector
{
    private readonly IContentInspector _inspector;

    public MimeDetector()
    {
        // Use exhaustive definitions for maximum format coverage
        var definitions = new ExhaustiveBuilder
        {
            UsageType = UsageType.PersonalNonCommercial
        }.Build();

        _inspector = new ContentInspectorBuilder
        {
            Definitions = definitions
        }.Build();
    }

    public (string MimeType, double Confidence) Detect(string filePath)
    {
        try
        {
            var results = _inspector.Inspect(filePath);
            return GetBestMatch(results, Path.GetExtension(filePath));
        }
        catch
        {
            return FallbackDetection(filePath);
        }
    }

    public (string MimeType, double Confidence) Detect(Stream stream, string? fileName = null)
    {
        try
        {
            var results = _inspector.Inspect(stream);
            var extension = fileName != null ? Path.GetExtension(fileName) : null;
            return GetBestMatch(results, extension);
        }
        catch
        {
            return ("application/octet-stream", 0.0);
        }
    }

    private static (string MimeType, double Confidence) GetBestMatch(
        IEnumerable<MimeDetective.Engine.DefinitionMatch> results, 
        string? extension)
    {
        var resultList = results.ToList();
        
        if (resultList.Count == 0)
        {
            // Fall back to extension-based detection
            if (!string.IsNullOrEmpty(extension))
            {
                var mimeFromExt = GetMimeTypeFromExtension(extension);
                return (mimeFromExt, 0.5);
            }
            return ("application/octet-stream", 0.0);
        }

        // Get the best match by points (higher is better)
        var best = resultList
            .OrderByDescending(r => r.Points)
            .First();

        var mimeType = best.Definition.File.MimeType ?? "application/octet-stream";
        
        // Calculate confidence based on match points and number of results
        // More points and fewer ambiguous matches = higher confidence
        double confidence = Math.Min(1.0, best.Points / 100.0);
        if (resultList.Count == 1 && best.Points >= 50)
        {
            confidence = 0.95; // High confidence for single strong match
        }
        else if (resultList.Count > 3)
        {
            confidence *= 0.8; // Reduce confidence if many potential matches
        }

        // Refine ZIP-based formats by extension
        if (mimeType == "application/zip" && !string.IsNullOrEmpty(extension))
        {
            mimeType = extension.ToLowerInvariant() switch
            {
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                ".jar" => "application/java-archive",
                ".apk" => "application/vnd.android.package-archive",
                ".epub" => "application/epub+zip",
                ".odt" => "application/vnd.oasis.opendocument.text",
                ".ods" => "application/vnd.oasis.opendocument.spreadsheet",
                ".odp" => "application/vnd.oasis.opendocument.presentation",
                _ => mimeType
            };
        }

        return (mimeType, confidence);
    }

    private static (string MimeType, double Confidence) FallbackDetection(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        var mimeType = GetMimeTypeFromExtension(extension);
        return (mimeType, 0.5);
    }

    private static string GetMimeTypeFromExtension(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".txt" => "text/plain",
            ".html" or ".htm" => "text/html",
            ".css" => "text/css",
            ".js" => "application/javascript",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".csv" => "text/csv",
            ".md" => "text/markdown",
            ".pdf" => "application/pdf",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".ppt" => "application/vnd.ms-powerpoint",
            ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".svg" => "image/svg+xml",
            ".webp" => "image/webp",
            ".ico" => "image/x-icon",
            ".tif" or ".tiff" => "image/tiff",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".mp4" => "video/mp4",
            ".avi" => "video/x-msvideo",
            ".zip" => "application/zip",
            ".gz" or ".gzip" => "application/gzip",
            ".tar" => "application/x-tar",
            ".rar" => "application/vnd.rar",
            ".7z" => "application/x-7z-compressed",
            ".py" => "text/x-python",
            ".cs" => "text/x-csharp",
            ".java" => "text/x-java-source",
            ".rb" => "text/x-ruby",
            ".php" => "text/x-php",
            ".ts" => "text/typescript",
            ".tsx" => "text/tsx",
            ".jsx" => "text/jsx",
            ".yaml" or ".yml" => "text/yaml",
            ".log" => "text/plain",
            ".ini" or ".cfg" => "text/plain",
            ".sql" => "application/sql",
            ".db" or ".sqlite" or ".sqlite3" => "application/x-sqlite3",
            _ => "application/octet-stream"
        };
    }
}
