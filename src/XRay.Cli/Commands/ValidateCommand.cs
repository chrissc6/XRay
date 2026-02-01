using System.Text.Json;
using XRay.Core;
using XRay.Core.Models;
using XRay.Core.Validation;

namespace XRay.Cli.Commands;

/// <summary>
/// Handles validating files against rulesets
/// </summary>
public class ValidateCommand : ICommand
{
    public async Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions)
    {
        if (string.IsNullOrEmpty(args.FilePath))
        {
            Console.Error.WriteLine("Error: validate command requires a file");
            Console.Error.WriteLine("Usage: xray validate <file> --ruleset <name> [options]");
            return 1;
        }

        var filePath = Path.GetFullPath(args.FilePath);
        if (!File.Exists(filePath))
        {
            Console.Error.WriteLine($"Error: File not found: {filePath}");
            return 1;
        }

        // Load ruleset
        ValidationRuleSet ruleSet;
        if (!string.IsNullOrEmpty(args.RulesFile))
        {
            if (!File.Exists(args.RulesFile))
            {
                Console.Error.WriteLine($"Error: Rules file not found: {args.RulesFile}");
                return 1;
            }
            ruleSet = FileValidator.LoadRuleSet(args.RulesFile);
        }
        else
        {
            // Use built-in ruleset
            var ruleSetName = args.RuleSetName ?? "basic";
            ruleSet = FileValidator.GetBuiltInRuleSet(ruleSetName);
        }

        if (!args.Quiet)
        {
            Console.Error.WriteLine($"Validating: {Path.GetFileName(filePath)} with ruleset '{ruleSet.Name}'");
        }

        var validator = new FileValidator();
        var extractionMode = (args.Mode ?? "full").ToLowerInvariant() switch
        {
            "full" => ExtractionMode.Full,
            "metadata" => ExtractionMode.Metadata,
            "text" => ExtractionMode.Text,
            _ => ExtractionMode.Full // Default to full for validation
        };

        var options = new ExtractionOptions { Mode = extractionMode };
        var report = await validator.ValidateFileAsync(filePath, ruleSet, options);

        // Format output
        var outputFormat = (args.Output ?? "text").ToLowerInvariant();
        var prettyPrint = args.Pretty ?? false;
        var outputText = outputFormat switch
        {
            "json" => JsonSerializer.Serialize(report, prettyPrint ? new JsonSerializerOptions(jsonOptions) { WriteIndented = true } : jsonOptions),
            "md" => OutputFormatter.FormatValidationMarkdown(report),
            _ => OutputFormatter.FormatValidationText(report)
        };

        if (!string.IsNullOrEmpty(args.OutFile))
        {
            await File.WriteAllTextAsync(args.OutFile, outputText);
            if (!args.Quiet)
            {
                Console.Error.WriteLine($"Output written to: {args.OutFile}");
            }
        }
        else
        {
            Console.WriteLine(outputText);
        }

        return report.OverallPassed ? 0 : 1;
    }
}
