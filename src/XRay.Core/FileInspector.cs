using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using XRay.Core.Detection;
using XRay.Core.Extractors;
using XRay.Core.Models;

namespace XRay.Core;

/// <summary>
/// Main service for inspecting files and producing Evidence Packs
/// </summary>
public class FileInspector
{
    private readonly List<IExtractor> _extractors;
    private readonly IMimeDetector _mimeDetector;

    /// <summary>
    /// Creates a FileInspector with extractors and MIME detector from DI
    /// </summary>
    /// <param name="extractors">Extractors injected via DI</param>
    /// <param name="mimeDetector">MIME type detector</param>
    [ActivatorUtilitiesConstructor]
    public FileInspector(IEnumerable<IExtractor> extractors, IMimeDetector mimeDetector)
    {
        _extractors = extractors.OrderBy(e => e.Priority).ToList();
        _mimeDetector = mimeDetector;
        WireUpArchiveCallback();
    }

    /// <summary>
    /// Creates a FileInspector with default extractors (backward compatibility)
    /// </summary>
    /// <param name="enableOcr">Whether to enable OCR extraction</param>
    /// <param name="tessdataPath">Optional path to tessdata for OCR</param>
    public FileInspector(bool enableOcr = false, string? tessdataPath = null)
    {
        _mimeDetector = new MimeDetector();
        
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
        if (enableOcr)
        {
            // Insert after ImageExtractor
            var imageIndex = _extractors.FindIndex(e => e is ImageExtractor);
            if (imageIndex >= 0)
                _extractors.Insert(imageIndex + 1, new OcrExtractor(tessdataPath));
            else
                _extractors.Add(new OcrExtractor(tessdataPath));
        }

        WireUpArchiveCallback();
    }

    /// <summary>
    /// Wires up the recursive inspection callback for ArchiveExtractor
    /// </summary>
    private void WireUpArchiveCallback()
    {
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
        return _mimeDetector.Detect(filePath);
    }
}
