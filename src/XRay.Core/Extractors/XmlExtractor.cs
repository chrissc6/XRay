using System.Text;
using System.Xml;
using System.Xml.Linq;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structure and content from XML files (.xml, .xsd, .xslt, .svg, .xaml, .csproj, etc.)
/// </summary>
public class XmlExtractor : IExtractor
{
    public string Name => "XmlExtractor";
    public int Priority => 12; // Early, after text but before specialized formats

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".xml", ".xsd", ".xslt", ".xsl", ".svg", ".xaml", ".axaml", ".config", 
        ".csproj", ".vbproj", ".fsproj", ".props", ".targets", ".nuspec",
        ".resx", ".settings", ".manifest", ".appxmanifest", ".plist",
        ".rss", ".atom", ".opml", ".gpx", ".kml", ".xhtml"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/xml",
        "text/xml",
        "application/xhtml+xml",
        "image/svg+xml",
        "application/rss+xml",
        "application/atom+xml"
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
                var ext = Path.GetExtension(filePath).ToLowerInvariant();
                pack.Metadata["format"] = GetFormatName(ext);

                using var stream = File.OpenRead(filePath);
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    IgnoreComments = false,
                    IgnoreWhitespace = true
                };

                XDocument doc;
                try
                {
                    doc = XDocument.Load(stream, LoadOptions.SetLineInfo);
                }
                catch (XmlException ex)
                {
                    pack.Errors.Add($"XML parsing error at line {ex.LineNumber}: {ex.Message}");
                    // Try to extract what we can as text
                    stream.Position = 0;
                    using var reader = new StreamReader(stream);
                    var partialContent = reader.ReadToEnd();
                    if (partialContent.Length > 0)
                    {
                        pack.Content.TextChunks.Add(new TextChunk
                        {
                            Text = partialContent.Length > options.MaxBytes 
                                ? partialContent[..(int)options.MaxBytes] 
                                : partialContent,
                            Location = new ChunkLocation { Section = "raw_content" }
                        });
                    }
                    return;
                }

                // Extract root element info
                if (doc.Root != null)
                {
                    pack.Metadata["rootElement"] = doc.Root.Name.LocalName;
                    if (!string.IsNullOrEmpty(doc.Root.Name.NamespaceName))
                    {
                        pack.Metadata["rootNamespace"] = doc.Root.Name.NamespaceName;
                    }

                    // Extract all namespaces
                    var namespaces = doc.Root.DescendantsAndSelf()
                        .SelectMany(e => e.Attributes())
                        .Where(a => a.IsNamespaceDeclaration)
                        .Select(a => new { Prefix = a.Name.LocalName, Uri = a.Value })
                        .DistinctBy(x => x.Uri)
                        .ToList();

                    if (namespaces.Count > 0)
                    {
                        pack.Metadata["namespaces"] = namespaces
                            .Select(n => n.Prefix == "xmlns" ? n.Uri : $"{n.Prefix}={n.Uri}")
                            .ToList();
                    }
                }

                // Extract XML declaration info
                if (doc.Declaration != null)
                {
                    pack.Metadata["xmlVersion"] = doc.Declaration.Version;
                    if (!string.IsNullOrEmpty(doc.Declaration.Encoding))
                        pack.Metadata["encoding"] = doc.Declaration.Encoding;
                    if (!string.IsNullOrEmpty(doc.Declaration.Standalone))
                        pack.Metadata["standalone"] = doc.Declaration.Standalone;
                }

                // Extract DOCTYPE if present
                if (doc.DocumentType != null)
                {
                    pack.Metadata["doctype"] = doc.DocumentType.Name;
                    if (!string.IsNullOrEmpty(doc.DocumentType.PublicId))
                        pack.Metadata["doctypePublicId"] = doc.DocumentType.PublicId;
                }

                // Analyze structure
                var stats = AnalyzeStructure(doc);
                pack.Metadata["elementCount"] = stats.ElementCount;
                pack.Metadata["attributeCount"] = stats.AttributeCount;
                pack.Metadata["textNodeCount"] = stats.TextNodeCount;
                pack.Metadata["commentCount"] = stats.CommentCount;
                pack.Metadata["maxDepth"] = stats.MaxDepth;

                if (stats.UniqueElements.Count <= 50)
                {
                    pack.Metadata["uniqueElements"] = stats.UniqueElements.ToList();
                }

                // Extract text content
                ExtractTextContent(doc, pack, options);

                // Extract comments
                ExtractComments(doc, pack);

                // Handle specific XML types
                HandleSpecificFormats(doc, pack, ext);
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"XmlExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static XmlStats AnalyzeStructure(XDocument doc)
    {
        var stats = new XmlStats();

        void Traverse(XElement element, int depth)
        {
            stats.ElementCount++;
            stats.MaxDepth = Math.Max(stats.MaxDepth, depth);
            stats.UniqueElements.Add(element.Name.LocalName);
            stats.AttributeCount += element.Attributes().Count(a => !a.IsNamespaceDeclaration);

            foreach (var node in element.Nodes())
            {
                switch (node)
                {
                    case XElement child:
                        Traverse(child, depth + 1);
                        break;
                    case XText text when !string.IsNullOrWhiteSpace(text.Value):
                        stats.TextNodeCount++;
                        break;
                    case XComment:
                        stats.CommentCount++;
                        break;
                }
            }
        }

        if (doc.Root != null)
            Traverse(doc.Root, 1);

        return stats;
    }

    private static void ExtractTextContent(XDocument doc, EvidencePack pack, ExtractionOptions options)
    {
        var sb = new StringBuilder();
        var totalLength = 0;

        void ExtractText(XElement element)
        {
            foreach (var node in element.Nodes())
            {
                if (totalLength >= options.MaxBytes) return;

                switch (node)
                {
                    case XElement child:
                        ExtractText(child);
                        break;
                    case XText text:
                        var value = text.Value.Trim();
                        if (!string.IsNullOrEmpty(value))
                        {
                            if (sb.Length > 0) sb.Append(' ');
                            sb.Append(value);
                            totalLength += value.Length;
                        }
                        break;
                }
            }
        }

        if (doc.Root != null)
            ExtractText(doc.Root);

        if (sb.Length > 0)
        {
            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = sb.ToString(),
                Location = new ChunkLocation { Section = "text_content" }
            });
        }
    }

    private static void ExtractComments(XDocument doc, EvidencePack pack)
    {
        var comments = doc.DescendantNodes()
            .OfType<XComment>()
            .Select(c => c.Value.Trim())
            .Where(c => !string.IsNullOrEmpty(c))
            .Take(20)
            .ToList();

        if (comments.Count > 0)
        {
            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = string.Join("\n", comments),
                Location = new ChunkLocation { Section = "comments" }
            });
        }
    }

    private static void HandleSpecificFormats(XDocument doc, EvidencePack pack, string ext)
    {
        if (doc.Root == null) return;

        switch (ext)
        {
            case ".csproj" or ".vbproj" or ".fsproj":
                ExtractProjectInfo(doc, pack);
                break;
            case ".svg":
                ExtractSvgInfo(doc, pack);
                break;
            case ".nuspec":
                ExtractNuspecInfo(doc, pack);
                break;
            case ".config":
                ExtractConfigInfo(doc, pack);
                break;
            case ".resx":
                ExtractResxInfo(doc, pack);
                break;
        }
    }

    private static void ExtractProjectInfo(XDocument doc, EvidencePack pack)
    {
        var root = doc.Root!;
        var ns = root.GetDefaultNamespace();

        // SDK-style project
        var sdk = root.Attribute("Sdk")?.Value;
        if (!string.IsNullOrEmpty(sdk))
            pack.Metadata["projectSdk"] = sdk;

        // Target framework(s)
        var tfm = root.Descendants(ns + "TargetFramework").FirstOrDefault()?.Value;
        var tfms = root.Descendants(ns + "TargetFrameworks").FirstOrDefault()?.Value;
        pack.Metadata["targetFramework"] = tfms ?? tfm ?? "unknown";

        // Output type
        var outputType = root.Descendants(ns + "OutputType").FirstOrDefault()?.Value;
        if (!string.IsNullOrEmpty(outputType))
            pack.Metadata["outputType"] = outputType;

        // Package references
        var packages = root.Descendants(ns + "PackageReference")
            .Select(p => $"{p.Attribute("Include")?.Value}@{p.Attribute("Version")?.Value}")
            .Where(p => !p.StartsWith("@"))
            .ToList();

        if (packages.Count > 0)
            pack.Metadata["packageReferences"] = packages;

        // Project references
        var projects = root.Descendants(ns + "ProjectReference")
            .Select(p => Path.GetFileName(p.Attribute("Include")?.Value ?? ""))
            .Where(p => !string.IsNullOrEmpty(p))
            .ToList();

        if (projects.Count > 0)
            pack.Metadata["projectReferences"] = projects;
    }

    private static void ExtractSvgInfo(XDocument doc, EvidencePack pack)
    {
        var root = doc.Root!;
        
        var width = root.Attribute("width")?.Value;
        var height = root.Attribute("height")?.Value;
        var viewBox = root.Attribute("viewBox")?.Value;

        if (!string.IsNullOrEmpty(width)) pack.Metadata["width"] = width;
        if (!string.IsNullOrEmpty(height)) pack.Metadata["height"] = height;
        if (!string.IsNullOrEmpty(viewBox)) pack.Metadata["viewBox"] = viewBox;

        // Count shape elements
        var shapeElements = new[] { "rect", "circle", "ellipse", "line", "polyline", "polygon", "path", "text", "g" };
        var shapeCounts = shapeElements
            .Select(s => new { Shape = s, Count = root.Descendants().Count(e => e.Name.LocalName == s) })
            .Where(x => x.Count > 0)
            .ToDictionary(x => x.Shape, x => x.Count);

        if (shapeCounts.Count > 0)
            pack.Metadata["svgShapes"] = shapeCounts;
    }

    private static void ExtractNuspecInfo(XDocument doc, EvidencePack pack)
    {
        var ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;
        var metadata = doc.Descendants(ns + "metadata").FirstOrDefault();
        
        if (metadata == null) return;

        var fields = new[] { "id", "version", "title", "authors", "description", "tags", "license" };
        foreach (var field in fields)
        {
            var value = metadata.Element(ns + field)?.Value;
            if (!string.IsNullOrEmpty(value))
                pack.Metadata[$"nuget_{field}"] = value;
        }
    }

    private static void ExtractConfigInfo(XDocument doc, EvidencePack pack)
    {
        var root = doc.Root;
        if (root?.Name.LocalName != "configuration") return;

        // App settings count
        var appSettings = root.Descendants("appSettings").SelectMany(a => a.Elements("add")).Count();
        if (appSettings > 0)
            pack.Metadata["appSettingsCount"] = appSettings;

        // Connection strings count
        var connStrings = root.Descendants("connectionStrings").SelectMany(a => a.Elements("add")).Count();
        if (connStrings > 0)
            pack.Metadata["connectionStringsCount"] = connStrings;
    }

    private static void ExtractResxInfo(XDocument doc, EvidencePack pack)
    {
        var dataElements = doc.Descendants("data").ToList();
        pack.Metadata["resourceCount"] = dataElements.Count;

        var resourceNames = dataElements
            .Select(d => d.Attribute("name")?.Value)
            .Where(n => !string.IsNullOrEmpty(n))
            .Take(50)
            .ToList();

        if (resourceNames.Count > 0)
            pack.Metadata["resourceNames"] = resourceNames;
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".xml" => "Extensible Markup Language (XML)",
        ".xsd" => "XML Schema Definition (XSD)",
        ".xslt" or ".xsl" => "XSL Transformation (XSLT)",
        ".svg" => "Scalable Vector Graphics (SVG)",
        ".xaml" or ".axaml" => "XAML UI Markup",
        ".config" => "Configuration File",
        ".csproj" => "C# Project File",
        ".vbproj" => "VB.NET Project File",
        ".fsproj" => "F# Project File",
        ".props" or ".targets" => "MSBuild Props/Targets",
        ".nuspec" => "NuGet Package Specification",
        ".resx" => "Resource File (RESX)",
        ".manifest" or ".appxmanifest" => "Application Manifest",
        ".plist" => "Property List (plist)",
        ".rss" => "RSS Feed",
        ".atom" => "Atom Feed",
        ".gpx" => "GPS Exchange Format (GPX)",
        ".kml" => "Keyhole Markup Language (KML)",
        ".xhtml" => "XHTML Document",
        _ => $"XML ({ext})"
    };

    private class XmlStats
    {
        public int ElementCount { get; set; }
        public int AttributeCount { get; set; }
        public int TextNodeCount { get; set; }
        public int CommentCount { get; set; }
        public int MaxDepth { get; set; }
        public HashSet<string> UniqueElements { get; } = new();
    }
}
