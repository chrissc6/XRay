using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structured content from Markdown files (.md, .mdx)
/// </summary>
public class MarkdownExtractor : IExtractor
{
    public string Name => "MarkdownExtractor";
    public int Priority => 8; // Before generic text extractor

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".mdx", ".markdown", ".mdown", ".mkdn", ".mkd"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/markdown",
        "text/x-markdown"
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
                
                // Extract frontmatter (YAML/TOML)
                var (frontmatter, body) = ExtractFrontmatter(content);
                
                if (frontmatter != null)
                {
                    ParseFrontmatter(frontmatter, pack);
                }

                // Extract structure and content
                if (options.Mode != ExtractionMode.Metadata)
                {
                    ExtractStructure(body, pack, options, cancellationToken);
                }

                // Extract links and references
                if (options.Mode == ExtractionMode.Full)
                {
                    ExtractLinks(body, pack);
                    ExtractCodeBlocks(body, pack);
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"MarkdownExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static (string? frontmatter, string body) ExtractFrontmatter(string content)
    {
        // YAML frontmatter: starts with --- and ends with ---
        var yamlMatch = Regex.Match(content, @"^---\s*\n(.*?)\n---\s*\n", RegexOptions.Singleline);
        if (yamlMatch.Success)
        {
            return (yamlMatch.Groups[1].Value, content[yamlMatch.Length..]);
        }

        // TOML frontmatter: starts with +++ and ends with +++
        var tomlMatch = Regex.Match(content, @"^\+\+\+\s*\n(.*?)\n\+\+\+\s*\n", RegexOptions.Singleline);
        if (tomlMatch.Success)
        {
            return (tomlMatch.Groups[1].Value, content[tomlMatch.Length..]);
        }

        // JSON frontmatter: starts with { on first line
        if (content.TrimStart().StartsWith("{"))
        {
            var braceCount = 0;
            var inString = false;
            var escape = false;
            
            for (int i = 0; i < content.Length; i++)
            {
                var c = content[i];
                
                if (escape)
                {
                    escape = false;
                    continue;
                }
                
                if (c == '\\' && inString)
                {
                    escape = true;
                    continue;
                }
                
                if (c == '"')
                {
                    inString = !inString;
                    continue;
                }
                
                if (!inString)
                {
                    if (c == '{') braceCount++;
                    if (c == '}') braceCount--;
                    
                    if (braceCount == 0)
                    {
                        return (content[..(i + 1)], content[(i + 1)..].TrimStart());
                    }
                }
            }
        }

        return (null, content);
    }

    private static void ParseFrontmatter(string frontmatter, EvidencePack pack)
    {
        pack.Metadata["hasFrontmatter"] = true;

        // Simple YAML-style parsing
        var lines = frontmatter.Split('\n');
        foreach (var line in lines)
        {
            var colonIndex = line.IndexOf(':');
            if (colonIndex > 0)
            {
                var key = line[..colonIndex].Trim().ToLowerInvariant();
                var value = line[(colonIndex + 1)..].Trim();
                
                // Remove quotes if present
                if ((value.StartsWith("\"") && value.EndsWith("\"")) ||
                    (value.StartsWith("'") && value.EndsWith("'")))
                {
                    value = value[1..^1];
                }

                // Map common frontmatter keys
                switch (key)
                {
                    case "title":
                        pack.Metadata["title"] = value;
                        break;
                    case "author" or "authors":
                        pack.Metadata["author"] = value;
                        break;
                    case "date" or "created" or "published":
                        pack.Metadata["docCreated"] = value;
                        if (DateTime.TryParse(value, out var dt))
                            pack.Metadata["docCreatedParsed"] = dt;
                        break;
                    case "modified" or "updated" or "lastmod":
                        pack.Metadata["docModified"] = value;
                        break;
                    case "description" or "summary" or "excerpt":
                        pack.Metadata["description"] = value;
                        break;
                    case "tags" or "keywords" or "categories":
                        pack.Metadata["tags"] = value;
                        break;
                    case "draft":
                        pack.Metadata["isDraft"] = value.ToLowerInvariant() == "true";
                        break;
                    case "slug":
                        pack.Metadata["slug"] = value;
                        break;
                    case "layout" or "template":
                        pack.Metadata["layout"] = value;
                        break;
                    default:
                        // Store other frontmatter under a prefix
                        if (!string.IsNullOrEmpty(value) && value != "[]" && value != "{}")
                        {
                            pack.Metadata[$"fm_{key}"] = value;
                        }
                        break;
                }
            }
        }
    }

    private static void ExtractStructure(string content, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        var lines = content.Split('\n');
        var headings = new List<(int level, string text, int lineNumber)>();
        var currentSection = new StringBuilder();
        var currentHeading = "Document";
        var currentLevel = 0;
        var lineNumber = 0;

        foreach (var line in lines)
        {
            if (cancellationToken.IsCancellationRequested) break;
            
            lineNumber++;
            
            // Check for ATX headings (# style)
            var headingMatch = Regex.Match(line, @"^(#{1,6})\s+(.+?)(?:\s*#*)?$");
            if (headingMatch.Success)
            {
                // Save previous section
                if (currentSection.Length > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = currentSection.ToString().Trim(),
                        Location = new ChunkLocation
                        {
                            Section = currentHeading
                        }
                    });
                    currentSection.Clear();
                }

                var level = headingMatch.Groups[1].Value.Length;
                var text = headingMatch.Groups[2].Value.Trim();
                headings.Add((level, text, lineNumber));
                currentHeading = text;
                currentLevel = level;
                continue;
            }

            // Check for Setext headings (underline style)
            if (lineNumber > 1 && Regex.IsMatch(line, @"^={3,}\s*$"))
            {
                // Previous line was an H1
                var prevLine = lines[lineNumber - 2].Trim();
                if (!string.IsNullOrEmpty(prevLine))
                {
                    headings.Add((1, prevLine, lineNumber - 1));
                    currentHeading = prevLine;
                    currentLevel = 1;
                    continue;
                }
            }
            
            if (lineNumber > 1 && Regex.IsMatch(line, @"^-{3,}\s*$"))
            {
                // Previous line was an H2 (or horizontal rule if prev line is empty)
                var prevLine = lines[lineNumber - 2].Trim();
                if (!string.IsNullOrEmpty(prevLine))
                {
                    headings.Add((2, prevLine, lineNumber - 1));
                    currentHeading = prevLine;
                    currentLevel = 2;
                    continue;
                }
            }

            currentSection.AppendLine(line);
        }

