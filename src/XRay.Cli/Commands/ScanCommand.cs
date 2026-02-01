using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XRay.Core;
using XRay.Core.Export;
using XRay.Core.Models;

namespace XRay.Cli.Commands;

/// <summary>
/// Handles scanning a folder for files
/// </summary>
public class ScanCommand : ICommand
{
    private readonly IServiceProvider? _serviceProvider;

    public ScanCommand() { }

    public ScanCommand(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions)
    {
        if (string.IsNullOrEmpty(args.FilePath))
        {
            Console.Error.WriteLine("Error: No folder specified");
            Console.Error.WriteLine("Usage: xray scan <folder> [options]");
            return 1;
        }

        var folderPath = Path.GetFullPath(args.FilePath);

        if (!Directory.Exists(folderPath))
        {
            Console.Error.WriteLine($"Error: Folder not found: {folderPath}");
            return 1;
        }

        args.WriteStatus($"Scanning: {folderPath}");

        var extractionMode = (args.Mode ?? "summary").ToLowerInvariant() switch
        {
            "full" => ExtractionMode.Full,
            "metadata" => ExtractionMode.Metadata,
            "text" => ExtractionMode.Text,
            "tables" => ExtractionMode.Tables,
            "forensic" => ExtractionMode.Forensic,
            _ => ExtractionMode.Summary
        };

        var options = new ExtractionOptions
        {
            Mode = extractionMode,
            MaxBytes = args.MaxBytes ?? 100 * 1024 * 1024,
            TimeoutMs = args.TimeoutMs ?? 30000,
            MaxTableRows = args.MaxTableRows ?? 1000
        };

        // Build search pattern
        var searchOption = (args.Recursive ?? true) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var pattern = string.IsNullOrEmpty(args.Include) ? "*" : args.Include;

        // Get files
        var files = Directory.GetFiles(folderPath, pattern, searchOption);
        
        // Apply exclude filter
        if (!string.IsNullOrEmpty(args.Exclude))
        {
            var excludePatterns = args.Exclude.Split(',', StringSplitOptions.RemoveEmptyEntries);
            files = files.Where(f => !excludePatterns.Any(p => 
                f.Contains(p.Trim(), StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(f).Contains(p.Trim(), StringComparison.OrdinalIgnoreCase)
            )).ToArray();
        }

        args.WriteStatus($"Found {files.Length} file(s) to process");

        var inspector = _serviceProvider?.GetRequiredService<FileInspector>() 
            ?? new FileInspector(enableOcr: args.EnableOcr ?? false);
        var results = new List<EvidencePack>();
        var errorCount = 0;

        // Process files with progress
        foreach (var file in files)
        {
            try
            {
                args.WriteStatus($"  Processing: {Path.GetFileName(file)}");

                var pack = await inspector.InspectAsync(file, options);
                results.Add(pack);

                if (pack.Status == "error")
                    errorCount++;
            }
            catch (Exception ex)
            {
                errorCount++;
                args.WriteStatus($"  Error: {ex.Message}");
            }
        }

        // Output results
        var outputFormat = (args.Output ?? "text").ToLowerInvariant();
        var prettyPrint = args.Pretty ?? false;
        var outputText = outputFormat switch
        {
            "json" => OutputFormatter.FormatScanJson(results, folderPath, prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
            "md" => OutputFormatter.FormatScanMarkdown(results, folderPath),
            "qa" => AgentExporter.ToQaContext(results),
            "jsonl" => AgentExporter.ToJsonLines(results),
            "rag" => JsonSerializer.Serialize(results.Select(AgentExporter.ToAgentDocument), prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
            _ => OutputFormatter.FormatScanText(results, folderPath)
        };

        if (!string.IsNullOrEmpty(args.OutFile))
        {
            await File.WriteAllTextAsync(args.OutFile, outputText);
            args.WriteStatus($"Output written to: {args.OutFile}");
        }
        else
        {
            Console.WriteLine(outputText);
        }

        args.WriteStatus($"Scan complete: {results.Count} files, {errorCount} errors");

        return errorCount > 0 ? 2 : 0;
    }
}
