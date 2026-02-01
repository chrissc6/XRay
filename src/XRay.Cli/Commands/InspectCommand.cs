using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XRay.Core;
using XRay.Core.Export;
using XRay.Core.Models;

namespace XRay.Cli.Commands;

/// <summary>
/// Handles inspecting a single file
/// </summary>
public class InspectCommand : ICommand
{
    private readonly IServiceProvider? _serviceProvider;

    public InspectCommand() { }

    public InspectCommand(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions)
    {
        if (string.IsNullOrEmpty(args.FilePath))
        {
            Console.Error.WriteLine("Error: No file specified");
            return 1;
        }

        var filePath = Path.GetFullPath(args.FilePath);

        if (!File.Exists(filePath))
        {
            Console.Error.WriteLine($"Error: File not found: {filePath}");
            return 1;
        }

        args.WriteStatus($"Inspecting: {filePath}");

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

        var inspector = _serviceProvider?.GetRequiredService<FileInspector>() 
            ?? new FileInspector(enableOcr: args.EnableOcr ?? false);
        var pack = await inspector.InspectAsync(filePath, options);

        // Format output
        var outputFormat = (args.Output ?? "text").ToLowerInvariant();
        var prettyPrint = args.Pretty ?? false;
        var outputText = outputFormat switch
        {
            "json" => OutputFormatter.FormatJson(pack, prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
            "md" => OutputFormatter.FormatMarkdown(pack),
            "qa" => AgentExporter.ToQaContext(pack),
            "rag" => JsonSerializer.Serialize(AgentExporter.ToAgentDocument(pack), prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
            "jsonl" => AgentExporter.ToJsonLines(new[] { pack }),
            _ => OutputFormatter.FormatText(pack, args.Quiet)
        };

        // Write output
        if (!string.IsNullOrEmpty(args.OutFile))
        {
            await File.WriteAllTextAsync(args.OutFile, outputText);
            args.WriteStatus($"Output written to: {args.OutFile}");
        }
        else
        {
            Console.WriteLine(outputText);
        }

        return pack.Status switch
        {
            "success" => 0,
            "success_with_errors" => 0,
            "partial" => 2,
            "error" => 3,
            _ => 0
        };
    }
}
