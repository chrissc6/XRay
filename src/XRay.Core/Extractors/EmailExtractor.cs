using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts content from email files (.eml, .msg)
/// </summary>
public class EmailExtractor : IExtractor
{
    public string Name => "EmailExtractor";
    public int Priority => 18;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".eml", ".msg"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "message/rfc822",
        "application/vnd.ms-outlook"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();

        await Task.Run(() =>
        {
            try
            {
                if (ext == ".eml")
                {
                    ExtractEmlFile(filePath, pack, options, cancellationToken);
                }
                else if (ext == ".msg")
                {
                    ExtractMsgFile(filePath, pack, options, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"EmailExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractEmlFile(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        var content = File.ReadAllText(filePath);
        var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bodyStartIndex = 0;
        var currentHeader = "";
        var currentValue = new StringBuilder();

        // Parse headers
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            
            // Empty line marks end of headers
            if (string.IsNullOrWhiteSpace(line))
            {
                // Save last header
                if (!string.IsNullOrEmpty(currentHeader))
                {
                    headers[currentHeader] = currentValue.ToString().Trim();
                }
                bodyStartIndex = i + 1;
                break;
            }

            // Continuation of previous header (starts with whitespace)
            if (line.StartsWith(" ") || line.StartsWith("\t"))
            {
                currentValue.Append(" ");
                currentValue.Append(line.Trim());
                continue;
            }

            // Save previous header
            if (!string.IsNullOrEmpty(currentHeader))
            {
                headers[currentHeader] = currentValue.ToString().Trim();
            }

            // New header
            var colonIndex = line.IndexOf(':');
            if (colonIndex > 0)
            {
                currentHeader = line[..colonIndex].Trim();
                currentValue = new StringBuilder(line[(colonIndex + 1)..].Trim());
            }
        }

        // Add metadata from headers
        if (headers.TryGetValue("From", out var from))
            pack.Metadata["from"] = DecodeHeaderValue(from);
        
        if (headers.TryGetValue("To", out var to))
            pack.Metadata["to"] = DecodeHeaderValue(to);
        
        if (headers.TryGetValue("Cc", out var cc))
            pack.Metadata["cc"] = DecodeHeaderValue(cc);
        
        if (headers.TryGetValue("Bcc", out var bcc))
            pack.Metadata["bcc"] = DecodeHeaderValue(bcc);
        
        if (headers.TryGetValue("Subject", out var subject))
            pack.Metadata["subject"] = DecodeHeaderValue(subject);
        
        if (headers.TryGetValue("Date", out var date))
        {
            pack.Metadata["emailDate"] = date;
            if (DateTime.TryParse(date, out var parsedDate))
                pack.Metadata["emailDateParsed"] = parsedDate;
        }
        
        if (headers.TryGetValue("Message-ID", out var messageId))
            pack.Metadata["messageId"] = messageId;
        
        if (headers.TryGetValue("Content-Type", out var contentType))
            pack.Metadata["contentType"] = contentType;
        
        if (headers.TryGetValue("X-Mailer", out var mailer))
            pack.Metadata["mailer"] = mailer;

        // Extract body
        if (options.Mode != ExtractionMode.Metadata && bodyStartIndex < lines.Length)
        {
            var body = string.Join("\n", lines.Skip(bodyStartIndex));
            
            // Handle multipart messages
            if (contentType?.Contains("multipart", StringComparison.OrdinalIgnoreCase) == true)
            {
                var boundary = ExtractBoundary(contentType);
                if (!string.IsNullOrEmpty(boundary))
                {
                    ExtractMultipartContent(body, boundary, pack);
                }
                else
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = body,
                        Location = new ChunkLocation { Section = "body" }
                    });
                }
            }
            else
            {
                // Plain text or HTML
                var decodedBody = DecodeBody(body, headers);
                pack.Content.TextChunks.Add(new TextChunk
                {
                    Text = decodedBody,
                    Location = new ChunkLocation { Section = "body" }
                });
            }
        }

        // Count attachments (basic detection)
        var attachmentCount = 0;
        if (contentType?.Contains("multipart", StringComparison.OrdinalIgnoreCase) == true)
        {
            var boundary = ExtractBoundary(contentType);
            if (!string.IsNullOrEmpty(boundary))
            {
                var parts = content.Split(new[] { "--" + boundary }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    if (part.Contains("Content-Disposition", StringComparison.OrdinalIgnoreCase) &&
                        part.Contains("attachment", StringComparison.OrdinalIgnoreCase))
                    {
                        attachmentCount++;
                        
                        // Extract attachment info
                        var filenameMatch = Regex.Match(part, @"filename\s*=\s*""?([^""\r\n]+)""?", RegexOptions.IgnoreCase);
                        if (filenameMatch.Success)
                        {
                            pack.Content.Attachments.Add(new AttachmentInfo
                            {
                                Name = DecodeHeaderValue(filenameMatch.Groups[1].Value.Trim()),
                                Type = "email-attachment"
                            });
                        }
                    }
                }
            }
        }
        
        pack.Metadata["attachmentCount"] = attachmentCount;
        pack.Metadata["headerCount"] = headers.Count;
    }

