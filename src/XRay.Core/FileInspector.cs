using System.Diagnostics;
using System.Security.Cryptography;
using XRay.Core.Extractors;
using XRay.Core.Models;

namespace XRay.Core;

/// <summary>
/// Main service for inspecting files and producing Evidence Packs
/// </summary>
public class FileInspector
{
    private readonly List<IExtractor> _extractors;
    private readonly bool _enableOcr;

    public FileInspector(bool enableOcr = false)
    {
        _enableOcr = enableOcr;
        
        // Register extractors in priority order
        _extractors = new List<IExtractor>
        {
            new TextExtractor(),
            new XmlExtractor(),
            new JsonExtractor(),
            new YamlExtractor(),
            new ConfigExtractor(),
            new LogExtractor(),
            new CsvExtractor(),
            new HtmlExtractor(),
            new SourceCodeExtractor(),
            new WordExtractor(),
            new PowerPointExtractor(),
            new ExcelExtractor(),
            new RtfExtractor(),
            new MarkdownExtractor(),
            new EBookExtractor(),
            new CalendarExtractor(),
            new EmailExtractor(),
            new DatabaseExtractor(),
            new ArchiveExtractor(),
            new PdfExtractor(),
            new AudioExtractor(),
            new VideoExtractor(),
            new ImageExtractor(),
            new ForensicExtractor() // Always last
        };

        // Add OCR extractor if enabled
        if (_enableOcr)
        {
            // Insert after ImageExtractor
            var imageIndex = _extractors.FindIndex(e => e is ImageExtractor);
            if (imageIndex >= 0)
                _extractors.Insert(imageIndex + 1, new OcrExtractor());
            else
                _extractors.Add(new OcrExtractor());
        }

        // Wire up recursive inspection callback for ArchiveExtractor
        var archiveExtractor = _extractors.OfType<ArchiveExtractor>().FirstOrDefault();
        if (archiveExtractor != null)
        {
            archiveExtractor.InspectChildCallback = InspectChildAsync;
        }
    }

    /// <summary>
    /// Callback for recursive inspection of files within containers
    /// </summary>
    private async Task<EvidencePack> InspectChildAsync(string filePath, ExtractionOptions options, int depth, CancellationToken cancellationToken)
    {
        // Create a new options with reduced depth
        var childOptions = new ExtractionOptions
        {
            Mode = options.Mode,
            MaxBytes = options.MaxBytes,
            TimeoutMs = options.TimeoutMs,
            MaxDepth = options.MaxDepth - depth,
            Recursive = options.Recursive && depth < options.MaxDepth,
            ZipMaxFiles = options.ZipMaxFiles,
            ZipMaxTotalBytes = options.ZipMaxTotalBytes,
            MaxEmbedded = options.MaxEmbedded
        };

        return await InspectAsync(filePath, childOptions, cancellationToken);
    }

