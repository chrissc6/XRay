using System.Text;
using MetadataExtractor;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts metadata from video files (.mp4, .mkv, .avi, .mov, .webm, .wmv)
/// </summary>
public class VideoExtractor : IExtractor
{
    public string Name => "VideoExtractor";
    public int Priority => 36; // After audio, before images

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".flv", ".mpeg", ".mpg", ".3gp", ".ogv"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "video/mp4",
        "video/x-m4v",
        "video/x-matroska",
        "video/avi",
        "video/x-msvideo",
        "video/quicktime",
        "video/webm",
        "video/x-ms-wmv",
        "video/x-flv",
        "video/mpeg",
        "video/3gpp",
        "video/ogg"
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

                // Use MetadataExtractor for supported formats
                try
                {
                    var directories = ImageMetadataReader.ReadMetadata(filePath);
                    ExtractFromMetadataDirectories(directories, pack);
                }
                catch
                {
                    // MetadataExtractor may not support all video formats
                    ExtractBasicInfo(filePath, pack, ext);
                }

                // Try to extract additional info from file structure
                switch (ext)
                {
                    case ".mp4" or ".m4v" or ".mov":
                        ExtractMp4Info(filePath, pack);
                        break;
                    case ".mkv" or ".webm":
                        ExtractMatroskaInfo(filePath, pack);
                        break;
                    case ".avi":
                        ExtractAviInfo(filePath, pack);
                        break;
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"VideoExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractFromMetadataDirectories(IReadOnlyList<MetadataExtractor.Directory> directories, EvidencePack pack)
    {
        foreach (var directory in directories)
        {
            // Skip file-related directories
            if (directory.Name == "File" || directory.Name == "File Type")
                continue;

            foreach (var tag in directory.Tags)
            {
                var key = NormalizeTagName(tag.Name);
                var value = tag.Description;

                if (string.IsNullOrEmpty(value) || value == "0" || value == "Unknown")
                    continue;

                // Map common video metadata
                switch (key.ToLowerInvariant())
                {
                    case "width" or "imagewidth" or "videowidth":
                        if (int.TryParse(value.Split(' ')[0], out var width))
                            pack.Metadata["width"] = width;
                        break;
                    case "height" or "imageheight" or "videoheight":
                        if (int.TryParse(value.Split(' ')[0], out var height))
                            pack.Metadata["height"] = height;
                        break;
                    case "duration":
                        pack.Metadata["duration"] = value;
                        break;
                    case "rotation":
                        pack.Metadata["rotation"] = value;
                        break;
                    case "framerate" or "videoframerate":
                        pack.Metadata["frameRate"] = value;
                        break;
                    case "bitrate" or "videobitrate":
                        pack.Metadata["bitrate"] = value;
                        break;
                    case "codec" or "videocodec" or "compressor" or "compressorname":
                        pack.Metadata["videoCodec"] = value;
                        break;
                    case "audiocodec":
                        pack.Metadata["audioCodec"] = value;
                        break;
                    case "audiobitrate":
                        pack.Metadata["audioBitrate"] = value;
                        break;
                    case "samplerate" or "audiosamplerate":
                        pack.Metadata["audioSampleRate"] = value;
                        break;
                    case "channels" or "audiochannels":
                        pack.Metadata["audioChannels"] = value;
                        break;
                    case "title":
                        pack.Metadata["title"] = value;
                        break;
                    case "artist" or "author":
                        pack.Metadata["author"] = value;
                        break;
                    case "album":
                        pack.Metadata["album"] = value;
                        break;
                    case "year" or "date" or "creationdate":
                        pack.Metadata["year"] = value;
                        break;
                    case "genre":
                        pack.Metadata["genre"] = value;
                        break;
                    case "comment" or "description":
                        pack.Metadata["description"] = value;
                        break;
                    case "encoder" or "encodedby" or "software":
                        pack.Metadata["encoder"] = value;
                        break;
                    case "handler" or "handlertype":
                        // Track type info
                        break;
                    case "majorversion" or "majorformatversion":
                        pack.Metadata["containerVersion"] = value;
                        break;
                    default:
                        // Store other metadata
                        if (!pack.Metadata.ContainsKey(key) && value.Length < 500)
                        {
                            pack.Metadata[$"video_{key}"] = value;
                        }
                        break;
                }
            }
        }

        // Calculate resolution string
        if (pack.Metadata.ContainsKey("width") && pack.Metadata.ContainsKey("height"))
        {
            var w = Convert.ToInt32(pack.Metadata["width"]);
            var h = Convert.ToInt32(pack.Metadata["height"]);
            pack.Metadata["resolution"] = $"{w}x{h}";
            pack.Metadata["aspectRatio"] = CalculateAspectRatio(w, h);
            pack.Metadata["quality"] = DetermineQuality(w, h);
        }
    }

    private static void ExtractBasicInfo(string filePath, EvidencePack pack, string ext)
    {
        pack.Warnings.Add($"Limited metadata extraction for {ext} format. Install additional codecs for full support.");
    }

    private static void ExtractMp4Info(string filePath, EvidencePack pack)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            var buffer = new byte[8];

            while (fs.Position < fs.Length - 8)
            {
                // Read atom header
                if (fs.Read(buffer, 0, 8) != 8) break;

                var size = (buffer[0] << 24) | (buffer[1] << 16) | (buffer[2] << 8) | buffer[3];
                var type = Encoding.ASCII.GetString(buffer, 4, 4);

                if (size < 8) break;

                // Check for moov atom (movie metadata)
                if (type == "moov")
                {
                    pack.Metadata["containerType"] = "QuickTime/MP4";
                    pack.Metadata["hasMoovAtom"] = true;
                    break;
                }
                
                // Check for ftyp (file type)
                if (type == "ftyp")
                {
                    var ftypData = new byte[Math.Min(size - 8, 20)];
                    fs.Read(ftypData, 0, ftypData.Length);
                    var brand = Encoding.ASCII.GetString(ftypData, 0, Math.Min(4, ftypData.Length)).Trim('\0');
                    pack.Metadata["brand"] = brand;
                    
                    // Seek to next atom
                    fs.Seek(size - 8 - ftypData.Length, SeekOrigin.Current);
                    continue;
                }

                // Skip to next atom
                fs.Seek(size - 8, SeekOrigin.Current);
            }
        }
        catch
        {
            // Best-effort parsing
        }
    }

    private static void ExtractMatroskaInfo(string filePath, EvidencePack pack)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            var buffer = new byte[4];
            
            if (fs.Read(buffer, 0, 4) == 4)
            {
                // Check for EBML header (Matroska signature)
                if (buffer[0] == 0x1A && buffer[1] == 0x45 && buffer[2] == 0xDF && buffer[3] == 0xA3)
                {
                    pack.Metadata["containerType"] = "Matroska/WebM";
                    pack.Metadata["hasEbmlHeader"] = true;

                    // Read a bit more to determine if WebM
                    var moreBuffer = new byte[40];
                    if (fs.Read(moreBuffer, 0, 40) >= 40)
                    {
                        var docType = Encoding.ASCII.GetString(moreBuffer);
                        if (docType.Contains("webm"))
                        {
                            pack.Metadata["containerSubtype"] = "WebM";
                        }
                        else if (docType.Contains("matroska"))
                        {
                            pack.Metadata["containerSubtype"] = "Matroska";
                        }
                    }
                }
            }
        }
        catch
        {
            // Best-effort parsing
        }
    }

    private static void ExtractAviInfo(string filePath, EvidencePack pack)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            var buffer = new byte[12];
            
            if (fs.Read(buffer, 0, 12) == 12)
            {
                // Check for RIFF header
                if (buffer[0] == 'R' && buffer[1] == 'I' && buffer[2] == 'F' && buffer[3] == 'F')
                {
                    var format = Encoding.ASCII.GetString(buffer, 8, 4);
                    if (format == "AVI ")
                    {
                        pack.Metadata["containerType"] = "AVI (RIFF)";
                        
                        var fileSize = (buffer[4]) | (buffer[5] << 8) | (buffer[6] << 16) | (buffer[7] << 24);
                        pack.Metadata["riffSize"] = fileSize;
                    }
                }
            }
        }
        catch
        {
            // Best-effort parsing
        }
    }

    private static string NormalizeTagName(string tagName)
    {
        return tagName
            .Replace(" ", "")
            .Replace("-", "")
            .Replace("_", "");
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".mp4" => "MPEG-4 Part 14 (MP4)",
        ".m4v" => "MPEG-4 Video (M4V)",
        ".mkv" => "Matroska Video (MKV)",
        ".avi" => "Audio Video Interleave (AVI)",
        ".mov" => "QuickTime Movie (MOV)",
        ".webm" => "WebM Video",
        ".wmv" => "Windows Media Video (WMV)",
        ".flv" => "Flash Video (FLV)",
        ".mpeg" or ".mpg" => "MPEG Video",
        ".3gp" => "3GPP Mobile Video",
        ".ogv" => "Ogg Video",
        _ => $"Video ({ext})"
    };

    private static string CalculateAspectRatio(int width, int height)
    {
        var gcd = Gcd(width, height);
        var w = width / gcd;
        var h = height / gcd;

        // Common aspect ratios
        if ((w == 16 && h == 9) || Math.Abs((double)width / height - 16.0 / 9) < 0.02)
            return "16:9";
        if ((w == 4 && h == 3) || Math.Abs((double)width / height - 4.0 / 3) < 0.02)
            return "4:3";
        if ((w == 21 && h == 9) || Math.Abs((double)width / height - 21.0 / 9) < 0.02)
            return "21:9";
        if ((w == 1 && h == 1))
            return "1:1";

        return $"{w}:{h}";
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            var t = b;
            b = a % b;
            a = t;
        }
        return a;
    }

    private static string DetermineQuality(int width, int height)
    {
        var pixels = width * height;
        
        return pixels switch
        {
            >= 8294400 => "4K UHD (2160p+)",     // 3840x2160+
            >= 2073600 => "Full HD (1080p)",     // 1920x1080+
            >= 921600 => "HD (720p)",            // 1280x720+
            >= 409920 => "SD (480p)",            // 854x480+
            >= 230400 => "Low (360p)",           // 640x360+
            _ => "Very Low (<360p)"
        };
    }
}