        // Save final section
        if (currentSection.Length > 0)
        {
            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = currentSection.ToString().Trim(),
                Location = new ChunkLocation
                {
                    Section = currentHeading
                }
            });
        }

        // Store heading structure
        if (headings.Count > 0)
        {
            pack.Metadata["headingCount"] = headings.Count;
            pack.Metadata["headings"] = headings.Select(h => new
            {
                level = h.level,
                text = h.text,
                line = h.lineNumber
            }).ToList();

            // Extract title from first H1 if not in frontmatter
            if (!pack.Metadata.ContainsKey("title"))
            {
                var firstH1 = headings.FirstOrDefault(h => h.level == 1);
                if (!string.IsNullOrEmpty(firstH1.text))
                {
                    pack.Metadata["title"] = firstH1.text;
                }
            }
        }

        // Word count
        var wordCount = Regex.Matches(content, @"\b\w+\b").Count;
        pack.Metadata["wordCount"] = wordCount;

        // Estimated reading time (assuming 200 words per minute)
        pack.Metadata["estimatedReadingMinutes"] = Math.Max(1, (int)Math.Ceiling(wordCount / 200.0));
    }

    private static void ExtractLinks(string content, EvidencePack pack)
    {
        var links = new List<object>();
        var images = new List<object>();

        // Inline links: [text](url "title")
        var inlineLinkMatches = Regex.Matches(content, @"\[([^\]]+)\]\(([^)\s]+)(?:\s+""([^""]+)"")?\)");
        foreach (Match match in inlineLinkMatches)
        {
            var text = match.Groups[1].Value;
            var url = match.Groups[2].Value;
            var title = match.Groups[3].Success ? match.Groups[3].Value : null;

            if (url.StartsWith("!"))
            {
                // It's an image
                continue;
            }

            links.Add(new { text, url, title });
        }

        // Image links: ![alt](url "title")
        var imageMatches = Regex.Matches(content, @"!\[([^\]]*)\]\(([^)\s]+)(?:\s+""([^""]+)"")?\)");
        foreach (Match match in imageMatches)
        {
            var alt = match.Groups[1].Value;
            var url = match.Groups[2].Value;
            var title = match.Groups[3].Success ? match.Groups[3].Value : null;

            images.Add(new { alt, url, title });
            
            pack.Content.Images.Add(new ImageInfo
            {
                Name = Path.GetFileName(url),
                Format = Path.GetExtension(url).TrimStart('.')
            });
        }

        // Reference-style links: [text][ref] or [text][]
        var refLinkMatches = Regex.Matches(content, @"\[([^\]]+)\]\[([^\]]*)\]");
        
        // Link definitions: [ref]: url "title"
        var linkDefs = new Dictionary<string, (string url, string? title)>(StringComparer.OrdinalIgnoreCase);
        var defMatches = Regex.Matches(content, @"^\[([^\]]+)\]:\s*(\S+)(?:\s+""([^""]+)"")?", RegexOptions.Multiline);
        foreach (Match match in defMatches)
        {
            var refId = match.Groups[1].Value;
            var url = match.Groups[2].Value;
            var title = match.Groups[3].Success ? match.Groups[3].Value : null;
            linkDefs[refId] = (url, title);
        }

        foreach (Match match in refLinkMatches)
        {
            var text = match.Groups[1].Value;
            var refId = string.IsNullOrEmpty(match.Groups[2].Value) ? text : match.Groups[2].Value;
            
            if (linkDefs.TryGetValue(refId, out var def))
            {
                links.Add(new { text, url = def.url, title = def.title });
            }
        }

        // Autolinks: <url> or bare URLs
        var autoLinkMatches = Regex.Matches(content, @"<(https?://[^>]+)>");
        foreach (Match match in autoLinkMatches)
        {
            links.Add(new { text = match.Groups[1].Value, url = match.Groups[1].Value, title = (string?)null });
        }

        if (links.Count > 0)
        {
            pack.Metadata["linkCount"] = links.Count;
            pack.Metadata["links"] = links;
        }

        if (images.Count > 0)
        {
            pack.Metadata["imageCount"] = images.Count;
        }
    }

    private static void ExtractCodeBlocks(string content, EvidencePack pack)
    {
        var codeBlocks = new List<object>();

        // Fenced code blocks: ```language
        var fencedMatches = Regex.Matches(content, @"```(\w*)\n(.*?)```", RegexOptions.Singleline);
        foreach (Match match in fencedMatches)
        {
            var language = match.Groups[1].Value;
            var code = match.Groups[2].Value.Trim();
            var lineCount = code.Split('\n').Length;

            codeBlocks.Add(new
            {
                language = string.IsNullOrEmpty(language) ? "unknown" : language,
                lineCount,
                preview = code.Length > 100 ? code[..100] + "..." : code
            });
        }

        // Indented code blocks (4 spaces or 1 tab)
        var indentedMatches = Regex.Matches(content, @"(?:^|\n\n)((?:(?:    |\t).+\n?)+)", RegexOptions.Multiline);
        foreach (Match match in indentedMatches)
        {
            var code = match.Groups[1].Value;
            // Remove leading indentation
            code = Regex.Replace(code, @"^(?:    |\t)", "", RegexOptions.Multiline).Trim();
            var lineCount = code.Split('\n').Length;

            if (lineCount > 0)
            {
                codeBlocks.Add(new
                {
                    language = "unknown",
                    lineCount,
                    preview = code.Length > 100 ? code[..100] + "..." : code
                });
            }
        }

        if (codeBlocks.Count > 0)
        {
            pack.Metadata["codeBlockCount"] = codeBlocks.Count;
            pack.Metadata["codeBlocks"] = codeBlocks;

            // Language breakdown
            var languages = codeBlocks
                .Select(b => (b as dynamic)?.language as string)
                .Where(l => !string.IsNullOrEmpty(l) && l != "unknown")
                .GroupBy(l => l)
                .ToDictionary(g => g.Key!, g => g.Count());

            if (languages.Count > 0)
            {
                pack.Metadata["codeLanguages"] = languages;
            }
        }
    }
}
