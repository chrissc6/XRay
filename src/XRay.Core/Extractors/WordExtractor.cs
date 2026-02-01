using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from Word documents (.docx)
/// </summary>
public class WordExtractor : IExtractor
{
    public string Name => "WordExtractor";
    public int Priority => 15; // Higher priority than text extractor

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".docm"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-word.document.macroEnabled.12"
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
                using var doc = WordprocessingDocument.Open(filePath, false);
                
                // Extract document properties/metadata
                ExtractMetadata(doc, pack);

                // Extract text content
                if (options.Mode != ExtractionMode.Metadata)
                {
                    ExtractTextContent(doc, pack, options, cancellationToken);
                }

                // Extract tables
                if (options.Mode == ExtractionMode.Full || options.Mode == ExtractionMode.Tables)
                {
                    ExtractTables(doc, pack, options, cancellationToken);
                }

                // Extract embedded images info
                if (options.Mode == ExtractionMode.Full)
                {
                    ExtractImageInfo(doc, pack);
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"WordExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractMetadata(WordprocessingDocument doc, EvidencePack pack)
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

        // Extended properties
        var extProps = doc.ExtendedFilePropertiesPart?.Properties;
        if (extProps != null)
        {
            if (extProps.Pages?.Text != null)
                pack.Metadata["pageCount"] = int.TryParse(extProps.Pages.Text, out var pages) ? pages : extProps.Pages.Text;
            
            if (extProps.Words?.Text != null)
                pack.Metadata["wordCount"] = int.TryParse(extProps.Words.Text, out var words) ? words : extProps.Words.Text;
            
            if (extProps.Characters?.Text != null)
                pack.Metadata["characterCount"] = int.TryParse(extProps.Characters.Text, out var chars) ? chars : extProps.Characters.Text;
            
            if (extProps.Paragraphs?.Text != null)
                pack.Metadata["paragraphCount"] = int.TryParse(extProps.Paragraphs.Text, out var paras) ? paras : extProps.Paragraphs.Text;
            
            if (extProps.Lines?.Text != null)
                pack.Metadata["lineCount"] = int.TryParse(extProps.Lines.Text, out var lines) ? lines : extProps.Lines.Text;
            
            if (!string.IsNullOrEmpty(extProps.Application?.Text))
                pack.Metadata["application"] = extProps.Application.Text;
            
            if (!string.IsNullOrEmpty(extProps.Template?.Text))
                pack.Metadata["template"] = extProps.Template.Text;
        }
    }

    private static void ExtractTextContent(WordprocessingDocument doc, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        var mainPart = doc.MainDocumentPart;
        if (mainPart?.Document?.Body == null) return;

        var paragraphs = mainPart.Document.Body.Descendants<Paragraph>();
        var paragraphIndex = 0;

        foreach (var para in paragraphs)
        {
            if (cancellationToken.IsCancellationRequested) break;

            var text = GetParagraphText(para);
            if (string.IsNullOrWhiteSpace(text)) continue;

            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = text,
                Location = new ChunkLocation
                {
                    Paragraph = paragraphIndex
                }
            });

            paragraphIndex++;
        }
    }

    private static string GetParagraphText(Paragraph para)
    {
        var sb = new StringBuilder();
        
        foreach (var run in para.Descendants<Run>())
        {
            foreach (var text in run.Descendants<Text>())
            {
                sb.Append(text.Text);
            }
            
            // Handle tabs and breaks
            foreach (var tab in run.Descendants<TabChar>())
            {
                sb.Append('\t');
            }
            
            foreach (var br in run.Descendants<Break>())
            {
                sb.AppendLine();
            }
        }
        
        return sb.ToString().Trim();
    }

    private static void ExtractTables(WordprocessingDocument doc, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        var mainPart = doc.MainDocumentPart;
        if (mainPart?.Document?.Body == null) return;

        var tables = mainPart.Document.Body.Descendants<Table>();
        var tableIndex = 0;

        foreach (var table in tables)
        {
            if (cancellationToken.IsCancellationRequested) break;

            var tableData = new TableData
            {
                Name = $"Table{tableIndex + 1}"
            };

            var rows = table.Descendants<TableRow>().ToList();
            var rowIndex = 0;

            foreach (var row in rows)
            {
                if (rowIndex > options.MaxTableRows) break;

                var cells = row.Descendants<TableCell>()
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

            if (rows.Count - 1 > options.MaxTableRows)
            {
                pack.Telemetry.Truncated = true;
                pack.Warnings.Add($"Table '{tableData.Name}' truncated at {options.MaxTableRows} rows (total: {tableData.RowCount}).");
            }

            pack.Content.Tables.Add(tableData);
            tableIndex++;
        }

        pack.Metadata["tableCount"] = tableIndex;
    }

    private static string GetCellText(TableCell cell)
    {
        var sb = new StringBuilder();
        
        foreach (var para in cell.Descendants<Paragraph>())
        {
            var text = GetParagraphText(para);
            if (!string.IsNullOrEmpty(text))
            {
                if (sb.Length > 0) sb.Append(" ");
                sb.Append(text);
            }
        }
        
        return sb.ToString();
    }

    private static void ExtractImageInfo(WordprocessingDocument doc, EvidencePack pack)
    {
        var mainPart = doc.MainDocumentPart;
        if (mainPart == null) return;

        var imageParts = mainPart.ImageParts.ToList();
        
        foreach (var imagePart in imageParts)
        {
            var uri = imagePart.Uri.ToString();
            var contentType = imagePart.ContentType;
            
            pack.Content.Images.Add(new ImageInfo
            {
                Name = Path.GetFileName(uri),
                Format = contentType,
                // Width/Height would require reading the image bytes
            });
        }

        pack.Metadata["imageCount"] = imageParts.Count;
    }
}
