using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

// Alias to resolve ambiguity with SharpCompress.Common.ExtractionOptions
using CoreExtractionOptions = XRay.Core.Models.ExtractionOptions;

/// <summary>
/// Extracts content from archive files (zip, 7z, rar, tar, gz)
/// </summary>
public class ArchiveExtractor : IExtractor
{
    public string Name => "ArchiveExtractor";
    public int Priority => 25;

    // Callback for recursive inspection (set by FileInspector)
    public Func<string, CoreExtractionOptions, int, CancellationToken, Task<EvidencePack>>? InspectChildCallback { get; set; }

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".gzip", ".tgz", ".bz2", ".xz", ".lz"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/zip",
        "application/x-zip-compressed",
        "application/x-7z-compressed",
        "application/vnd.rar",
        "application/x-rar-compressed",
        "application/x-tar",
        "application/gzip",
        "application/x-gzip",
        "application/x-bzip2",
        "application/x-xz"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, CoreExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await ExtractWithDepthAsync(filePath, pack, options, 0, cancellationToken);
    }

    private async Task ExtractWithDepthAsync(string filePath, EvidencePack pack, CoreExtractionOptions options, int depth, CancellationToken cancellationToken)
    {
        try
        {
            using var archive = ArchiveFactory.Open(filePath);
            
            var containerInfo = new ContainerInfo
            {
                Type = archive.Type.ToString(),
                Entries = new List<string>(),
                EntryCount = 0
            };

            long totalUncompressedSize = 0;
            int fileCount = 0;
            int dirCount = 0;
            var extensions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in archive.Entries)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // Zip bomb protection - check entry count
                if (containerInfo.EntryCount >= options.ZipMaxFiles)
                {
                    pack.Warnings.Add($"Archive contains more than {options.ZipMaxFiles} entries. Listing truncated.");
                    pack.Telemetry.SafetyTriggered.Add("MaxEntriesExceeded");
                    break;
                }

                // Track entry
                containerInfo.EntryCount++;
                
                if (entry.IsDirectory)
                {
                    dirCount++;
                }
                else
                {
                    fileCount++;
                    totalUncompressedSize += entry.Size;

                    // Zip bomb protection - check total uncompressed size
                    if (totalUncompressedSize > options.ZipMaxTotalBytes)
                    {
                        pack.Warnings.Add($"Archive uncompressed size exceeds {options.ZipMaxTotalBytes / (1024 * 1024)}MB limit. Possible zip bomb.");
                        pack.Telemetry.SafetyTriggered.Add("ZipBombDetected");
                        break;
                    }

                    // Track extension statistics
                    var ext = Path.GetExtension(entry.Key ?? "");
                    if (!string.IsNullOrEmpty(ext))
                    {
                        extensions[ext] = extensions.GetValueOrDefault(ext) + 1;
                    }
                }

                // Add to entries list (limit to first 100 for display)
                if (containerInfo.Entries.Count < 100)
                {
                    var entryInfo = entry.IsDirectory 
                        ? $"[DIR] {entry.Key}"
                        : $"{entry.Key} ({FormatSize(entry.Size)})";
                    containerInfo.Entries.Add(entryInfo);
                }
            }

            pack.Analysis.ContainerInfo = containerInfo;

            // Add metadata
            pack.Metadata["archiveType"] = archive.Type.ToString();
            pack.Metadata["fileCount"] = fileCount;
            pack.Metadata["directoryCount"] = dirCount;
            pack.Metadata["totalEntries"] = containerInfo.EntryCount;
            pack.Metadata["uncompressedSize"] = totalUncompressedSize;
            pack.Metadata["uncompressedSizeFormatted"] = FormatSize(totalUncompressedSize);
            
            if (extensions.Any())
            {
                pack.Metadata["fileTypes"] = extensions
                    .OrderByDescending(kv => kv.Value)
                    .Take(10)
                    .ToDictionary(kv => kv.Key, kv => kv.Value);
            }

            // Calculate compression ratio
            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Length > 0 && totalUncompressedSize > 0)
            {
                var ratio = (double)totalUncompressedSize / fileInfo.Length;
                pack.Metadata["compressionRatio"] = Math.Round(ratio, 2);
                
                // Warn about suspicious compression ratios (potential zip bomb)
                if (ratio > 100)
                {
                    pack.Warnings.Add($"Suspicious compression ratio ({ratio:N0}:1). May be a zip bomb.");
                }
            }

            // Check if archive is encrypted
            if (archive.Entries.Any(e => e.IsEncrypted))
            {
                pack.Metadata["encrypted"] = true;
                pack.Warnings.Add("Archive contains encrypted entries.");
            }

            // Recursive extraction if enabled and within depth limit
            if (options.Recursive && depth < options.MaxDepth && InspectChildCallback != null && options.Mode == ExtractionMode.Full)
            {
                await ExtractChildrenAsync(archive, pack, options, depth, cancellationToken);
            }
        }
        catch (InvalidDataException ex)
        {
            pack.Errors.Add($"ArchiveExtractor: Archive appears corrupt or invalid - {ex.Message}");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                                                   ex.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase))
        {
            pack.Errors.Add("ArchiveExtractor: Archive is password protected or encrypted");
        }
        catch (IOException ex)
        {
            pack.Errors.Add($"ArchiveExtractor: I/O error reading archive - {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            pack.Errors.Add($"ArchiveExtractor: Access denied - {ex.Message}");
        }
        catch (NotSupportedException ex)
        {
            pack.Errors.Add($"ArchiveExtractor: Unsupported archive format - {ex.Message}");
        }
        catch (OutOfMemoryException)
        {
            pack.Errors.Add("ArchiveExtractor: Archive too large - out of memory");
        }
        catch (Exception ex)
        {
            pack.Errors.Add($"ArchiveExtractor: Unexpected error - {ex.Message}");
        }
    }

    private async Task ExtractChildrenAsync(IArchive archive, EvidencePack pack, CoreExtractionOptions options, int depth, CancellationToken cancellationToken)
    {
        // Create a temp directory for extraction
        var tempDir = Path.Combine(Path.GetTempPath(), "xray_extract_" + Guid.NewGuid().ToString("N")[..8]);
        
        try
        {
            Directory.CreateDirectory(tempDir);
            
            int extractedCount = 0;
            int maxToExtract = Math.Min(options.MaxEmbedded, 20); // Limit recursive extraction

            foreach (var entry in archive.Entries.Where(e => !e.IsDirectory))
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                if (extractedCount >= maxToExtract)
                {
                    pack.Warnings.Add($"Recursive extraction limited to {maxToExtract} files.");
                    break;
                }

                // Skip encrypted entries
                if (entry.IsEncrypted)
                    continue;

                // Skip very large files
                if (entry.Size > options.MaxBytes)
                {
                    pack.Warnings.Add($"Skipped large file in archive: {entry.Key} ({FormatSize(entry.Size)})");
                    continue;
                }

                try
                {
                    // Extract to temp
                    var entryPath = Path.Combine(tempDir, Path.GetFileName(entry.Key ?? $"entry_{extractedCount}"));
                    
                    using (var entryStream = entry.OpenEntryStream())
                    using (var fileStream = File.Create(entryPath))
                    {
                        await entryStream.CopyToAsync(fileStream, cancellationToken);
                    }

                    // Inspect the extracted file
                    if (InspectChildCallback != null)
                    {
                        var childOptions = new CoreExtractionOptions
                        {
                            Mode = options.Mode,
                            MaxBytes = options.MaxBytes,
                            TimeoutMs = options.TimeoutMs / 2, // Reduce timeout for children
                            MaxDepth = options.MaxDepth,
                            Recursive = options.Recursive,
                            ZipMaxFiles = options.ZipMaxFiles / 2,
                            ZipMaxTotalBytes = options.ZipMaxTotalBytes / 2
                        };

                        var childPack = await InspectChildCallback(entryPath, childOptions, depth + 1, cancellationToken);
                        
                        // Update the file path to show original archive path
                        childPack.File.Path = $"{pack.File.Path}!{entry.Key}";
                        childPack.File.FileName = Path.GetFileName(entry.Key ?? "unknown");
                        
                        pack.Children.Add(childPack);
                        extractedCount++;
                    }
                }
                catch (Exception ex)
                {
                    pack.Warnings.Add($"Failed to extract/inspect {entry.Key}: {ex.Message}");
                }
            }

            if (extractedCount > 0)
            {
                pack.Metadata["childrenExtracted"] = extractedCount;
            }
        }
        finally
        {
            // Clean up temp directory
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    private static string FormatSize(long bytes)
    {
        string[] sizes = { "B", "KB", "MB", "GB", "TB" };
        double len = bytes;
        int order = 0;
        while (len >= 1024 && order < sizes.Length - 1)
        {
            order++;
            len /= 1024;
        }
        return $"{len:0.##} {sizes[order]}";
    }
}
