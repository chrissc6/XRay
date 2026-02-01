using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XRay.Core;
using XRay.Core.Models;

namespace XRay.Cli.Commands;

/// <summary>
/// Handles watching a folder for file changes
/// </summary>
public class WatchCommand : ICommand
{
    private readonly IServiceProvider? _serviceProvider;

    public WatchCommand() { }

    public WatchCommand(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions)
    {
        if (string.IsNullOrEmpty(args.FilePath))
        {
            Console.Error.WriteLine("Error: watch command requires a folder path");
            Console.Error.WriteLine("Usage: xray watch <folder> [options]");
            return 1;
        }

        var folderPath = Path.GetFullPath(args.FilePath);
        if (!Directory.Exists(folderPath))
        {
            Console.Error.WriteLine($"Error: Folder not found: {folderPath}");
            return 1;
        }

        var includePattern = args.Include ?? "*.*";
        
        // Status messages go to stderr to keep stdout clean for machine output
        Console.Error.WriteLine($"XRay Watcher");
        Console.Error.WriteLine($"Watching: {folderPath}");
        Console.Error.WriteLine($"Pattern: {includePattern}");
        Console.Error.WriteLine($"Output: {args.Output ?? "text"}");
        Console.Error.WriteLine($"Press Ctrl+C to stop...");
        Console.Error.WriteLine();

        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
            Console.Error.WriteLine("\nStopping watcher...");
        };

        var inspector = _serviceProvider?.GetRequiredService<FileInspector>() ?? new FileInspector();
        var options = new ExtractionOptions
        {
            Mode = (args.Mode ?? "summary").ToLowerInvariant() switch
            {
                "full" => ExtractionMode.Full,
                "metadata" => ExtractionMode.Metadata,
                "text" => ExtractionMode.Text,
                _ => ExtractionMode.Summary
            },
            MaxBytes = args.MaxBytes ?? 100 * 1024 * 1024,
            TimeoutMs = args.TimeoutMs ?? 30000,
            MaxTableRows = args.MaxTableRows ?? 1000
        };

        var processedFiles = new HashSet<string>();
        var outputDir = args.OutFile ?? Path.Combine(folderPath, ".xray-output");

        if (!string.IsNullOrEmpty(args.OutFile) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        using var watcher = new FileSystemWatcher(folderPath)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
            IncludeSubdirectories = args.Recursive ?? true,
            EnableRaisingEvents = true
        };

        // Set filter if simple pattern
        if (!includePattern.Contains(',') && !includePattern.Contains(';'))
        {
            watcher.Filter = includePattern;
        }

        async Task ProcessFile(string filePath)
        {
            // Skip if recently processed (debounce)
            var key = $"{filePath}:{File.GetLastWriteTimeUtc(filePath):O}";
            if (processedFiles.Contains(key)) return;
            processedFiles.Add(key);

            // Skip excluded patterns
            if (!string.IsNullOrEmpty(args.Exclude))
            {
                var excludePatterns = args.Exclude.Split(',', ';');
                var relativePath = Path.GetRelativePath(folderPath, filePath);
                if (excludePatterns.Any(p => relativePath.Contains(p.Trim(), StringComparison.OrdinalIgnoreCase)))
                    return;
            }

            try
            {
                var timestamp = DateTime.Now.ToString("HH:mm:ss");
                Console.Error.WriteLine($"[{timestamp}] Processing: {Path.GetFileName(filePath)}");

                var pack = await inspector.InspectAsync(filePath, options, cts.Token);

                if (!string.IsNullOrEmpty(args.OutFile))
                {
                    // Write to output directory
                    var outputFileName = Path.GetFileNameWithoutExtension(filePath) + ".json";
                    var outputPath = Path.Combine(outputDir, outputFileName);
                    var json = JsonSerializer.Serialize(pack, new JsonSerializerOptions(jsonOptions) { WriteIndented = true });
                    await File.WriteAllTextAsync(outputPath, json);
                    Console.Error.WriteLine($"  {ConsoleSymbols.Arrow} Saved: {outputFileName} ({pack.Status})");
                }
                else
                {
                    // Print to console - JSON/machine output goes to stdout, status to stderr
                    var outputFormat = (args.Output ?? "text").ToLowerInvariant();
                    var prettyPrint = args.Pretty ?? false;
                    var output = outputFormat switch
                    {
                        "json" => JsonSerializer.Serialize(pack, prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
                        "md" => OutputFormatter.FormatMarkdown(pack),
                        _ => $"  {ConsoleSymbols.Arrow} {pack.File.DetectedType} | {pack.File.SizeBytes:N0} bytes | {pack.Status}"
                    };
                    Console.WriteLine(output);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"  {ConsoleSymbols.Cross} Error: {ex.Message}");
            }
        }

        watcher.Created += async (s, e) => await ProcessFile(e.FullPath);
        watcher.Changed += async (s, e) => await ProcessFile(e.FullPath);
        watcher.Renamed += async (s, e) => await ProcessFile(e.FullPath);

        // Keep running until cancelled
        try
        {
            await Task.Delay(Timeout.Infinite, cts.Token);
        }
        catch (TaskCanceledException)
        {
            // Expected when Ctrl+C is pressed
        }

        Console.Error.WriteLine("Watcher stopped.");
        return 0;
    }
}
