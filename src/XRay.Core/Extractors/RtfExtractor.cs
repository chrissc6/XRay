using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from Rich Text Format files (.rtf)
/// </summary>
public class RtfExtractor : IExtractor
{
    public string Name => "RtfExtractor";
    public int Priority => 12; // After text extractor, before Word

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".rtf"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/rtf",
        "text/rtf"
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
                var rtfContent = File.ReadAllText(filePath);
                
                // Verify it's RTF
                if (!rtfContent.TrimStart().StartsWith("{\\rtf"))
                {
                    pack.Errors.Add("File does not appear to be valid RTF format");
                    return;
                }

                // Extract metadata
                ExtractMetadata(rtfContent, pack);

                // Extract text content
                if (options.Mode != ExtractionMode.Metadata)
                {
                    var plainText = ConvertRtfToPlainText(rtfContent);
                    
                    if (!string.IsNullOrWhiteSpace(plainText))
                    {
                        pack.Content.TextChunks.Add(new TextChunk
                        {
                            Text = plainText,
                            Location = new ChunkLocation { Section = "body" }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"RtfExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractMetadata(string rtfContent, EvidencePack pack)
    {
        // Extract info group metadata
        var infoMatch = Regex.Match(rtfContent, @"\{\\info\s*(.*?)\}", RegexOptions.Singleline);
        if (infoMatch.Success)
        {
            var info = infoMatch.Groups[1].Value;
            
            // Title
            var titleMatch = Regex.Match(info, @"\{\\title\s+([^}]*)\}");
            if (titleMatch.Success)
                pack.Metadata["title"] = CleanRtfText(titleMatch.Groups[1].Value);
            
            // Author
            var authorMatch = Regex.Match(info, @"\{\\author\s+([^}]*)\}");
            if (authorMatch.Success)
                pack.Metadata["author"] = CleanRtfText(authorMatch.Groups[1].Value);
            
            // Subject
            var subjectMatch = Regex.Match(info, @"\{\\subject\s+([^}]*)\}");
            if (subjectMatch.Success)
                pack.Metadata["subject"] = CleanRtfText(subjectMatch.Groups[1].Value);
            
            // Keywords
            var keywordsMatch = Regex.Match(info, @"\{\\keywords\s+([^}]*)\}");
            if (keywordsMatch.Success)
                pack.Metadata["keywords"] = CleanRtfText(keywordsMatch.Groups[1].Value);
            
            // Operator (last editor)
            var operatorMatch = Regex.Match(info, @"\{\\operator\s+([^}]*)\}");
            if (operatorMatch.Success)
                pack.Metadata["lastModifiedBy"] = CleanRtfText(operatorMatch.Groups[1].Value);
            
            // Creation date
            var creatimMatch = Regex.Match(info, @"\\creatim\\yr(\d+)\\mo(\d+)\\dy(\d+)(?:\\hr(\d+)\\min(\d+))?");
            if (creatimMatch.Success)
            {
                try
                {
                    var year = int.Parse(creatimMatch.Groups[1].Value);
                    var month = int.Parse(creatimMatch.Groups[2].Value);
                    var day = int.Parse(creatimMatch.Groups[3].Value);
                    var hour = creatimMatch.Groups[4].Success ? int.Parse(creatimMatch.Groups[4].Value) : 0;
                    var min = creatimMatch.Groups[5].Success ? int.Parse(creatimMatch.Groups[5].Value) : 0;
                    pack.Metadata["docCreated"] = new DateTime(year, month, day, hour, min, 0);
                }
                catch { }
            }
            
            // Revision date
            var revtimMatch = Regex.Match(info, @"\\revtim\\yr(\d+)\\mo(\d+)\\dy(\d+)(?:\\hr(\d+)\\min(\d+))?");
            if (revtimMatch.Success)
            {
                try
                {
                    var year = int.Parse(revtimMatch.Groups[1].Value);
                    var month = int.Parse(revtimMatch.Groups[2].Value);
                    var day = int.Parse(revtimMatch.Groups[3].Value);
                    var hour = revtimMatch.Groups[4].Success ? int.Parse(revtimMatch.Groups[4].Value) : 0;
                    var min = revtimMatch.Groups[5].Success ? int.Parse(revtimMatch.Groups[5].Value) : 0;
                    pack.Metadata["docModified"] = new DateTime(year, month, day, hour, min, 0);
                }
                catch { }
            }
            
            // Version/revision number
            var versionMatch = Regex.Match(info, @"\{\\version\s*(\d+)\}");
            if (versionMatch.Success)
                pack.Metadata["revision"] = versionMatch.Groups[1].Value;
            
            // Number of pages
            var npageMatch = Regex.Match(info, @"\{\\nofpages\s*(\d+)\}");
            if (npageMatch.Success)
                pack.Metadata["pageCount"] = int.Parse(npageMatch.Groups[1].Value);
            
            // Number of words
            var nwordMatch = Regex.Match(info, @"\{\\nofwords\s*(\d+)\}");
            if (nwordMatch.Success)
                pack.Metadata["wordCount"] = int.Parse(nwordMatch.Groups[1].Value);
            
            // Number of characters
            var ncharMatch = Regex.Match(info, @"\{\\nofchars\s*(\d+)\}");
            if (ncharMatch.Success)
                pack.Metadata["characterCount"] = int.Parse(ncharMatch.Groups[1].Value);
        }

        // Detect RTF version
        var versionHeaderMatch = Regex.Match(rtfContent, @"\{\\rtf(\d+)");
        if (versionHeaderMatch.Success)
            pack.Metadata["rtfVersion"] = versionHeaderMatch.Groups[1].Value;

        // Detect default font
        var deffMatch = Regex.Match(rtfContent, @"\\deff(\d+)");
        if (deffMatch.Success)
            pack.Metadata["defaultFontIndex"] = deffMatch.Groups[1].Value;

        // Count embedded objects
        var objectCount = Regex.Matches(rtfContent, @"\\object").Count;
        if (objectCount > 0)
            pack.Metadata["embeddedObjectCount"] = objectCount;

        // Count pictures
        var pictCount = Regex.Matches(rtfContent, @"\\pict").Count;
        if (pictCount > 0)
            pack.Metadata["pictureCount"] = pictCount;
    }

    private static string ConvertRtfToPlainText(string rtf)
    {
        var sb = new StringBuilder();
        var i = 0;
        var braceDepth = 0;
        var skipGroup = false;
        var skipToChar = false;

        // Groups to skip (contain binary/non-text data)
        var skipGroups = new HashSet<string> { "fonttbl", "colortbl", "stylesheet", "pict", "object", "themedata", "colorschememapping" };

        while (i < rtf.Length)
        {
            var c = rtf[i];

            if (c == '{')
            {
                braceDepth++;
                
                // Check if this is a group we should skip
                var nextPart = rtf.Substring(i, Math.Min(50, rtf.Length - i));
                foreach (var skip in skipGroups)
                {
                    if (nextPart.Contains($"\\{skip}") || nextPart.Contains($"\\*\\{skip}"))
                    {
                        skipGroup = true;
                        break;
                    }
                }
                
                i++;
                continue;
            }

            if (c == '}')
            {
                braceDepth--;
                if (braceDepth <= 1)
                    skipGroup = false;
                i++;
                continue;
            }

            if (skipGroup && braceDepth > 1)
            {
                i++;
                continue;
            }

            if (c == '\\')
            {
                i++;
                if (i >= rtf.Length) break;
                
                c = rtf[i];
                
                // Escaped characters
                if (c == '\\' || c == '{' || c == '}')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }

                // Control word
                var controlWord = new StringBuilder();
                while (i < rtf.Length && char.IsLetter(rtf[i]))
                {
                    controlWord.Append(rtf[i]);
                    i++;
                }

                // Skip numeric parameter
                while (i < rtf.Length && (char.IsDigit(rtf[i]) || rtf[i] == '-'))
                {
                    i++;
                }

                // Skip space delimiter
                if (i < rtf.Length && rtf[i] == ' ')
                {
                    i++;
                }

                var word = controlWord.ToString();
                
                // Handle common control words
                switch (word)
                {
                    case "par":
                    case "line":
                        sb.AppendLine();
                        break;
                    case "tab":
                        sb.Append('\t');
                        break;
                    case "emdash":
                        sb.Append('—');
                        break;
                    case "endash":
                        sb.Append('–');
                        break;
                    case "bullet":
                        sb.Append('\u2022'); // •
                        break;
                    case "lquote":
                        sb.Append('\u2018'); // '
                        break;
                    case "rquote":
                        sb.Append('\u2019'); // '
                        break;
                    case "ldblquote":
                        sb.Append('\u201C'); // "
                        break;
                    case "rdblquote":
                        sb.Append('\u201D'); // "
                        break;
                }

                continue;
            }

            // Regular character
            if (c == '\r' || c == '\n')
            {
                // Ignore literal newlines in RTF
                i++;
                continue;
            }

            sb.Append(c);
            i++;
        }

        // Clean up result
        var result = sb.ToString();
        
        // Remove excessive whitespace
        result = Regex.Replace(result, @"[ \t]+", " ");
        result = Regex.Replace(result, @"\n{3,}", "\n\n");
        
        return result.Trim();
    }

    private static string CleanRtfText(string text)
    {
        // Remove control sequences from metadata values
        text = Regex.Replace(text, @"\\[a-z]+\d*\s?", "");
        return text.Trim();
    }
}
