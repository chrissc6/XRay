using System.Text;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// OCR extractor using Tesseract for extracting text from images
/// </summary>
public class OcrExtractor : IExtractor
{
    private static readonly HashSet<string> SupportedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/jpg", "image/tiff", "image/bmp", "image/gif"
    };

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".tiff", ".tif", ".bmp", ".gif"
    };

    private readonly string? _tessDataPath;
    private readonly string _language;

    public string Name => "OcrExtractor";
    public int Priority => 25; // Lower priority than ImageExtractor

    public OcrExtractor(string? tessDataPath = null, string language = "eng")
    {
        _tessDataPath = tessDataPath ?? FindTessDataPath();
        _language = language;
    }

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var extension = Path.GetExtension(filePath);
        return SupportedTypes.Contains(detectedMimeType) || SupportedExtensions.Contains(extension);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        // OCR is optional - skip if tessdata not found
        if (string.IsNullOrEmpty(_tessDataPath) || !Directory.Exists(_tessDataPath))
        {
            pack.Warnings.Add("OCR skipped: Tesseract data files not found. Set TESSDATA_PREFIX environment variable or install tessdata.");
            return;
        }

        try
        {
            var imageBytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
            var ocrText = await Task.Run(() => PerformOcr(imageBytes), cancellationToken);

            if (!string.IsNullOrWhiteSpace(ocrText))
            {
                pack.Content.TextChunks.Add(new TextChunk
                {
                    Text = ocrText,
                    Location = new ChunkLocation { Page = 1 }
                });

                pack.Metadata["ocrEngine"] = "Tesseract";
                pack.Metadata["ocrLanguage"] = _language;
                pack.Metadata["ocrCharacterCount"] = ocrText.Length;
                pack.Metadata["ocrWordCount"] = ocrText.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
            }
            else
            {
                pack.Warnings.Add("OCR produced no text - image may be blank or not contain recognizable text");
            }
        }
        catch (Exception ex)
        {
            pack.Warnings.Add($"OCR failed: {ex.Message}");
        }
    }

    private string PerformOcr(byte[] imageData)
    {
        try
        {
            using var engine = new Tesseract.TesseractEngine(_tessDataPath!, _language, Tesseract.EngineMode.Default);
            using var img = Tesseract.Pix.LoadFromMemory(imageData);
            using var page = engine.Process(img);
            
            var text = page.GetText();
            var confidence = page.GetMeanConfidence();

            // Only return text if confidence is reasonable
            if (confidence < 0.3f && !string.IsNullOrWhiteSpace(text))
            {
                return $"[Low confidence OCR ({confidence:P0})]\n{text}";
            }

            return text?.Trim() ?? "";
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Tesseract OCR error: {ex.Message}", ex);
        }
    }

    private static string? FindTessDataPath()
    {
        // Check environment variable first
        var envPath = Environment.GetEnvironmentVariable("TESSDATA_PREFIX");
        if (!string.IsNullOrEmpty(envPath) && Directory.Exists(envPath))
            return envPath;

        // Common installation paths
        var possiblePaths = new[]
        {
            // Windows
            @"C:\Program Files\Tesseract-OCR\tessdata",
            @"C:\Program Files (x86)\Tesseract-OCR\tessdata",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tesseract-OCR", "tessdata"),
            
            // Linux
            "/usr/share/tesseract-ocr/4.00/tessdata",
            "/usr/share/tesseract-ocr/tessdata",
            "/usr/local/share/tessdata",
            
            // macOS (Homebrew)
            "/usr/local/share/tessdata",
            "/opt/homebrew/share/tessdata"
        };

        foreach (var path in possiblePaths)
        {
            if (Directory.Exists(path))
                return path;
        }

        return null;
    }
}