    private static void ExtractMsgFile(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken)
    {
        // .msg files are Outlook-specific compound documents (OLE format)
        // For full parsing, we'd need a library like MsgReader or OpenMcdf
        // Here we provide basic info and suggest using .eml format
        
        pack.Metadata["format"] = "Microsoft Outlook Message (MSG)";
        pack.Warnings.Add("MSG format has limited support. For full extraction, convert to EML format.");
        
        // Try to read what we can from the file
        try
        {
            using var stream = File.OpenRead(filePath);
            var buffer = new byte[Math.Min(stream.Length, 4096)];
            stream.Read(buffer, 0, buffer.Length);
            
            // Check for OLE signature
            if (buffer.Length >= 8 && 
                buffer[0] == 0xD0 && buffer[1] == 0xCF && 
                buffer[2] == 0x11 && buffer[3] == 0xE0)
            {
                pack.Metadata["oleFormat"] = true;
                
                // Try to find subject in the binary data
                var text = Encoding.Unicode.GetString(buffer);
                var subjectMatch = Regex.Match(text, @"Subject[:\s]+([^\x00]+)", RegexOptions.IgnoreCase);
                if (subjectMatch.Success)
                {
                    pack.Metadata["subjectHint"] = subjectMatch.Groups[1].Value.Trim();
                }
            }
        }
        catch
        {
            // Ignore errors in MSG parsing
        }
    }

