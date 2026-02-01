using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Mpeg;
using MetadataExtractor.Formats.QuickTime;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts metadata from audio files (.mp3, .wav, .flac, .m4a, .ogg, .wma, .aac)
/// </summary>
public class AudioExtractor : IExtractor
{
    public string Name => "AudioExtractor";
    public int Priority => 35; // Before image extractor

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".wma", ".aiff", ".aif", ".ape", ".opus"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "audio/mpeg",
        "audio/mp3",
        "audio/wav",
        "audio/x-wav",
        "audio/wave",
        "audio/flac",
        "audio/x-flac",
        "audio/mp4",
        "audio/m4a",
        "audio/x-m4a",
        "audio/aac",
        "audio/ogg",
        "audio/vorbis",
        "audio/x-ms-wma",
        "audio/aiff",
        "audio/x-aiff",
        "audio/ape",
        "audio/opus"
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
                
                // Use MetadataExtractor for common formats
                try
                {
                    var directories = ImageMetadataReader.ReadMetadata(filePath);
                    ExtractFromMetadataDirectories(directories, pack, ext);
                }
                catch
                {
                    // MetadataExtractor may not support all formats, fall back to basic analysis
                    ExtractBasicInfo(filePath, pack, ext);
                }

                // Read ID3 tags directly for MP3 files
                if (ext == ".mp3")
                {
                    ExtractId3Tags(filePath, pack);
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"AudioExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExtractFromMetadataDirectories(IReadOnlyList<MetadataExtractor.Directory> directories, EvidencePack pack, string ext)
    {
        foreach (var directory in directories)
        {
            // Skip file-related directories
            if (directory.Name == "File" || directory.Name == "File Type")
                continue;

            foreach (var tag in directory.Tags)
            {
                var key = NormalizeTagName(directory.Name, tag.Name);
                var value = tag.Description;

                if (string.IsNullOrEmpty(value) || value == "0" || value == "Unknown")
                    continue;

                // Map common audio metadata
                switch (key.ToLowerInvariant())
                {
                    case "title" or "mp3_title":
                        pack.Metadata["title"] = value;
                        break;
                    case "artist" or "mp3_artist" or "performer":
                        pack.Metadata["artist"] = value;
                        break;
                    case "album" or "mp3_album":
                        pack.Metadata["album"] = value;
                        break;
                    case "year" or "mp3_year" or "date":
                        pack.Metadata["year"] = value;
                        break;
                    case "genre" or "mp3_genre":
                        pack.Metadata["genre"] = value;
                        break;
                    case "track" or "tracknumber" or "mp3_track":
                        pack.Metadata["trackNumber"] = value;
                        break;
                    case "comment" or "mp3_comment":
                        pack.Metadata["comment"] = value;
                        break;
                    case "composer":
                        pack.Metadata["composer"] = value;
                        break;
                    case "albumartist" or "album artist":
                        pack.Metadata["albumArtist"] = value;
                        break;
                    case "duration" or "length":
                        pack.Metadata["duration"] = value;
                        break;
                    case "bitrate" or "audio bitrate":
                        pack.Metadata["bitrate"] = value;
                        break;
                    case "samplerate" or "sample rate" or "sampling rate":
                        pack.Metadata["sampleRate"] = value;
                        break;
                    case "channels" or "channel count":
                        pack.Metadata["channels"] = value;
                        break;
                    case "bits per sample" or "bit depth":
                        pack.Metadata["bitsPerSample"] = value;
                        break;
                    case "encoder" or "encoded by" or "encoding":
                        pack.Metadata["encoder"] = value;
                        break;
                    case "codec":
                        pack.Metadata["codec"] = value;
                        break;
                    default:
                        // Store other metadata with prefix
                        if (!pack.Metadata.ContainsKey(key) && value.Length < 500)
                        {
                            pack.Metadata[$"audio_{key}"] = value;
                        }
                        break;
                }
            }
        }

        pack.Metadata["format"] = GetFormatName(ext);
    }

    private static void ExtractBasicInfo(string filePath, EvidencePack pack, string ext)
    {
        pack.Metadata["format"] = GetFormatName(ext);
        pack.Warnings.Add($"Limited metadata extraction for {ext} format. Some tags may not be available.");
    }

    private static void ExtractId3Tags(string filePath, EvidencePack pack)
    {
        try
        {
            using var fs = File.OpenRead(filePath);
            var buffer = new byte[10];
            
            // Check for ID3v2 header
            if (fs.Read(buffer, 0, 10) == 10 && buffer[0] == 'I' && buffer[1] == 'D' && buffer[2] == '3')
            {
                var majorVersion = buffer[3];
                var minorVersion = buffer[4];
                pack.Metadata["id3Version"] = $"ID3v2.{majorVersion}.{minorVersion}";

                // Calculate tag size (syncsafe integer)
                var tagSize = (buffer[6] << 21) | (buffer[7] << 14) | (buffer[8] << 7) | buffer[9];
                pack.Metadata["id3TagSize"] = tagSize;
            }

            // Check for ID3v1 at end of file
            fs.Seek(-128, SeekOrigin.End);
            var id3v1Buffer = new byte[128];
            if (fs.Read(id3v1Buffer, 0, 128) == 128 && 
                id3v1Buffer[0] == 'T' && id3v1Buffer[1] == 'A' && id3v1Buffer[2] == 'G')
            {
                if (!pack.Metadata.ContainsKey("id3Version"))
                    pack.Metadata["id3Version"] = "ID3v1";

                // Extract ID3v1 tags if we don't have them from ID3v2
                if (!pack.Metadata.ContainsKey("title"))
                {
                    var title = System.Text.Encoding.Latin1.GetString(id3v1Buffer, 3, 30).TrimEnd('\0', ' ');
                    if (!string.IsNullOrEmpty(title)) pack.Metadata["title"] = title;
                }
                
                if (!pack.Metadata.ContainsKey("artist"))
                {
                    var artist = System.Text.Encoding.Latin1.GetString(id3v1Buffer, 33, 30).TrimEnd('\0', ' ');
                    if (!string.IsNullOrEmpty(artist)) pack.Metadata["artist"] = artist;
                }
                
                if (!pack.Metadata.ContainsKey("album"))
                {
                    var album = System.Text.Encoding.Latin1.GetString(id3v1Buffer, 63, 30).TrimEnd('\0', ' ');
                    if (!string.IsNullOrEmpty(album)) pack.Metadata["album"] = album;
                }
                
                if (!pack.Metadata.ContainsKey("year"))
                {
                    var year = System.Text.Encoding.Latin1.GetString(id3v1Buffer, 93, 4).TrimEnd('\0', ' ');
                    if (!string.IsNullOrEmpty(year)) pack.Metadata["year"] = year;
                }

                // ID3v1.1 track number
                if (id3v1Buffer[125] == 0 && id3v1Buffer[126] != 0)
                {
                    if (!pack.Metadata.ContainsKey("trackNumber"))
                        pack.Metadata["trackNumber"] = (int)id3v1Buffer[126];
                }

                // Genre (ID3v1 genre codes)
                var genreCode = id3v1Buffer[127];
                if (genreCode < Id3Genres.Length && !pack.Metadata.ContainsKey("genre"))
                {
                    pack.Metadata["genre"] = Id3Genres[genreCode];
                }
            }

            // Estimate duration from file size for CBR MP3s
            if (!pack.Metadata.ContainsKey("duration") && pack.Metadata.ContainsKey("bitrate"))
            {
                var bitrateStr = pack.Metadata["bitrate"]?.ToString() ?? "";
                if (int.TryParse(bitrateStr.Split(' ')[0], out var bitrate) && bitrate > 0)
                {
                    var fileSize = fs.Length;
                    var durationSeconds = (fileSize * 8.0) / (bitrate * 1000);
                    var duration = TimeSpan.FromSeconds(durationSeconds);
                    pack.Metadata["estimatedDuration"] = $"{(int)duration.TotalMinutes}:{duration.Seconds:D2}";
                }
            }
        }
        catch
        {
            // ID3 parsing is best-effort
        }
    }

    private static string NormalizeTagName(string directoryName, string tagName)
    {
        // Remove common prefixes and normalize
        var name = tagName
            .Replace(" ", "")
            .Replace("-", "")
            .Replace("_", "");
        
        return name;
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".mp3" => "MPEG Audio Layer 3 (MP3)",
        ".wav" => "Waveform Audio (WAV)",
        ".flac" => "Free Lossless Audio Codec (FLAC)",
        ".m4a" => "MPEG-4 Audio (M4A/AAC)",
        ".aac" => "Advanced Audio Coding (AAC)",
        ".ogg" => "Ogg Vorbis",
        ".wma" => "Windows Media Audio (WMA)",
        ".aiff" or ".aif" => "Audio Interchange File Format (AIFF)",
        ".ape" => "Monkey's Audio (APE)",
        ".opus" => "Opus Audio",
        _ => $"Audio ({ext})"
    };

    // ID3v1 genre list
    private static readonly string[] Id3Genres = 
    {
        "Blues", "Classic Rock", "Country", "Dance", "Disco", "Funk", "Grunge", "Hip-Hop",
        "Jazz", "Metal", "New Age", "Oldies", "Other", "Pop", "R&B", "Rap", "Reggae",
        "Rock", "Techno", "Industrial", "Alternative", "Ska", "Death Metal", "Pranks",
        "Soundtrack", "Euro-Techno", "Ambient", "Trip-Hop", "Vocal", "Jazz+Funk", "Fusion",
        "Trance", "Classical", "Instrumental", "Acid", "House", "Game", "Sound Clip",
        "Gospel", "Noise", "AlternRock", "Bass", "Soul", "Punk", "Space", "Meditative",
        "Instrumental Pop", "Instrumental Rock", "Ethnic", "Gothic", "Darkwave",
        "Techno-Industrial", "Electronic", "Pop-Folk", "Eurodance", "Dream", "Southern Rock",
        "Comedy", "Cult", "Gangsta", "Top 40", "Christian Rap", "Pop/Funk", "Jungle",
        "Native American", "Cabaret", "New Wave", "Psychadelic", "Rave", "Showtunes",
        "Trailer", "Lo-Fi", "Tribal", "Acid Punk", "Acid Jazz", "Polka", "Retro",
        "Musical", "Rock & Roll", "Hard Rock"
    };
}