    /// <summary>
    /// Inspect a file and produce an Evidence Pack
    /// </summary>
    public async Task<EvidencePack> InspectAsync(string filePath, ExtractionOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new ExtractionOptions();
        var stopwatch = Stopwatch.StartNew();
        var pack = new EvidencePack();

        try
        {
            // Validate file exists
            if (!File.Exists(filePath))
            {
                pack.Status = "error";
                pack.Errors.Add($"File not found: {filePath}");
                return pack;
            }

            var fileInfo = new FileInfo(filePath);

            // Populate basic file info
            pack.File = new FileDetails
            {
                Path = filePath,
                FileName = fileInfo.Name,
                Extension = fileInfo.Extension,
                SizeBytes = fileInfo.Length,
                Created = fileInfo.CreationTimeUtc,
                Modified = fileInfo.LastWriteTimeUtc
            };

            // Size safety check
            if (fileInfo.Length > options.MaxBytes && options.Mode != ExtractionMode.Metadata)
            {
                pack.Warnings.Add($"File size ({fileInfo.Length:N0} bytes) exceeds limit ({options.MaxBytes:N0} bytes). Extraction may be limited.");
            }

            // Calculate SHA-256 hash
            pack.File.Sha256 = await CalculateHashAsync(filePath, cancellationToken);

            // Detect MIME type
            var (mimeType, confidence) = DetectMimeType(filePath);
            pack.File.DetectedType = mimeType;
            pack.File.DetectedTypeConfidence = confidence;

            // If metadata-only mode, we're done
            if (options.Mode == ExtractionMode.Metadata)
            {
                pack.Telemetry.ExtractorsUsed.Add("MetadataOnly");
                stopwatch.Stop();
                pack.Telemetry.TimingMs = stopwatch.ElapsedMilliseconds;
                return pack;
            }

            // Run extractors
            var extractorsRun = new List<string>();
            foreach (var extractor in _extractors.OrderBy(e => e.Priority))
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                if (extractor.CanHandle(filePath, mimeType))
                {
                    // Skip forensic extractor unless in forensic mode or other extractors failed
                    if (extractor is ForensicExtractor && options.Mode != ExtractionMode.Forensic)
                    {
                        // Only run forensic if we have no content yet
                        if (pack.Content.TextChunks.Any() || pack.Content.Tables.Any() || pack.Content.Images.Any())
                            continue;
                    }

                    try
                    {
                        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        cts.CancelAfter(options.TimeoutMs);

                        await extractor.ExtractAsync(filePath, pack, options, cts.Token);
                        extractorsRun.Add(extractor.Name);

                        // For non-full modes, stop after first successful extraction
                        if (options.Mode != ExtractionMode.Full && options.Mode != ExtractionMode.Forensic)
                        {
                            if (pack.Content.TextChunks.Any() || pack.Content.Tables.Any())
                                break;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        pack.Warnings.Add($"Extractor '{extractor.Name}' timed out after {options.TimeoutMs}ms.");
                        pack.Telemetry.SafetyTriggered.Add($"Timeout:{extractor.Name}");
                    }
                    catch (Exception ex)
                    {
                        pack.Errors.Add($"Extractor '{extractor.Name}' failed: {ex.Message}");
                    }
                }
            }

            pack.Telemetry.ExtractorsUsed = extractorsRun;

            // Set status based on results
            if (pack.Errors.Any() && !pack.Content.TextChunks.Any() && !pack.Content.Tables.Any() && !pack.Content.Images.Any())
            {
                pack.Status = "partial";
            }
            else if (pack.Errors.Any())
            {
                pack.Status = "success_with_errors";
            }
        }
        catch (Exception ex)
        {
            pack.Status = "error";
            pack.Errors.Add($"Inspection failed: {ex.Message}");
        }

        stopwatch.Stop();
        pack.Telemetry.TimingMs = stopwatch.ElapsedMilliseconds;

        return pack;
    }

    private async Task<string> CalculateHashAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(filePath);
            using var sha256 = SHA256.Create();
            var hash = await sha256.ComputeHashAsync(stream, cancellationToken);
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
        catch
        {
            return string.Empty;
        }
    }

    private (string mimeType, double confidence) DetectMimeType(string filePath)
    {
        try
        {
            // Read first few bytes for magic number detection
            var buffer = new byte[16];
            using (var stream = File.OpenRead(filePath))
            {
                stream.Read(buffer, 0, buffer.Length);
            }

            var hex = BitConverter.ToString(buffer).Replace("-", "");

            // Check common magic numbers
            var (detected, conf) = hex switch
            {
                var h when h.StartsWith("504B0304") => ("application/zip", 0.95), // ZIP (also XLSX, DOCX, etc.)
                var h when h.StartsWith("504B0506") => ("application/zip", 0.95),
                var h when h.StartsWith("25504446") => ("application/pdf", 0.95), // PDF
                var h when h.StartsWith("D0CF11E0") => ("application/msword", 0.9), // Old Office
                var h when h.StartsWith("FFD8FF") => ("image/jpeg", 0.95),
                var h when h.StartsWith("89504E47") => ("image/png", 0.95),
                var h when h.StartsWith("47494638") => ("image/gif", 0.95),
                var h when h.StartsWith("424D") => ("image/bmp", 0.9),
                var h when h.StartsWith("52494646") => ("audio/wav", 0.8), // RIFF
                var h when h.StartsWith("1F8B08") => ("application/gzip", 0.95),
                var h when h.StartsWith("377ABCAF") => ("application/x-7z-compressed", 0.95),
                var h when h.StartsWith("526172") => ("application/vnd.rar", 0.95),
                var h when h.StartsWith("4D5A") => ("application/x-msdownload", 0.9), // EXE
                var h when h.StartsWith("7F454C46") => ("application/x-elf", 0.9), // ELF
                _ => (null, 0.0)
            };

            if (detected != null)
            {
                // Refine ZIP-based formats by extension
                if (detected == "application/zip")
                {
                    var ext = Path.GetExtension(filePath).ToLowerInvariant();
                    detected = ext switch
                    {
                        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                        _ => detected
                    };
                }
                return (detected, conf);
            }

            // Fallback to extension-based detection
            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            var fallbackMime = GetMimeTypeFromExtension(extension);
            return (fallbackMime, 0.5);
        }
        catch
        {
            return ("application/octet-stream", 0.0);
        }
    }

    private static string GetMimeTypeFromExtension(string extension)
    {
        return extension switch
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
            _ => "application/octet-stream"
        };
    }
}