    private static string? ExtractBoundary(string contentType)
    {
        var match = Regex.Match(contentType, @"boundary\s*=\s*""?([^"";\s]+)""?", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static void ExtractMultipartContent(string body, string boundary, EvidencePack pack)
    {
        var parts = body.Split(new[] { "--" + boundary }, StringSplitOptions.RemoveEmptyEntries);
        
        foreach (var part in parts)
        {
            if (part.Trim() == "--" || string.IsNullOrWhiteSpace(part)) continue;
            
            var partLines = part.Split(new[] { "\r\n\r\n", "\n\n" }, 2, StringSplitOptions.None);
            if (partLines.Length < 2) continue;
            
            var partHeaders = partLines[0];
            var partBody = partLines[1];
            
            // Check content type
            var isTextPlain = partHeaders.Contains("text/plain", StringComparison.OrdinalIgnoreCase);
            var isTextHtml = partHeaders.Contains("text/html", StringComparison.OrdinalIgnoreCase);
            var isAttachment = partHeaders.Contains("attachment", StringComparison.OrdinalIgnoreCase);
            
            if (!isAttachment && (isTextPlain || isTextHtml))
            {
                // Decode the body if needed
                var decodedBody = partBody;
                if (partHeaders.Contains("base64", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var bytes = Convert.FromBase64String(partBody.Trim());
                        decodedBody = Encoding.UTF8.GetString(bytes);
                    }
                    catch { }
                }
                else if (partHeaders.Contains("quoted-printable", StringComparison.OrdinalIgnoreCase))
                {
                    decodedBody = DecodeQuotedPrintable(partBody);
                }
                
                // Strip HTML if it's HTML content
                if (isTextHtml)
                {
                    decodedBody = StripHtml(decodedBody);
                }
                
                pack.Content.TextChunks.Add(new TextChunk
                {
                    Text = decodedBody.Trim(),
                    Location = new ChunkLocation 
                    { 
                        Section = isTextPlain ? "text/plain" : "text/html" 
                    }
                });
            }
        }
    }

    private static string DecodeHeaderValue(string value)
    {
        // Decode RFC 2047 encoded words like =?UTF-8?B?...?= or =?UTF-8?Q?...?=
        var pattern = @"=\?([^?]+)\?([BQ])\?([^?]+)\?=";
        
        return Regex.Replace(value, pattern, match =>
        {
            var charset = match.Groups[1].Value;
            var encoding = match.Groups[2].Value.ToUpperInvariant();
            var encodedText = match.Groups[3].Value;
            
            try
            {
                var textEncoding = Encoding.GetEncoding(charset);
                byte[] bytes;
                
                if (encoding == "B")
                {
                    bytes = Convert.FromBase64String(encodedText);
                }
                else // Q
                {
                    bytes = DecodeQuotedPrintableBytes(encodedText.Replace("_", " "));
                }
                
                return textEncoding.GetString(bytes);
            }
            catch
            {
                return match.Value;
            }
        }, RegexOptions.IgnoreCase);
    }

    private static string DecodeBody(string body, Dictionary<string, string> headers)
    {
        var encoding = "7bit";
        if (headers.TryGetValue("Content-Transfer-Encoding", out var cte))
        {
            encoding = cte.Trim().ToLowerInvariant();
        }
        
        return encoding switch
        {
            "base64" => DecodeBase64(body),
            "quoted-printable" => DecodeQuotedPrintable(body),
            _ => body
        };
    }

    private static string DecodeBase64(string input)
    {
        try
        {
            var bytes = Convert.FromBase64String(input.Replace("\r", "").Replace("\n", ""));
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return input;
        }
    }

    private static string DecodeQuotedPrintable(string input)
    {
        var result = new StringBuilder();
        var lines = input.Split('\n');
        
        foreach (var line in lines)
        {
            var processedLine = line.TrimEnd('\r');
            
            // Handle soft line breaks
            if (processedLine.EndsWith("="))
            {
                processedLine = processedLine[..^1];
            }
            else
            {
                processedLine += "\n";
            }
            
            // Decode =XX sequences
            var i = 0;
            while (i < processedLine.Length)
            {
                if (processedLine[i] == '=' && i + 2 < processedLine.Length)
                {
                    var hex = processedLine.Substring(i + 1, 2);
                    if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var value))
                    {
                        result.Append((char)value);
                        i += 3;
                        continue;
                    }
                }
                result.Append(processedLine[i]);
                i++;
            }
        }
        
        return result.ToString().TrimEnd('\n');
    }

    private static byte[] DecodeQuotedPrintableBytes(string input)
    {
        var result = new List<byte>();
        var i = 0;
        
        while (i < input.Length)
        {
            if (input[i] == '=' && i + 2 < input.Length)
            {
                var hex = input.Substring(i + 1, 2);
                if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var value))
                {
                    result.Add((byte)value);
                    i += 3;
                    continue;
                }
            }
            result.Add((byte)input[i]);
            i++;
        }
        
        return result.ToArray();
    }

    private static string StripHtml(string html)
    {
        // Remove scripts and styles
        var result = Regex.Replace(html, @"<script[^>]*>[\s\S]*?</script>", "", RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"<style[^>]*>[\s\S]*?</style>", "", RegexOptions.IgnoreCase);
        
        // Replace common HTML entities
        result = result
            .Replace("&nbsp;", " ")
            .Replace("&amp;", "&")
            .Replace("&lt;", "<")
            .Replace("&gt;", ">")
            .Replace("&quot;", "\"")
            .Replace("&#39;", "'");
        
        // Replace br and p tags with newlines
        result = Regex.Replace(result, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"</p>", "\n\n", RegexOptions.IgnoreCase);
        
        // Remove all HTML tags
        result = Regex.Replace(result, @"<[^>]+>", "");
        
        // Normalize whitespace
        result = Regex.Replace(result, @"[ \t]+", " ");
        result = Regex.Replace(result, @"\n{3,}", "\n\n");
        
        return result.Trim();
    }
}
