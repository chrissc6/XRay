using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content and structure from HTML files (.html, .htm, .xhtml)
/// </summary>
public class HtmlExtractor : IExtractor
{
    public string Name => "HtmlExtractor";
    public int Priority => 18; // After CSV, before specialized formats

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".html", ".htm", ".xhtml", ".shtml", ".hta"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/html",
        "application/xhtml+xml"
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
                var content = File.ReadAllText(filePath);
                var ext = Path.GetExtension(filePath).ToLowerInvariant();
                pack.Metadata["format"] = GetFormatName(ext);

                // Extract document structure
                ExtractDocumentInfo(content, pack);

                // Extract metadata from head
                ExtractHeadMetadata(content, pack);

                // Extract links
                ExtractLinks(content, pack);

                // Extract scripts and styles info
                ExtractResourceInfo(content, pack);

                // Extract text content
                var text = ExtractTextContent(content);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var truncated = text.Length > options.MaxBytes
                        ? text[..(int)options.MaxBytes] + "..."
                        : text;

                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = truncated,
                        Location = new ChunkLocation { Section = "body" }
                    });
                }

                // Extract forms
                ExtractForms(content, pack);

                // Extract tables summary
                ExtractTablesSummary(content, pack);

                // Detect frameworks/libraries
                DetectFrameworks(content, pack);
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"HtmlExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractDocumentInfo(string content, EvidencePack pack)
    {
        // DOCTYPE
        var doctypeMatch = Regex.Match(content, @"<!DOCTYPE\s+([^>]+)>", RegexOptions.IgnoreCase);
        if (doctypeMatch.Success)
        {
            var doctype = doctypeMatch.Groups[1].Value.Trim();
            pack.Metadata["doctype"] = doctype.Length > 100 ? doctype[..100] : doctype;

            // Determine HTML version
            if (doctype.Equals("html", StringComparison.OrdinalIgnoreCase))
                pack.Metadata["htmlVersion"] = "HTML5";
            else if (doctype.Contains("XHTML 1.1"))
                pack.Metadata["htmlVersion"] = "XHTML 1.1";
            else if (doctype.Contains("XHTML 1.0"))
                pack.Metadata["htmlVersion"] = "XHTML 1.0";
            else if (doctype.Contains("HTML 4.01"))
                pack.Metadata["htmlVersion"] = "HTML 4.01";
        }

        // Language
        var langMatch = Regex.Match(content, @"<html[^>]*\slang=[""']?([^""'\s>]+)", RegexOptions.IgnoreCase);
        if (langMatch.Success)
            pack.Metadata["language"] = langMatch.Groups[1].Value;

        // Character encoding
        var charsetMatch = Regex.Match(content, @"charset=[""']?([^""'\s;>]+)", RegexOptions.IgnoreCase);
        if (charsetMatch.Success)
            pack.Metadata["charset"] = charsetMatch.Groups[1].Value;

        // Count structural elements
        var elementCounts = new Dictionary<string, int>();
        var structuralTags = new[] { "header", "nav", "main", "article", "section", "aside", "footer", 
                                     "h1", "h2", "h3", "h4", "h5", "h6", "p", "div", "span",
                                     "ul", "ol", "li", "table", "form", "img", "a", "iframe" };

        foreach (var tag in structuralTags)
        {
            var count = Regex.Matches(content, $@"<{tag}[\s>]", RegexOptions.IgnoreCase).Count;
            if (count > 0)
                elementCounts[tag] = count;
        }

        pack.Metadata["elementCounts"] = elementCounts;
    }

    private static void ExtractHeadMetadata(string content, EvidencePack pack)
    {
        var headMatch = Regex.Match(content, @"<head[^>]*>([\s\S]*?)</head>", RegexOptions.IgnoreCase);
        if (!headMatch.Success) return;

        var head = headMatch.Groups[1].Value;

        // Title
        var titleMatch = Regex.Match(head, @"<title[^>]*>([\s\S]*?)</title>", RegexOptions.IgnoreCase);
        if (titleMatch.Success)
            pack.Metadata["title"] = System.Net.WebUtility.HtmlDecode(titleMatch.Groups[1].Value.Trim());

        // Meta tags
        var metaTags = Regex.Matches(head, @"<meta\s+([^>]+)>", RegexOptions.IgnoreCase);
        foreach (Match meta in metaTags)
        {
            var attrs = meta.Groups[1].Value;

            // name/content pairs
            var nameMatch = Regex.Match(attrs, @"name=[""']?([^""'\s]+)[""']?", RegexOptions.IgnoreCase);
            var contentMatch = Regex.Match(attrs, @"content=[""']([^""']*)[""']", RegexOptions.IgnoreCase);

            if (nameMatch.Success && contentMatch.Success)
            {
                var name = nameMatch.Groups[1].Value.ToLowerInvariant();
                var value = contentMatch.Groups[1].Value;

                switch (name)
                {
                    case "description":
                        pack.Metadata["description"] = value.Length > 500 ? value[..500] : value;
                        break;
                    case "keywords":
                        pack.Metadata["keywords"] = value.Split(',').Select(k => k.Trim()).Where(k => !string.IsNullOrEmpty(k)).ToList();
                        break;
                    case "author":
                        pack.Metadata["author"] = value;
                        break;
                    case "viewport":
                        pack.Metadata["hasViewport"] = true;
                        pack.Metadata["viewport"] = value;
                        break;
                    case "robots":
                        pack.Metadata["robots"] = value;
                        break;
                    case "generator":
                        pack.Metadata["generator"] = value;
                        break;
                }
            }

            // property/content pairs (Open Graph, Twitter Cards)
            var propMatch = Regex.Match(attrs, @"property=[""']?([^""'\s]+)[""']?", RegexOptions.IgnoreCase);
            if (propMatch.Success && contentMatch.Success)
            {
                var prop = propMatch.Groups[1].Value;
                var value = contentMatch.Groups[1].Value;

                if (prop.StartsWith("og:", StringComparison.OrdinalIgnoreCase))
                {
                    pack.Metadata[$"og_{prop[3..]}"] = value.Length > 200 ? value[..200] : value;
                }
            }
        }

        // Canonical URL
        var canonicalMatch = Regex.Match(head, @"<link[^>]*rel=[""']?canonical[""']?[^>]*href=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        if (canonicalMatch.Success)
            pack.Metadata["canonicalUrl"] = canonicalMatch.Groups[1].Value;

        // Favicon
        var faviconMatch = Regex.Match(head, @"<link[^>]*rel=[""']?(?:shortcut )?icon[""']?[^>]*href=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        if (faviconMatch.Success)
            pack.Metadata["favicon"] = faviconMatch.Groups[1].Value;
    }

    private static void ExtractLinks(string content, EvidencePack pack)
    {
        var links = Regex.Matches(content, @"<a\s+[^>]*href=[""']([^""'#][^""']*)[""'][^>]*>([\s\S]*?)</a>", RegexOptions.IgnoreCase);

        var internalLinks = new List<string>();
        var externalLinks = new List<string>();

        foreach (Match link in links.Take(200))
        {
            var href = link.Groups[1].Value;

            if (href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                externalLinks.Add(href);
            }
            else if (!href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) &&
                     !href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) &&
                     !href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            {
                internalLinks.Add(href);
            }
        }

        pack.Metadata["internalLinkCount"] = internalLinks.Count;
        pack.Metadata["externalLinkCount"] = externalLinks.Count;

        if (externalLinks.Count > 0 && externalLinks.Count <= 50)
        {
            var domains = externalLinks
                .Select(l => { try { return new Uri(l).Host; } catch { return null; } })
                .Where(h => h != null)
                .Distinct()
                .Take(20)
                .ToList();

            pack.Metadata["externalDomains"] = domains;
        }
    }

    private static void ExtractResourceInfo(string content, EvidencePack pack)
    {
        // Scripts
        var scripts = Regex.Matches(content, @"<script[^>]*(?:src=[""']([^""']+)[""'])?[^>]*>", RegexOptions.IgnoreCase);
        var externalScripts = scripts.Cast<Match>()
            .Where(m => m.Groups[1].Success)
            .Select(m => m.Groups[1].Value)
            .ToList();

        var inlineScripts = scripts.Cast<Match>()
            .Count(m => !m.Groups[1].Success);

        pack.Metadata["externalScriptCount"] = externalScripts.Count;
        pack.Metadata["inlineScriptCount"] = inlineScripts;

        if (externalScripts.Count > 0 && externalScripts.Count <= 30)
            pack.Metadata["scripts"] = externalScripts.Select(Path.GetFileName).Distinct().ToList();

        // Stylesheets
        var stylesheets = Regex.Matches(content, @"<link[^>]*rel=[""']?stylesheet[""']?[^>]*href=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        var styleLinks = stylesheets.Cast<Match>().Select(m => m.Groups[1].Value).ToList();

        var inlineStyles = Regex.Matches(content, @"<style[^>]*>", RegexOptions.IgnoreCase).Count;

        pack.Metadata["externalStylesheetCount"] = styleLinks.Count;
        pack.Metadata["inlineStyleCount"] = inlineStyles;

        // Images
        var images = Regex.Matches(content, @"<img[^>]*src=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        pack.Metadata["imageCount"] = images.Count;

        // Check for lazy loading
        var lazyImages = Regex.Matches(content, @"<img[^>]*(?:loading=[""']lazy[""']|data-src=)", RegexOptions.IgnoreCase).Count;
        if (lazyImages > 0)
            pack.Metadata["lazyLoadedImages"] = lazyImages;

        // iframes
        var iframes = Regex.Matches(content, @"<iframe[^>]*src=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        if (iframes.Count > 0)
        {
            pack.Metadata["iframeCount"] = iframes.Count;
            var iframeSources = iframes.Cast<Match>()
                .Select(m => m.Groups[1].Value)
                .Take(10)
                .ToList();
            pack.Metadata["iframeSources"] = iframeSources;
        }
    }

    private static void ExtractForms(string content, EvidencePack pack)
    {
        var forms = Regex.Matches(content, @"<form[^>]*>([\s\S]*?)</form>", RegexOptions.IgnoreCase);
        if (forms.Count == 0) return;

        pack.Metadata["formCount"] = forms.Count;

        var formDetails = new List<object>();
        foreach (Match form in forms.Take(10))
        {
            var formContent = form.Groups[1].Value;
            var formTag = form.Value[..(form.Value.IndexOf('>') + 1)];

            var actionMatch = Regex.Match(formTag, @"action=[""']([^""']*)[""']", RegexOptions.IgnoreCase);
            var methodMatch = Regex.Match(formTag, @"method=[""']([^""']+)[""']", RegexOptions.IgnoreCase);

            var inputs = Regex.Matches(formContent, @"<input[^>]*type=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
            var inputTypes = inputs.Cast<Match>()
                .Select(m => m.Groups[1].Value.ToLowerInvariant())
                .GroupBy(t => t)
                .ToDictionary(g => g.Key, g => g.Count());

            formDetails.Add(new
            {
                action = actionMatch.Success ? actionMatch.Groups[1].Value : "",
                method = methodMatch.Success ? methodMatch.Groups[1].Value.ToUpperInvariant() : "GET",
                inputTypes
            });
        }

        pack.Metadata["forms"] = formDetails;
    }

    private static void ExtractTablesSummary(string content, EvidencePack pack)
    {
        var tables = Regex.Matches(content, @"<table[^>]*>([\s\S]*?)</table>", RegexOptions.IgnoreCase);
        if (tables.Count == 0) return;

        pack.Metadata["tableCount"] = tables.Count;

        var tableSummaries = new List<object>();
        foreach (Match table in tables.Take(5))
        {
            var tableContent = table.Groups[1].Value;
            var rows = Regex.Matches(tableContent, @"<tr[^>]*>", RegexOptions.IgnoreCase).Count;
            var headerCells = Regex.Matches(tableContent, @"<th[^>]*>", RegexOptions.IgnoreCase).Count;
            var dataCells = Regex.Matches(tableContent, @"<td[^>]*>", RegexOptions.IgnoreCase).Count;

            tableSummaries.Add(new { rows, headerCells, dataCells });
        }

        pack.Metadata["tableSummaries"] = tableSummaries;
    }

    private static void DetectFrameworks(string content, EvidencePack pack)
    {
        var frameworks = new List<string>();

        // React
        if (content.Contains("react") || content.Contains("data-reactroot") || content.Contains("__NEXT_DATA__"))
            frameworks.Add("React");

        // Vue
        if (content.Contains("vue.js") || content.Contains("v-bind") || content.Contains("v-if") || content.Contains("__VUE__"))
            frameworks.Add("Vue.js");

        // Angular
        if (content.Contains("ng-app") || content.Contains("ng-controller") || content.Contains("angular"))
            frameworks.Add("Angular");

        // jQuery
        if (content.Contains("jquery"))
            frameworks.Add("jQuery");

        // Bootstrap
        if (content.Contains("bootstrap"))
            frameworks.Add("Bootstrap");

        // Tailwind
        if (Regex.IsMatch(content, @"class=""[^""]*(?:flex|grid|p-\d|m-\d|text-\w+-\d|bg-\w+-\d)[^""]*"""))
            frameworks.Add("Tailwind CSS");

        // WordPress
        if (content.Contains("wp-content") || content.Contains("wordpress"))
            frameworks.Add("WordPress");

        // Next.js
        if (content.Contains("__NEXT_DATA__") || content.Contains("_next/"))
            frameworks.Add("Next.js");

        // Gatsby
        if (content.Contains("gatsby") || content.Contains("___gatsby"))
            frameworks.Add("Gatsby");

        if (frameworks.Count > 0)
            pack.Metadata["detectedFrameworks"] = frameworks.Distinct().ToList();
    }

    private static string ExtractTextContent(string content)
    {
        // Remove head section
        content = Regex.Replace(content, @"<head[^>]*>[\s\S]*?</head>", "", RegexOptions.IgnoreCase);

        // Remove scripts and styles
        content = Regex.Replace(content, @"<script[^>]*>[\s\S]*?</script>", "", RegexOptions.IgnoreCase);
        content = Regex.Replace(content, @"<style[^>]*>[\s\S]*?</style>", "", RegexOptions.IgnoreCase);
        content = Regex.Replace(content, @"<!--[\s\S]*?-->", "");

        // Replace block elements with newlines
        content = Regex.Replace(content, @"</(p|div|h[1-6]|li|br|tr|section|article|header|footer|nav|aside)>", "\n", RegexOptions.IgnoreCase);
        content = Regex.Replace(content, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);

        // Remove remaining tags
        content = Regex.Replace(content, @"<[^>]+>", " ");

        // Decode entities
        content = System.Net.WebUtility.HtmlDecode(content);

        // Clean whitespace
        content = Regex.Replace(content, @"[ \t]+", " ");
        content = Regex.Replace(content, @"\n\s*\n", "\n\n");
        content = Regex.Replace(content, @"\n{3,}", "\n\n");

        return content.Trim();
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".html" or ".htm" => "HyperText Markup Language (HTML)",
        ".xhtml" => "XHTML Document",
        ".shtml" => "Server-Side Include HTML",
        ".hta" => "HTML Application",
        _ => $"HTML ({ext})"
    };
}
