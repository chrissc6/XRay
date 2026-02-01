using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from PDF files
/// </summary>
public class PdfExtractor : IExtractor
{
    public string Name => "PdfExtractor";
    public int Priority => 30;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                using var document = PdfDocument.Open(filePath);

                pack.Metadata["pageCount"] = document.NumberOfPages;
                pack.Metadata["pdfVersion"] = document.Version.ToString();

                // Extract document info if available
                var info = document.Information;
                if (!string.IsNullOrEmpty(info.Title))
                    pack.Metadata["title"] = info.Title;
                if (!string.IsNullOrEmpty(info.Author))
                    pack.Metadata["author"] = info.Author;
                if (!string.IsNullOrEmpty(info.Subject))
                    pack.Metadata["subject"] = info.Subject;
                if (!string.IsNullOrEmpty(info.Keywords))
                    pack.Metadata["keywords"] = info.Keywords;
                if (!string.IsNullOrEmpty(info.Creator))
                    pack.Metadata["creator"] = info.Creator;
                if (!string.IsNullOrEmpty(info.Producer))
                    pack.Metadata["producer"] = info.Producer;
                if (!string.IsNullOrEmpty(info.CreationDate))
                    pack.Metadata["creationDate"] = info.CreationDate;
                if (!string.IsNullOrEmpty(info.ModifiedDate))
                    pack.Metadata["modifiedDate"] = info.ModifiedDate;

                var chunkCount = 0;
                var totalCharacters = 0;

                foreach (var page in document.GetPages())
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    if (chunkCount >= options.MaxTextChunks)
                    {
                        pack.Telemetry.Truncated = true;
                        pack.Warnings.Add($"Text extraction truncated at {options.MaxTextChunks} chunks.");
                        break;
                    }

                    var text = page.Text;
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        totalCharacters += text.Length;
                        pack.Content.TextChunks.Add(new TextChunk
                        {
                            Text = text,
                            Location = new ChunkLocation { Page = page.Number }
                        });
                        chunkCount++;
                    }

                    // Count images on page
                    try
                    {
                        var images = page.GetImages().ToList();
                        foreach (var image in images)
                        {
                            pack.Content.Images.Add(new ImageInfo
                            {
                                Name = $"Page{page.Number}_Image{pack.Content.Images.Count + 1}",
                                Width = (int)image.Bounds.Width,
                                Height = (int)image.Bounds.Height,
                                Format = "embedded"
                            });
                        }
                    }
                    catch
                    {
                        // Some PDFs have issues with image extraction - continue
                    }
                }

                pack.Metadata["totalCharacters"] = totalCharacters;
                pack.Metadata["imageCount"] = pack.Content.Images.Count;

                if (totalCharacters == 0)
                {
                    pack.Warnings.Add("No text extracted from PDF. It may be scanned/image-based. Consider OCR.");
                }
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                                                       ex.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase))
            {
                pack.Errors.Add("PdfExtractor: PDF is password protected or encrypted");
            }
            catch (InvalidDataException ex)
            {
                pack.Errors.Add($"PdfExtractor: PDF appears corrupt or invalid - {ex.Message}");
            }
            catch (IOException ex)
            {
                pack.Errors.Add($"PdfExtractor: I/O error reading PDF - {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                pack.Errors.Add($"PdfExtractor: Access denied - {ex.Message}");
            }
            catch (OutOfMemoryException)
            {
                pack.Errors.Add("PdfExtractor: PDF too large - out of memory");
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"PdfExtractor: Unexpected error - {ex.Message}");
            }
        }, cancellationToken);
    }
}
