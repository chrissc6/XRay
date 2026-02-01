using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using A = DocumentFormat.OpenXml.Drawing;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from PowerPoint presentations (.pptx, .pptm)
/// </summary>
public class PowerPointExtractor : IExtractor
{
    public string Name => "PowerPointExtractor";
    public int Priority => 16; // After Word, before Excel

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pptx", ".pptm", ".ppsx", ".ppsm"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "application/vnd.ms-powerpoint.presentation.macroEnabled.12",
        "application/vnd.openxmlformats-officedocument.presentationml.slideshow",
        "application/vnd.ms-powerpoint.slideshow.macroEnabled.12"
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
                using var doc = PresentationDocument.Open(filePath, false);
                
                // Extract document properties/metadata
                ExtractMetadata(doc, pack);

                // Extract slide content
                if (options.Mode != ExtractionMode.Metadata)
                {
                    ExtractSlideContent(doc, pack, options, cancellationToken);
                }

                // Extract embedded images info
                if (options.Mode == ExtractionMode.Full)
                {
                    ExtractImageInfo(doc, pack);
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"PowerPointExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractMetadata(PresentationDocument doc, EvidencePack pack)
    {
        var coreProps = doc.PackageProperties;
        
        if (!string.IsNullOrEmpty(coreProps.Creator))
            pack.Metadata["author"] = coreProps.Creator;
        
        if (!string.IsNullOrEmpty(coreProps.Title))
            pack.Metadata["title"] = coreProps.Title;
        
        if (!string.IsNullOrEmpty(coreProps.Subject))
            pack.Metadata["subject"] = coreProps.Subject;
        
        if (!string.IsNullOrEmpty(coreProps.Keywords))
            pack.Metadata["keywords"] = coreProps.Keywords;
        
        if (!string.IsNullOrEmpty(coreProps.Description))
            pack.Metadata["description"] = coreProps.Description;
        
        if (!string.IsNullOrEmpty(coreProps.Category))
            pack.Metadata["category"] = coreProps.Category;
        
        if (coreProps.Created.HasValue)
            pack.Metadata["docCreated"] = coreProps.Created.Value;
        
        if (coreProps.Modified.HasValue)
            pack.Metadata["docModified"] = coreProps.Modified.Value;
        
        if (!string.IsNullOrEmpty(coreProps.LastModifiedBy))
            pack.Metadata["lastModifiedBy"] = coreProps.LastModifiedBy;
        
        if (!string.IsNullOrEmpty(coreProps.Revision))
            pack.Metadata["revision"] = coreProps.Revision;

        // Count slides
        var presentationPart = doc.PresentationPart;
        if (presentationPart?.Presentation?.SlideIdList != null)
        {
            pack.Metadata["slideCount"] = presentationPart.Presentation.SlideIdList.Count();
        }

        // Extended properties
        var extProps = doc.ExtendedFilePropertiesPart?.Properties;
        if (extProps != null)
        {
            if (!string.IsNullOrEmpty(extProps.Application?.Text))
                pack.Metadata["application"] = extProps.Application.Text;
            
            if (!string.IsNullOrEmpty(extProps.PresentationFormat?.Text))
                pack.Metadata["presentationFormat"] = extProps.PresentationFormat.Text;
            
            if (extProps.Slides?.Text != null)
                pack.Metadata["slideCount"] = int.TryParse(extProps.Slides.Text, out var slides) ? slides : extProps.Slides.Text;
            
            if (extProps.HiddenSlides?.Text != null && extProps.HiddenSlides.Text != "0")
                pack.Metadata["hiddenSlideCount"] = int.TryParse(extProps.HiddenSlides.Text, out var hidden) ? hidden : extProps.HiddenSlides.Text;
            
            if (extProps.Notes?.Text != null && extProps.Notes.Text != "0")
                pack.Metadata["notesCount"] = int.TryParse(extProps.Notes.Text, out var notes) ? notes : extProps.Notes.Text;
            
            if (extProps.TotalTime?.Text != null)
                pack.Metadata["totalEditingTime"] = extProps.TotalTime.Text;
            
            if (extProps.Words?.Text != null)
                pack.Metadata["wordCount"] = int.TryParse(extProps.Words.Text, out var words) ? words : extProps.Words.Text;
            
            if (extProps.Paragraphs?.Text != null)
                pack.Metadata["paragraphCount"] = int.TryParse(extProps.Paragraphs.Text, out var paras) ? paras : extProps.Paragraphs.Text;
        }
    }

    private static void ExtractSlideContent(PresentationDocument doc, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        var presentationPart = doc.PresentationPart;
        if (presentationPart?.Presentation?.SlideIdList == null) return;

        var slideIndex = 0;
        foreach (var slideId in presentationPart.Presentation.SlideIdList.Elements<SlideId>())
        {
            if (cancellationToken.IsCancellationRequested) break;

            slideIndex++;
            var relationshipId = slideId.RelationshipId?.Value;
            if (string.IsNullOrEmpty(relationshipId)) continue;

            var slidePart = (SlidePart)presentationPart.GetPartById(relationshipId);
            
            // Extract slide text
            var slideText = ExtractTextFromSlide(slidePart);
            if (!string.IsNullOrWhiteSpace(slideText))
            {
                pack.Content.TextChunks.Add(new TextChunk
                {
                    Text = slideText,
                    Location = new ChunkLocation
                    {
                        Page = slideIndex,
                        Section = $"Slide {slideIndex}"
                    }
                });
            }

            // Extract speaker notes
            if (options.Mode == ExtractionMode.Full && slidePart.NotesSlidePart != null)
            {
                var notesText = ExtractTextFromNotes(slidePart.NotesSlidePart);
                if (!string.IsNullOrWhiteSpace(notesText))
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = notesText,
                        Location = new ChunkLocation
                        {
                            Page = slideIndex,
                            Section = $"Slide {slideIndex} Notes"
                        }
                    });
                }
            }

