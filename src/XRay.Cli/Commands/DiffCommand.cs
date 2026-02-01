using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XRay.Core;
using XRay.Core.Comparison;
using XRay.Core.Models;

namespace XRay.Cli.Commands;

/// <summary>
/// Handles comparing two files
/// </summary>
public class DiffCommand : ICommand
{
    private readonly IServiceProvider? _serviceProvider;

    public DiffCommand() { }

    public DiffCommand(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions)
    {
        if (string.IsNullOrEmpty(args.FilePath) || string.IsNullOrEmpty(args.File2Path))
        {
            Console.Error.WriteLine("Error: diff command requires two files");
            Console.Error.WriteLine("Usage: xray diff <file1> <file2> [options]");
            return 1;
        }

        var file1 = Path.GetFullPath(args.FilePath);
        var file2 = Path.GetFullPath(args.File2Path);

        if (!File.Exists(file1))
        {
            Console.Error.WriteLine($"Error: File not found: {file1}");
            return 1;
        }

        if (!File.Exists(file2))
        {
            Console.Error.WriteLine($"Error: File not found: {file2}");
            return 1;
        }

        args.WriteStatus($"Comparing: {Path.GetFileName(file1)} vs {Path.GetFileName(file2)}");

        var differ = _serviceProvider?.GetRequiredService<FileDiffer>() ?? new FileDiffer();
        var extractionMode = (args.Mode ?? "full").ToLowerInvariant() switch
        {
            "full" => ExtractionMode.Full,
            "metadata" => ExtractionMode.Metadata,
            "text" => ExtractionMode.Text,
            _ => ExtractionMode.Full // Default to full for diff
        };

        var options = new ExtractionOptions { Mode = extractionMode };
        var report = await differ.DiffFilesAsync(file1, file2, options);

        // Format output
        var outputFormat = (args.Output ?? "text").ToLowerInvariant();
        var prettyPrint = args.Pretty ?? false;
        var outputText = outputFormat switch
        {
            "json" => JsonSerializer.Serialize(report, prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
            "md" => OutputFormatter.FormatDiffMarkdown(report),
            _ => OutputFormatter.FormatDiffText(report)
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

        return report.Identical ? 0 : 1;
    }
}
