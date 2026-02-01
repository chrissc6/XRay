using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts metadata from image files
/// </summary>
public class ImageExtractor : IExtractor
{
    public string Name => "ImageExtractor";
    public int Priority => 40;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tiff", ".tif",
        ".webp", ".heic", ".heif", ".ico", ".svg", ".raw", ".cr2",
        ".nef", ".arw", ".dng", ".orf", ".rw2"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/gif", "image/bmp",
        "image/tiff", "image/webp", "image/heic", "image/heif",
        "image/x-icon", "image/svg+xml"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || 
               SupportedMimeTypes.Contains(detectedMimeType) ||
               detectedMimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var directories = ImageMetadataReader.ReadMetadata(filePath);

                var imageInfo = new ImageInfo
                {
                    Name = Path.GetFileName(filePath),
                    Format = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant()
                };

                var exifData = new Dictionary<string, string>();

                foreach (var directory in directories)
                {
                    foreach (var tag in directory.Tags)
                    {
                        var key = $"{directory.Name}/{tag.Name}";
                        var value = tag.Description ?? string.Empty;

                        // Extract specific useful metadata
                        switch (tag.Name)
                        {
                            case "Image Width":
                            case "Exif Image Width":
                                if (int.TryParse(ExtractNumber(value), out var width))
                                    imageInfo.Width = width;
                                break;
                            case "Image Height":
                            case "Exif Image Height":
                                if (int.TryParse(ExtractNumber(value), out var height))
                                    imageInfo.Height = height;
                                break;
                        }

                        // Add to EXIF dictionary (limit size)
                        if (exifData.Count < 100 && !string.IsNullOrEmpty(value))
                        {
                            exifData[key] = value.Length > 200 ? value[..200] + "..." : value;
                        }
                    }

                    // Special handling for EXIF IFD0 directory
                    if (directory is ExifIfd0Directory exifDir)
                    {
                        if (exifDir.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var dateTime))
                            pack.Metadata["dateTaken"] = dateTime;
                        
                        var make = exifDir.GetDescription(ExifDirectoryBase.TagMake);
                        var model = exifDir.GetDescription(ExifDirectoryBase.TagModel);
                        if (!string.IsNullOrEmpty(make))
                            pack.Metadata["cameraMake"] = make;
                        if (!string.IsNullOrEmpty(model))
                            pack.Metadata["cameraModel"] = model;
                    }

                    // GPS info
                    if (directory is GpsDirectory gpsDir)
                    {
                        var latRef = gpsDir.GetDescription(GpsDirectory.TagLatitudeRef);
                        var lat = gpsDir.GetDescription(GpsDirectory.TagLatitude);
                        var lonRef = gpsDir.GetDescription(GpsDirectory.TagLongitudeRef);
                        var lon = gpsDir.GetDescription(GpsDirectory.TagLongitude);
                        if (!string.IsNullOrEmpty(lat) && !string.IsNullOrEmpty(lon))
                        {
                            pack.Metadata["gpsLatitude"] = $"{lat} {latRef}";
                            pack.Metadata["gpsLongitude"] = $"{lon} {lonRef}";
                        }
                    }
                }

                imageInfo.Exif = exifData;
                pack.Content.Images.Add(imageInfo);

                pack.Metadata["directoryCount"] = directories.Count;
                pack.Metadata["tagCount"] = directories.Sum(d => d.TagCount);
            }
            catch (IOException ex)
            {
                pack.Errors.Add($"ImageExtractor: I/O error reading image - {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                pack.Errors.Add($"ImageExtractor: Access denied - {ex.Message}");
            }
            catch (OutOfMemoryException)
            {
                pack.Errors.Add("ImageExtractor: Image too large - out of memory");
            }
            catch (Exception ex) when (ex.Message.Contains("corrupt", StringComparison.OrdinalIgnoreCase) ||
                                       ex.Message.Contains("invalid", StringComparison.OrdinalIgnoreCase))
            {
                pack.Errors.Add($"ImageExtractor: Image appears corrupt or invalid - {ex.Message}");
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"ImageExtractor: Unexpected error - {ex.Message}");
            }
        }, cancellationToken);
    }

    private static string ExtractNumber(string value)
    {
        // Extract numeric part from strings like "1920 pixels"
        var numericPart = new string(value.TakeWhile(c => char.IsDigit(c)).ToArray());
        return numericPart;
    }
}
