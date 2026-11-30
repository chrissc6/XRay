using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using XRay.Core;
using XRay.Core.Comparison;
using XRay.Core.Models;
using XRay.Core.Validation;

namespace XRay.Mcp;

/// <summary>
/// MCP Tools for XRay file inspection capabilities
/// </summary>
[McpServerToolType]
public class XRayTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Inspect a file and extract its contents, metadata, and structure
    /// </summary>
    [McpServerTool(Name = "xray_inspect", ReadOnly = true), Description("Inspect a file and extract its contents, metadata, and structure. Returns structured data including text, tables, images, and metadata.")]
    public Task<string> InspectFile(
        [Description("Absolute path to the file to inspect")] string path,
        [Description("Extraction mode: summary, full, metadata, text, tables, or forensic")] string mode = "summary",
        [Description("Enable OCR for extracting text from images")] bool enableOcr = false,
        CancellationToken cancellationToken = default)
        => McpUsageAudit.RunAsync("xray_inspect", [path], () => InspectFileCore(path, mode, enableOcr, cancellationToken));

    private async Task<string> InspectFileCore(
        string path,
        string mode,
        bool enableOcr,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
            return JsonSerializer.Serialize(new { error = "Path is required" }, JsonOptions);

        if (!File.Exists(path))
            return JsonSerializer.Serialize(new { error = $"File not found: {path}" }, JsonOptions);

        try
        {
            var inspector = new FileInspector(enableOcr);
            var options = new ExtractionOptions
            {
                Mode = ParseMode(mode),
                MaxBytes = 100 * 1024 * 1024,
                TimeoutMs = 30000
            };

            var pack = await inspector.InspectAsync(path, options, cancellationToken);
            return JsonSerializer.Serialize(pack, JsonOptions);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions);
        }
    }

    /// <summary>
    /// Scan a directory and inspect all matching files
    /// </summary>
    [McpServerTool(Name = "xray_scan", ReadOnly = true), Description("Scan a directory and inspect all matching files. Returns a summary of all files found.")]
    public Task<string> ScanDirectory(
        [Description("Absolute path to the directory to scan")] string path,
        [Description("Scan subdirectories recursively")] bool recursive = true,
        [Description("Include pattern (e.g., *.pdf, *.xlsx)")] string? include = null,
        [Description("Exclude patterns, comma-separated (e.g., node_modules,bin)")] string? exclude = null,
        [Description("Maximum number of files to inspect")] int maxFiles = 100,
        CancellationToken cancellationToken = default)
        => McpUsageAudit.RunAsync("xray_scan", [include], () => ScanDirectoryCore(path, recursive, include, exclude, maxFiles, cancellationToken));

    private async Task<string> ScanDirectoryCore(
        string path,
        bool recursive,
        string? include,
        string? exclude,
        int maxFiles,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
            return JsonSerializer.Serialize(new { error = "Path is required" }, JsonOptions);

        if (!Directory.Exists(path))
            return JsonSerializer.Serialize(new { error = $"Directory not found: {path}" }, JsonOptions);

        try
        {
            var inspector = new FileInspector();
            var options = new ExtractionOptions
            {
                Mode = ExtractionMode.Summary,
                MaxBytes = 50 * 1024 * 1024,
                TimeoutMs = 15000
            };

            // Build search pattern
            var searchPattern = include ?? "*.*";
            var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            // Get files
            var files = Directory.GetFiles(path, searchPattern, searchOption);

            // Apply exclude patterns
            if (!string.IsNullOrEmpty(exclude))
            {
                var excludePatterns = exclude.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                files = files.Where(f => !excludePatterns.Any(p => f.Contains(p, StringComparison.OrdinalIgnoreCase))).ToArray();
            }

            // Limit files
            files = files.Take(maxFiles).ToArray();

            var results = new List<object>();
            foreach (var file in files)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                try
                {
                    var pack = await inspector.InspectAsync(file, options, cancellationToken);
                    results.Add(new
                    {
                        path = file,
                        fileName = Path.GetFileName(file),
                        detectedType = pack.File.DetectedType,
                        sizeBytes = pack.File.SizeBytes,
                        status = pack.Status,
                        extractors = pack.Telemetry.ExtractorsUsed,
                        errors = pack.Errors.Count,
                        warnings = pack.Warnings.Count
                    });
                }
                catch (Exception ex)
                {
                    results.Add(new
                    {
                        path = file,
                        fileName = Path.GetFileName(file),
                        error = ex.Message
                    });
                }
            }

            return JsonSerializer.Serialize(new
            {
                directory = path,
                totalFiles = files.Length,
                scanned = results.Count,
                results
            }, JsonOptions);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions);
        }
    }

    /// <summary>
    /// Compare two files and show differences
    /// </summary>
    [McpServerTool(Name = "xray_diff", ReadOnly = true), Description("Compare two files and show the differences between them.")]
    public Task<string> DiffFiles(
        [Description("Path to the first file")] string file1,
        [Description("Path to the second file")] string file2,
        CancellationToken cancellationToken = default)
        => McpUsageAudit.RunAsync("xray_diff", [file1, file2], () => DiffFilesCore(file1, file2, cancellationToken));

    private async Task<string> DiffFilesCore(
        string file1,
        string file2,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(file1) || string.IsNullOrWhiteSpace(file2))
            return JsonSerializer.Serialize(new { error = "Both file1 and file2 are required" }, JsonOptions);

        if (!File.Exists(file1))
            return JsonSerializer.Serialize(new { error = $"File not found: {file1}" }, JsonOptions);

        if (!File.Exists(file2))
            return JsonSerializer.Serialize(new { error = $"File not found: {file2}" }, JsonOptions);

        try
        {
            var differ = new FileDiffer();

            var options = new ExtractionOptions
            {
                Mode = ExtractionMode.Full,
                MaxBytes = 50 * 1024 * 1024,
                TimeoutMs = 30000
            };

            var result = await differ.DiffFilesAsync(file1, file2, options, cancellationToken);
            return JsonSerializer.Serialize(result, JsonOptions);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions);
        }
    }

    /// <summary>
    /// Validate a file against rules
    /// </summary>
    [McpServerTool(Name = "xray_validate", ReadOnly = true), Description("Validate a file against a set of rules. Returns validation results with pass/fail status.")]
    public Task<string> ValidateFile(
        [Description("Path to the file to validate")] string path,
        [Description("Built-in ruleset: basic, excel, or document")] string ruleset = "basic",
        CancellationToken cancellationToken = default)
        => McpUsageAudit.RunAsync("xray_validate", [path], () => ValidateFileCore(path, ruleset, cancellationToken));

    private async Task<string> ValidateFileCore(
        string path,
        string ruleset,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
            return JsonSerializer.Serialize(new { error = "Path is required" }, JsonOptions);

        if (!File.Exists(path))
            return JsonSerializer.Serialize(new { error = $"File not found: {path}" }, JsonOptions);

        try
        {
            var validator = new FileValidator();

            var options = new ExtractionOptions
            {
                Mode = ExtractionMode.Full,
                MaxBytes = 50 * 1024 * 1024,
                TimeoutMs = 30000
            };

            // Get built-in ruleset
            var rules = FileValidator.GetBuiltInRuleSet(ruleset.ToLowerInvariant());

            var result = await validator.ValidateFileAsync(path, rules, options, cancellationToken);
            return JsonSerializer.Serialize(result, JsonOptions);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions);
        }
    }

    /// <summary>
    /// Get file metadata only (fast inspection)
    /// </summary>
    [McpServerTool(Name = "xray_metadata", ReadOnly = true), Description("Get file metadata only. This is faster than full inspection and returns file type, size, hash, and basic properties.")]
    public Task<string> GetMetadata(
        [Description("Absolute path to the file")] string path,
        CancellationToken cancellationToken = default)
        => McpUsageAudit.RunAsync("xray_metadata", [path], () => GetMetadataCore(path, cancellationToken));

    private async Task<string> GetMetadataCore(
        string path,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
            return JsonSerializer.Serialize(new { error = "Path is required" }, JsonOptions);

        if (!File.Exists(path))
            return JsonSerializer.Serialize(new { error = $"File not found: {path}" }, JsonOptions);

        try
        {
            var inspector = new FileInspector();
            var options = new ExtractionOptions
            {
                Mode = ExtractionMode.Metadata,
                MaxBytes = 10 * 1024 * 1024,
                TimeoutMs = 10000
            };

            var pack = await inspector.InspectAsync(path, options, cancellationToken);
            
            return JsonSerializer.Serialize(new
            {
                pack.File,
                pack.Metadata,
                pack.Status,
                pack.Telemetry.ExtractorsUsed,
                pack.Telemetry.TimingMs
            }, JsonOptions);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions);
        }
    }

    private static ExtractionMode ParseMode(string mode)
    {
        return mode.ToLowerInvariant() switch
        {
            "full" => ExtractionMode.Full,
            "metadata" => ExtractionMode.Metadata,
            "text" => ExtractionMode.Text,
            "tables" => ExtractionMode.Tables,
            "forensic" => ExtractionMode.Forensic,
            _ => ExtractionMode.Summary
        };
    }
}
