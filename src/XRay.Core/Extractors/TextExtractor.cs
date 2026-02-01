using System.Text;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from plain text files (.txt, .json, .xml, .csv, .log, .md, etc.)
/// </summary>
public class TextExtractor : IExtractor
{
    public string Name => "TextExtractor";
    public int Priority => 10;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".text", ".log", ".json", ".xml", ".csv", ".tsv",
        ".md", ".markdown", ".yml", ".yaml", ".ini", ".cfg", ".conf",
        ".html", ".htm", ".css", ".js", ".ts", ".cs", ".py", ".java",
        ".c", ".cpp", ".h", ".hpp", ".sh", ".bash", ".ps1", ".bat", ".cmd",
        ".sql", ".r", ".go", ".rs", ".rb", ".php", ".swift", ".kt",
        ".scala", ".pl", ".lua", ".vim", ".dockerfile", ".gitignore",
        ".env", ".properties", ".toml"
    };

    private static readonly HashSet<string> TextMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/plain", "text/csv", "text/html", "text/xml", "text/css",
        "text/javascript", "text/markdown", "application/json",
        "application/xml", "application/javascript"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || 
               TextMimeTypes.Contains(detectedMimeType) ||
               detectedMimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            
            // Safety check
            if (fileInfo.Length > options.MaxBytes)
            {
                pack.Warnings.Add($"File exceeds max size ({options.MaxBytes} bytes). Reading first {options.MaxBytes} bytes only.");
            }

            var bytesToRead = (int)Math.Min(fileInfo.Length, options.MaxBytes);
            var buffer = new byte[bytesToRead];

            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var bytesRead = await stream.ReadAsync(buffer.AsMemory(0, bytesToRead), cancellationToken);

            // Detect encoding and decode
            var encoding = DetectEncoding(buffer, bytesRead);
            var text = encoding.GetString(buffer, 0, bytesRead);

            // Split into lines for structured output
            var lines = text.Split('\n');
            var lineNumber = 1;

            foreach (var line in lines.Take(options.MaxTextChunks))
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = line.TrimEnd('\r'),
                        Location = new ChunkLocation { LineNumber = lineNumber }
                    });
                }
                lineNumber++;
            }

            if (lines.Length > options.MaxTextChunks)
            {
                pack.Telemetry.Truncated = true;
                pack.Warnings.Add($"Text truncated at {options.MaxTextChunks} lines.");
            }

            // Add encoding to metadata
            pack.Metadata["encoding"] = encoding.WebName;
            pack.Metadata["lineCount"] = lines.Length;
            pack.Metadata["characterCount"] = text.Length;
        }
        catch (Exception ex)
        {
            pack.Errors.Add($"TextExtractor failed: {ex.Message}");
        }
    }

    private static Encoding DetectEncoding(byte[] buffer, int length)
    {
        // Check for BOM
        if (length >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF)
            return Encoding.UTF8;
        if (length >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE)
            return Encoding.Unicode;
        if (length >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF)
            return Encoding.BigEndianUnicode;

        // Default to UTF-8
        return Encoding.UTF8;
    }
}
