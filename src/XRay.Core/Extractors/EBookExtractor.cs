using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content and metadata from eBook files (.epub, .mobi, .azw, .fb2)
/// </summary>
public class EBookExtractor : IExtractor
{
    public string Name => "EBookExtractor";
    public int Priority => 25; // After document extractors

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".epub", ".mobi", ".azw", ".azw3", ".fb2", ".cbz", ".cbr"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) ||
               detectedMimeType == "application/epub+zip" ||
               detectedMimeType == "application/x-mobipocket-ebook";
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();

        await Task.Run(() =>
        {
            try
            {
                pack.Metadata["format"] = GetFormatName(ext);

                switch (ext)
                {
                    case ".epub":
                        ExtractEpub(filePath, pack, options);
                        break;
                    case ".fb2":
                        ExtractFb2(filePath, pack, options);
                        break;
                    case ".cbz":
                        ExtractCbz(filePath, pack, options);
                        break;
                    case ".mobi" or ".azw" or ".azw3":
                        ExtractMobi(filePath, pack, options);
                        break;
                    default:
                        pack.Warnings.Add($"Limited support for {ext} format");
                        break;
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"EBookExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractEpub(string filePath, EvidencePack pack, ExtractionOptions options)
    {
        using var archive = ZipFile.OpenRead(filePath);

        // Read container.xml to find the OPF file
        var containerEntry = archive.GetEntry("META-INF/container.xml");
        if (containerEntry == null)
        {
            pack.Errors.Add("Invalid EPUB: missing container.xml");
            return;
        }

        string opfPath;
        using (var stream = containerEntry.Open())
        {
            var containerDoc = XDocument.Load(stream);
            var ns = containerDoc.Root?.GetDefaultNamespace() ?? XNamespace.None;
            opfPath = containerDoc.Descendants(ns + "rootfile")
                .FirstOrDefault()?.Attribute("full-path")?.Value ?? "";
        }

        if (string.IsNullOrEmpty(opfPath))
        {
            pack.Errors.Add("Invalid EPUB: cannot find OPF file");
            return;
        }

        // Read the OPF file for metadata
        var opfEntry = archive.GetEntry(opfPath);
        if (opfEntry != null)
        {
            using var stream = opfEntry.Open();
            var opfDoc = XDocument.Load(stream);
            ExtractOpfMetadata(opfDoc, pack);
        }

        // Count and list content files
        var htmlFiles = archive.Entries
            .Where(e => e.Name.EndsWith(".xhtml", StringComparison.OrdinalIgnoreCase) ||
                       e.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var imageFiles = archive.Entries
            .Where(e => e.Name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                       e.Name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                       e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                       e.Name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var cssFiles = archive.Entries
            .Where(e => e.Name.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .ToList();

        pack.Metadata["chapterCount"] = htmlFiles.Count;
        pack.Metadata["imageCount"] = imageFiles.Count;
        pack.Metadata["stylesheetCount"] = cssFiles.Count;
        pack.Metadata["totalFiles"] = archive.Entries.Count;

        // Extract text content from HTML files
        var textBuilder = new StringBuilder();
        var totalExtracted = 0L;

        foreach (var htmlEntry in htmlFiles.Take(50)) // Limit chapters
        {
            if (totalExtracted >= options.MaxBytes) break;

            try
            {
                using var stream = htmlEntry.Open();
                using var reader = new StreamReader(stream);
                var html = reader.ReadToEnd();

                // Extract text from HTML
                var text = ExtractTextFromHtml(html);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    textBuilder.AppendLine($"--- {htmlEntry.Name} ---");
                    textBuilder.AppendLine(text);
                    textBuilder.AppendLine();
                    totalExtracted += text.Length;
                }
            }
            catch
            {
                // Skip problematic entries
            }
        }

        if (textBuilder.Length > 0)
        {
            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = textBuilder.ToString(),
                Location = new ChunkLocation { Section = "content" }
            });
        }

        // Check for DRM
        if (archive.GetEntry("META-INF/encryption.xml") != null)
        {
            pack.Metadata["hasDrm"] = true;
            pack.Warnings.Add("EPUB may have DRM protection. Content extraction may be incomplete.");
        }
    }

    private static void ExtractOpfMetadata(XDocument opfDoc, EvidencePack pack)
    {
        var root = opfDoc.Root;
        if (root == null) return;

        XNamespace dc = "http://purl.org/dc/elements/1.1/";
        XNamespace opf = root.GetDefaultNamespace();

        var metadata = root.Descendants(opf + "metadata").FirstOrDefault() ??
                      root.Descendants().FirstOrDefault(e => e.Name.LocalName == "metadata");

        if (metadata == null) return;

        // Extract Dublin Core metadata
        var title = metadata.Descendants(dc + "title").FirstOrDefault()?.Value ??
                   metadata.Descendants().FirstOrDefault(e => e.Name.LocalName == "title")?.Value;
        if (!string.IsNullOrEmpty(title))
            pack.Metadata["title"] = title;

        var creator = metadata.Descendants(dc + "creator").FirstOrDefault()?.Value ??
                     metadata.Descendants().FirstOrDefault(e => e.Name.LocalName == "creator")?.Value;
        if (!string.IsNullOrEmpty(creator))
            pack.Metadata["author"] = creator;

        var publisher = metadata.Descendants(dc + "publisher").FirstOrDefault()?.Value ??
                       metadata.Descendants().FirstOrDefault(e => e.Name.LocalName == "publisher")?.Value;
        if (!string.IsNullOrEmpty(publisher))
            pack.Metadata["publisher"] = publisher;

        var language = metadata.Descendants(dc + "language").FirstOrDefault()?.Value ??
                      metadata.Descendants().FirstOrDefault(e => e.Name.LocalName == "language")?.Value;
        if (!string.IsNullOrEmpty(language))
            pack.Metadata["language"] = language;

        var description = metadata.Descendants(dc + "description").FirstOrDefault()?.Value ??
                         metadata.Descendants().FirstOrDefault(e => e.Name.LocalName == "description")?.Value;
        if (!string.IsNullOrEmpty(description))
        {
            pack.Metadata["description"] = description.Length > 1000 ? description[..1000] + "..." : description;
        }

        var date = metadata.Descendants(dc + "date").FirstOrDefault()?.Value ??
                  metadata.Descendants().FirstOrDefault(e => e.Name.LocalName == "date")?.Value;
        if (!string.IsNullOrEmpty(date))
            pack.Metadata["publishDate"] = date;

        var subjects = metadata.Descendants(dc + "subject")
            .Concat(metadata.Descendants().Where(e => e.Name.LocalName == "subject"))
            .Select(e => e.Value)
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct()
            .ToList();

        if (subjects.Count > 0)
            pack.Metadata["subjects"] = subjects;

        // ISBN
        var identifiers = metadata.Descendants(dc + "identifier")
            .Concat(metadata.Descendants().Where(e => e.Name.LocalName == "identifier"));

        foreach (var id in identifiers)
        {
            var scheme = id.Attribute(opf + "scheme")?.Value ?? id.Attribute("scheme")?.Value ?? "";
            var value = id.Value;

            if (scheme.Equals("ISBN", StringComparison.OrdinalIgnoreCase) ||
                Regex.IsMatch(value, @"^97[89]\d{10}$"))
            {
                pack.Metadata["isbn"] = value;
                break;
            }
        }
    }

    private static void ExtractFb2(string filePath, EvidencePack pack, ExtractionOptions options)
    {
        XDocument doc;

        // FB2 can be plain XML or gzipped
        try
        {
            using var fs = File.OpenRead(filePath);
            
            // Check for gzip signature
            var header = new byte[2];
            fs.Read(header, 0, 2);
            fs.Position = 0;

            if (header[0] == 0x1f && header[1] == 0x8b)
            {
                using var gzip = new GZipStream(fs, CompressionMode.Decompress);
                doc = XDocument.Load(gzip);
            }
            else
            {
                doc = XDocument.Load(fs);
            }
        }
        catch (Exception ex)
        {
            pack.Errors.Add($"Failed to parse FB2: {ex.Message}");
            return;
        }

        var root = doc.Root;
        if (root == null) return;

        XNamespace ns = root.GetDefaultNamespace();

        // Extract metadata from description/title-info
        var titleInfo = root.Descendants(ns + "title-info").FirstOrDefault() ??
                       root.Descendants().FirstOrDefault(e => e.Name.LocalName == "title-info");

        if (titleInfo != null)
        {
            var bookTitle = titleInfo.Descendants(ns + "book-title").FirstOrDefault()?.Value ??
                           titleInfo.Descendants().FirstOrDefault(e => e.Name.LocalName == "book-title")?.Value;
            if (!string.IsNullOrEmpty(bookTitle))
                pack.Metadata["title"] = bookTitle;

            var authors = titleInfo.Descendants(ns + "author")
                .Concat(titleInfo.Descendants().Where(e => e.Name.LocalName == "author"))
                .Select(a =>
                {
                    var firstName = a.Descendants().FirstOrDefault(e => e.Name.LocalName == "first-name")?.Value ?? "";
                    var lastName = a.Descendants().FirstOrDefault(e => e.Name.LocalName == "last-name")?.Value ?? "";
                    return $"{firstName} {lastName}".Trim();
                })
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();

            if (authors.Count > 0)
                pack.Metadata["authors"] = authors;

            var genre = titleInfo.Descendants(ns + "genre").FirstOrDefault()?.Value ??
                       titleInfo.Descendants().FirstOrDefault(e => e.Name.LocalName == "genre")?.Value;
            if (!string.IsNullOrEmpty(genre))
                pack.Metadata["genre"] = genre;

            var lang = titleInfo.Descendants(ns + "lang").FirstOrDefault()?.Value ??
                      titleInfo.Descendants().FirstOrDefault(e => e.Name.LocalName == "lang")?.Value;
            if (!string.IsNullOrEmpty(lang))
                pack.Metadata["language"] = lang;
        }

        // Extract body text
        var body = root.Descendants(ns + "body").FirstOrDefault() ??
                  root.Descendants().FirstOrDefault(e => e.Name.LocalName == "body");

        if (body != null)
        {
            var textBuilder = new StringBuilder();
            ExtractFb2Text(body, textBuilder, options.MaxBytes);

            if (textBuilder.Length > 0)
            {
                pack.Content.TextChunks.Add(new TextChunk
                {
                    Text = textBuilder.ToString(),
                    Location = new ChunkLocation { Section = "content" }
                });
            }
        }

        // Count sections/chapters
        var sections = root.Descendants().Where(e => e.Name.LocalName == "section").ToList();
        pack.Metadata["sectionCount"] = sections.Count;

        // Count images
        var binaries = root.Descendants().Where(e => e.Name.LocalName == "binary").ToList();
        pack.Metadata["embeddedImages"] = binaries.Count;
    }

    private static void ExtractFb2Text(XElement element, StringBuilder sb, long maxBytes)
    {
        if (sb.Length >= maxBytes) return;

        foreach (var node in element.Nodes())
        {
            if (sb.Length >= maxBytes) break;

            if (node is XText text)
            {
                var value = text.Value.Trim();
                if (!string.IsNullOrEmpty(value))
                {
                    sb.Append(value);
                    sb.Append(' ');
                }
            }
            else if (node is XElement child)
            {
                var localName = child.Name.LocalName;

                // Add line breaks for paragraphs and titles
                if (localName is "p" or "title" or "subtitle" or "epigraph")
                {
                    ExtractFb2Text(child, sb, maxBytes);
                    sb.AppendLine();
                }
                else if (localName is "section" or "body")
                {
                    ExtractFb2Text(child, sb, maxBytes);
                    sb.AppendLine();
                    sb.AppendLine();
                }
                else if (localName != "binary" && localName != "image")
                {
                    ExtractFb2Text(child, sb, maxBytes);
                }
            }
        }
    }

    private static void ExtractCbz(string filePath, EvidencePack pack, ExtractionOptions options)
    {
        using var archive = ZipFile.OpenRead(filePath);

        var imageExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp" };
        var images = archive.Entries
            .Where(e => imageExtensions.Any(ext => e.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(e => e.FullName)
            .ToList();

        pack.Metadata["pageCount"] = images.Count;
        pack.Metadata["totalFiles"] = archive.Entries.Count;

        // Get page dimensions from first image
        if (images.Count > 0)
        {
            var pageNames = images.Take(20).Select(i => i.Name).ToList();
            pack.Metadata["samplePages"] = pageNames;
        }

        // Check for metadata files
        var metadataFile = archive.Entries
            .FirstOrDefault(e => e.Name.Equals("ComicInfo.xml", StringComparison.OrdinalIgnoreCase));

        if (metadataFile != null)
        {
            try
            {
                using var stream = metadataFile.Open();
                var metaDoc = XDocument.Load(stream);
                ExtractComicInfoMetadata(metaDoc, pack);
            }
            catch
            {
                // Ignore metadata parsing errors
            }
        }
    }

    private static void ExtractComicInfoMetadata(XDocument doc, EvidencePack pack)
    {
        var root = doc.Root;
        if (root == null) return;

        var title = root.Element("Title")?.Value;
        if (!string.IsNullOrEmpty(title))
            pack.Metadata["title"] = title;

        var series = root.Element("Series")?.Value;
        if (!string.IsNullOrEmpty(series))
            pack.Metadata["series"] = series;

        var number = root.Element("Number")?.Value;
        if (!string.IsNullOrEmpty(number))
            pack.Metadata["issueNumber"] = number;

        var writer = root.Element("Writer")?.Value;
        if (!string.IsNullOrEmpty(writer))
            pack.Metadata["writer"] = writer;

        var penciller = root.Element("Penciller")?.Value;
        if (!string.IsNullOrEmpty(penciller))
            pack.Metadata["penciller"] = penciller;

        var publisher = root.Element("Publisher")?.Value;
        if (!string.IsNullOrEmpty(publisher))
            pack.Metadata["publisher"] = publisher;

        var year = root.Element("Year")?.Value;
        if (!string.IsNullOrEmpty(year))
            pack.Metadata["year"] = year;

        var summary = root.Element("Summary")?.Value;
        if (!string.IsNullOrEmpty(summary))
            pack.Metadata["summary"] = summary.Length > 500 ? summary[..500] + "..." : summary;
    }

    private static void ExtractMobi(string filePath, EvidencePack pack, ExtractionOptions options)
    {
        // MOBI/AZW files use a proprietary format - extract basic header info
        try
        {
            using var fs = File.OpenRead(filePath);
            var buffer = new byte[132];

            if (fs.Read(buffer, 0, 132) < 132)
            {
                pack.Warnings.Add("File too small for MOBI format");
                return;
            }

            // Read PDB header
            var name = Encoding.ASCII.GetString(buffer, 0, 32).TrimEnd('\0');
            pack.Metadata["pdbName"] = name;

            // Check for MOBI signature at offset 60
            var type = Encoding.ASCII.GetString(buffer, 60, 8);
            if (type.StartsWith("BOOK"))
            {
                pack.Metadata["mobiType"] = "MOBI eBook";
            }

            // Record count at offset 76-77
            var recordCount = (buffer[76] << 8) | buffer[77];
            pack.Metadata["recordCount"] = recordCount;

            pack.Warnings.Add("MOBI/AZW format has limited extraction support. Consider converting to EPUB for full content extraction.");
        }
        catch (Exception ex)
        {
            pack.Errors.Add($"Failed to read MOBI header: {ex.Message}");
        }
    }

    private static string ExtractTextFromHtml(string html)
    {
        // Remove scripts and styles
        html = Regex.Replace(html, @"<script[^>]*>[\s\S]*?</script>", "", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<style[^>]*>[\s\S]*?</style>", "", RegexOptions.IgnoreCase);

        // Replace common block elements with newlines
        html = Regex.Replace(html, @"</(p|div|h[1-6]|li|br|tr)>", "\n", RegexOptions.IgnoreCase);
        html = Regex.Replace(html, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);

        // Remove all remaining HTML tags
        html = Regex.Replace(html, @"<[^>]+>", " ");

        // Decode HTML entities
        html = System.Net.WebUtility.HtmlDecode(html);

        // Clean up whitespace
        html = Regex.Replace(html, @"[ \t]+", " ");
        html = Regex.Replace(html, @"\n\s*\n", "\n\n");

        return html.Trim();
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".epub" => "EPUB eBook",
        ".mobi" => "Mobipocket eBook (MOBI)",
        ".azw" => "Amazon Kindle eBook (AZW)",
        ".azw3" => "Amazon Kindle Format 8 (AZW3/KF8)",
        ".fb2" => "FictionBook 2 (FB2)",
        ".cbz" => "Comic Book Archive (CBZ)",
        ".cbr" => "Comic Book Archive (CBR)",
        _ => $"eBook ({ext})"
    };
}
