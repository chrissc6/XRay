using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Last-resort extractor that attempts to extract any useful information from unknown files
/// </summary>
public class ForensicExtractor : IExtractor
{
    public string Name => "ForensicExtractor";
    public int Priority => 1000; // Lowest priority - runs last

    // Common file signatures (magic bytes)
    private static readonly Dictionary<string, string> FileSignatures = new()
    {
        { "504B0304", "ZIP archive (or Office OpenXML)" },
        { "504B0506", "ZIP archive (empty)" },
        { "504B0708", "ZIP archive (spanned)" },
        { "25504446", "PDF document" },
        { "D0CF11E0", "Microsoft Compound File (DOC/XLS/PPT)" },
        { "FFD8FF", "JPEG image" },
        { "89504E47", "PNG image" },
        { "47494638", "GIF image" },
        { "424D", "BMP image" },
        { "52494646", "RIFF (WAV/AVI)" },
        { "1F8B08", "GZIP archive" },
        { "377ABCAF", "7-Zip archive" },
        { "526172211A07", "RAR archive" },
        { "4D5A", "Windows executable (EXE/DLL)" },
        { "7F454C46", "Linux ELF executable" },
        { "CAFEBABE", "Java class file" },
        { "255044462D", "PDF document" },
        { "3C3F786D6C", "XML document" },
        { "7B", "JSON (starts with {)" },
        { "5B", "JSON array (starts with [)" },
        { "EFBBBF", "UTF-8 BOM" },
        { "FFFE", "UTF-16 LE BOM" },
        { "FEFF", "UTF-16 BE BOM" }
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        // Forensic extractor can handle anything
        return true;
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var fileInfo = new FileInfo(filePath);
                var bytesToRead = (int)Math.Min(fileInfo.Length, Math.Min(options.MaxBytes, 64 * 1024)); // Read up to 64KB for forensic analysis
                var buffer = new byte[bytesToRead];

                using (var stream = File.OpenRead(filePath))
                {
                    stream.Read(buffer, 0, bytesToRead);
                }

                // File signature detection
                var hexSignature = BitConverter.ToString(buffer.Take(16).ToArray()).Replace("-", "");
                pack.Analysis.FileSignature = hexSignature;

                foreach (var sig in FileSignatures)
                {
                    if (hexSignature.StartsWith(sig.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        pack.Metadata["signatureMatch"] = sig.Value;
                        break;
                    }
                }

                // Hex preview (first 256 bytes)
                var hexPreview = BitConverter.ToString(buffer.Take(256).ToArray()).Replace("-", " ");
                pack.Analysis.HexPreview = hexPreview;

                // Extract printable strings
                var strings = ExtractStrings(buffer, minLength: 4);
                pack.Analysis.StringsPreview = strings.Take(100).ToList();

                if (strings.Count > 100)
                {
                    pack.Warnings.Add($"Strings preview limited to 100 (found {strings.Count}).");
                }

                pack.Metadata["printableStringCount"] = strings.Count;
                pack.Metadata["forensicBytesAnalyzed"] = bytesToRead;
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"ForensicExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static List<string> ExtractStrings(byte[] data, int minLength = 4)
    {
        var strings = new List<string>();
        var current = new StringBuilder();

        foreach (var b in data)
        {
            // Check if printable ASCII
            if (b >= 32 && b < 127)
            {
                current.Append((char)b);
            }
            else
            {
                if (current.Length >= minLength)
                {
                    var str = current.ToString().Trim();
                    if (!string.IsNullOrWhiteSpace(str) && IsInteresting(str))
                    {
                        strings.Add(str);
                    }
                }
                current.Clear();
            }
        }

        // Don't forget the last string
        if (current.Length >= minLength)
        {
            var str = current.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(str) && IsInteresting(str))
            {
                strings.Add(str);
            }
        }

        return strings.Distinct().ToList();
    }

    private static bool IsInteresting(string s)
    {
        // Filter out common noise
        if (s.Length < 4) return false;
        if (s.All(c => c == s[0])) return false; // All same character
        if (Regex.IsMatch(s, @"^[\d\s\.\-]+$")) return false; // Just numbers/punctuation
        return true;
    }
}