            // Extract tables from slide
            if (options.Mode == ExtractionMode.Full || options.Mode == ExtractionMode.Tables)
            {
                ExtractTablesFromSlide(slidePart, slideIndex, pack, options);
            }
        }
    }

    private static string ExtractTextFromSlide(SlidePart slidePart)
    {
        var sb = new StringBuilder();
        
        if (slidePart.Slide?.Descendants<A.Text>() != null)
        {
            foreach (var text in slidePart.Slide.Descendants<A.Text>())
            {
                if (!string.IsNullOrWhiteSpace(text.Text))
                {
                    sb.AppendLine(text.Text);
                }
            }
        }
        
        return sb.ToString().Trim();
    }

    private static string ExtractTextFromNotes(NotesSlidePart notesPart)
    {
        var sb = new StringBuilder();
        
        if (notesPart.NotesSlide?.Descendants<A.Text>() != null)
        {
            foreach (var text in notesPart.NotesSlide.Descendants<A.Text>())
            {
                if (!string.IsNullOrWhiteSpace(text.Text))
                {
                    sb.AppendLine(text.Text);
                }
            }
        }
        
        return sb.ToString().Trim();
    }

    private static void ExtractTablesFromSlide(SlidePart slidePart, int slideIndex, EvidencePack pack, ExtractionOptions options)
    {
        var tables = slidePart.Slide?.Descendants<A.Table>();
        if (tables == null) return;

        var tableIndex = 0;
        foreach (var table in tables)
        {
            tableIndex++;
            var tableData = new TableData
            {
                Name = $"Slide{slideIndex}_Table{tableIndex}"
            };

            var rows = table.Descendants<A.TableRow>().ToList();
            var rowIndex = 0;

            foreach (var row in rows)
            {
                if (rowIndex > options.MaxTableRows) break;

                var cells = row.Descendants<A.TableCell>()
                    .Select(cell => GetCellText(cell))
                    .Cast<object?>()
                    .ToList();

                if (rowIndex == 0)
                {
                    // First row as headers
                    tableData.Headers = cells.Select(c => c?.ToString() ?? "").ToList();
                }
                else
                {
                    tableData.Rows.Add(cells);
                }

                rowIndex++;
            }

            tableData.RowCount = rows.Count - 1; // Exclude header
            tableData.ColumnCount = tableData.Headers.Count;

            if (tableData.RowCount > 0 || tableData.Headers.Count > 0)
            {
                pack.Content.Tables.Add(tableData);
            }
        }
    }

    private static string GetCellText(A.TableCell cell)
    {
        var sb = new StringBuilder();
        
        foreach (var text in cell.Descendants<A.Text>())
        {
            sb.Append(text.Text);
        }
        
        return sb.ToString().Trim();
    }

    private static void ExtractImageInfo(PresentationDocument doc, EvidencePack pack)
    {
        var presentationPart = doc.PresentationPart;
        if (presentationPart == null) return;

        var imageCount = 0;
        
        // Collect images from all slide parts
        foreach (var slidePart in presentationPart.SlideParts)
        {
            foreach (var imagePart in slidePart.ImageParts)
            {
                imageCount++;
                var uri = imagePart.Uri.ToString();
                var contentType = imagePart.ContentType;
                
                pack.Content.Images.Add(new ImageInfo
                {
                    Name = Path.GetFileName(uri),
                    Format = contentType
                });
            }
        }

        pack.Metadata["imageCount"] = imageCount;
    }
}
