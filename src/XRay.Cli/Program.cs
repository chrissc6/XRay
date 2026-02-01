using System.Text.Json;
using System.Text.Json.Serialization;
using Spectre.Console;
using XRay.Core;
using XRay.Core.Comparison;
using XRay.Core.Export;
using XRay.Core.Models;
using XRay.Core.Validation;

// JSON serialization options
var jsonOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
};

// Parse arguments
var parsedArgs = ParseArgs(args);

if (parsedArgs.ShowHelp || args.Length == 0)
{
    ShowHelp();
    return 0;
}

if (parsedArgs.ShowVersion)
{
    Console.WriteLine("XRay v1.0.0");
    Console.WriteLine("Universal File Reader CLI");
    Console.WriteLine("https://github.com/your-org/xray");
    return 0;
}

// Handle watch command
if (parsedArgs.Command == "watch")
{
    return await RunWatchAsync(parsedArgs, jsonOptions);
}

// Handle diff command
if (parsedArgs.Command == "diff")
{
    return await RunDiffAsync(parsedArgs, jsonOptions);
}

// Handle validate command
if (parsedArgs.Command == "validate")
{
    return await RunValidateAsync(parsedArgs, jsonOptions);
}

if (string.IsNullOrEmpty(parsedArgs.FilePath))
{
    Console.Error.WriteLine("Error: No file or folder specified");
    ShowHelp();
    return 1;
}

// Parse extraction mode
var extractionMode = parsedArgs.Mode.ToLowerInvariant() switch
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
    MaxBytes = parsedArgs.MaxBytes,
    TimeoutMs = parsedArgs.TimeoutMs,
    MaxTableRows = parsedArgs.MaxTableRows
};

// Resolve path
var targetPath = Path.GetFullPath(parsedArgs.FilePath);

// Check if it's a directory (scan mode) or file (inspect mode)
if (Directory.Exists(targetPath) || parsedArgs.Scan)
{
    // SCAN MODE - process folder
    return await RunScanAsync(targetPath, parsedArgs, options, jsonOptions);
}
else if (File.Exists(targetPath))
{
    // INSPECT MODE - process single file
    return await RunInspectAsync(targetPath, parsedArgs, options, jsonOptions);
}
else
{
    Console.Error.WriteLine($"Error: Path not found: {targetPath}");
    return 1;
}

// ===== INSPECT MODE =====
async Task<int> RunInspectAsync(string filePath, ParsedArgs args, ExtractionOptions opts, JsonSerializerOptions jsonOpts)
{
    if (!args.Quiet)
    {
        Console.Error.WriteLine($"Inspecting: {filePath}");
    }

    var inspector = new FileInspector(enableOcr: args.EnableOcr);
    var pack = await inspector.InspectAsync(filePath, opts);

    // Format output
    var outputText = args.Output.ToLowerInvariant() switch
    {
        "json" => FormatJson(pack, args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
        "md" => FormatMarkdown(pack),
        "qa" => AgentExporter.ToQaContext(pack),
        "rag" => JsonSerializer.Serialize(AgentExporter.ToAgentDocument(pack), args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
        "jsonl" => AgentExporter.ToJsonLines(new[] { pack }),
        _ => FormatText(pack, args.Quiet)
    };

    // Write output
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

    return pack.Status switch
    {
        "success" => 0,
        "success_with_errors" => 0,
        "partial" => 2,
        "error" => 3,
        _ => 0
    };
}

// ===== SCAN MODE =====
async Task<int> RunScanAsync(string folderPath, ParsedArgs args, ExtractionOptions opts, JsonSerializerOptions jsonOpts)
{
    if (!Directory.Exists(folderPath))
    {
        Console.Error.WriteLine($"Error: Folder not found: {folderPath}");
        return 1;
    }

    if (!args.Quiet)
    {
        Console.Error.WriteLine($"Scanning: {folderPath}");
    }

    // Build search pattern
    var searchOption = args.Recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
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

    if (!args.Quiet)
    {
        Console.Error.WriteLine($"Found {files.Length} file(s) to process");
    }

    var inspector = new FileInspector(enableOcr: args.EnableOcr);
    var results = new List<EvidencePack>();
    var errorCount = 0;

    // Process files with progress
    foreach (var file in files)
    {
        try
        {
            if (!args.Quiet)
            {
                Console.Error.WriteLine($"  Processing: {Path.GetFileName(file)}");
            }

            var pack = await inspector.InspectAsync(file, opts);
            results.Add(pack);

            if (pack.Status == "error")
                errorCount++;
        }
        catch (Exception ex)
        {
            errorCount++;
            if (!args.Quiet)
            {
                Console.Error.WriteLine($"  Error: {ex.Message}");
            }
        }
    }

    // Output results
    var outputText = args.Output.ToLowerInvariant() switch
    {
        "json" => FormatScanJson(results, folderPath, args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
        "md" => FormatScanMarkdown(results, folderPath),
        "qa" => AgentExporter.ToQaContext(results),
        "jsonl" => AgentExporter.ToJsonLines(results),
        "rag" => JsonSerializer.Serialize(results.Select(AgentExporter.ToAgentDocument), args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
        _ => FormatScanText(results, folderPath)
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

    if (!args.Quiet)
    {
        Console.Error.WriteLine($"Scan complete: {results.Count} files, {errorCount} errors");
    }

    return errorCount > 0 ? 2 : 0;
}

// ===== DIFF MODE =====
async Task<int> RunDiffAsync(ParsedArgs args, JsonSerializerOptions jsonOpts)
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

    if (!args.Quiet)
    {
        Console.Error.WriteLine($"Comparing: {Path.GetFileName(file1)} vs {Path.GetFileName(file2)}");
    }

    var differ = new FileDiffer();
    var extractionMode = args.Mode.ToLowerInvariant() switch
    {
        "full" => ExtractionMode.Full,
        "metadata" => ExtractionMode.Metadata,
        "text" => ExtractionMode.Text,
        _ => ExtractionMode.Full // Default to full for diff
    };

    var options = new ExtractionOptions { Mode = extractionMode };
    var report = await differ.DiffFilesAsync(file1, file2, options);

    // Format output
    var outputText = args.Output.ToLowerInvariant() switch
    {
        "json" => JsonSerializer.Serialize(report, args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
        "md" => FormatDiffMarkdown(report),
        _ => FormatDiffText(report)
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

    return report.Identical ? 0 : 1;
}

// ===== VALIDATE MODE =====
async Task<int> RunValidateAsync(ParsedArgs args, JsonSerializerOptions jsonOpts)
{
    if (string.IsNullOrEmpty(args.FilePath))
    {
        Console.Error.WriteLine("Error: validate command requires a file");
        Console.Error.WriteLine("Usage: xray validate <file> --rules <ruleset> [options]");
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
    var extractionMode = args.Mode.ToLowerInvariant() switch
    {
        "full" => ExtractionMode.Full,
        "metadata" => ExtractionMode.Metadata,
        "text" => ExtractionMode.Text,
        _ => ExtractionMode.Full // Default to full for validation
    };

    var options = new ExtractionOptions { Mode = extractionMode };
    var report = await validator.ValidateFileAsync(filePath, ruleSet, options);

    // Format output
    var outputText = args.Output.ToLowerInvariant() switch
    {
        "json" => JsonSerializer.Serialize(report, args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
        "md" => FormatValidationMarkdown(report),
        _ => FormatValidationText(report)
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

// ===== WATCH MODE =====
async Task<int> RunWatchAsync(ParsedArgs args, JsonSerializerOptions jsonOpts)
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
    
    Console.WriteLine($"[bold blue]XRay Watcher[/]");
    Console.WriteLine($"Watching: {folderPath}");
    Console.WriteLine($"Pattern: {includePattern}");
    Console.WriteLine($"Output: {args.Output}");
    Console.WriteLine($"Press Ctrl+C to stop...");
    Console.WriteLine();

    var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (s, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
        Console.WriteLine("\nStopping watcher...");
    };

    var inspector = new FileInspector();
    var options = new ExtractionOptions
    {
        Mode = args.Mode.ToLowerInvariant() switch
        {
            "full" => ExtractionMode.Full,
            "metadata" => ExtractionMode.Metadata,
            "text" => ExtractionMode.Text,
            _ => ExtractionMode.Summary
        },
        MaxBytes = args.MaxBytes,
        TimeoutMs = args.TimeoutMs,
        MaxTableRows = args.MaxTableRows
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
        IncludeSubdirectories = args.Recursive,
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
            Console.WriteLine($"[{timestamp}] Processing: {Path.GetFileName(filePath)}");

            var pack = await inspector.InspectAsync(filePath, options, cts.Token);

            if (!string.IsNullOrEmpty(args.OutFile))
            {
                // Write to output directory
                var outputFileName = Path.GetFileNameWithoutExtension(filePath) + ".json";
                var outputPath = Path.Combine(outputDir, outputFileName);
                var json = JsonSerializer.Serialize(pack, new JsonSerializerOptions(jsonOpts) { WriteIndented = true });
                await File.WriteAllTextAsync(outputPath, json);
                Console.WriteLine($"  → Saved: {outputFileName} ({pack.Status})");
            }
            else
            {
                // Print to console
                var output = args.Output.ToLowerInvariant() switch
                {
                    "json" => JsonSerializer.Serialize(pack, args.Pretty ? new JsonSerializerOptions(jsonOpts) { WriteIndented = true } : jsonOpts),
                    "md" => FormatMarkdown(pack),
                    _ => $"  → {pack.File.DetectedType} | {pack.File.SizeBytes:N0} bytes | {pack.Status}"
                };
                Console.WriteLine(output);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"  ✗ Error: {ex.Message}");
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

    Console.WriteLine("Watcher stopped.");
    return 0;
}

// ===== ARGUMENT PARSING =====

static ParsedArgs ParseArgs(string[] args)
{
    var parsed = new ParsedArgs();
    var positionalArgs = new List<string>();

    for (int i = 0; i < args.Length; i++)
    {
        var arg = args[i];

        switch (arg)
        {
            case "-h" or "--help":
                parsed.ShowHelp = true;
                break;
            case "-v" or "--version":
                parsed.ShowVersion = true;
                break;
            case "-o" or "--output":
                if (i + 1 < args.Length) parsed.Output = args[++i];
                break;
            case "-m" or "--mode":
                if (i + 1 < args.Length) parsed.Mode = args[++i];
                break;
            case "--pretty":
                parsed.Pretty = true;
                break;
            case "-q" or "--quiet":
                parsed.Quiet = true;
                break;
            case "--out":
                if (i + 1 < args.Length) parsed.OutFile = args[++i];
                break;
            case "--max-bytes":
                if (i + 1 < args.Length && long.TryParse(args[++i], out var maxBytes))
                    parsed.MaxBytes = maxBytes;
                break;
            case "--timeout-ms":
                if (i + 1 < args.Length && int.TryParse(args[++i], out var timeout))
                    parsed.TimeoutMs = timeout;
                break;
            case "--max-table-rows":
                if (i + 1 < args.Length && int.TryParse(args[++i], out var maxRows))
                    parsed.MaxTableRows = maxRows;
                break;
            // Commands
            case "diff":
                parsed.Command = "diff";
                break;
            case "validate":
                parsed.Command = "validate";
                break;
            case "watch":
                parsed.Command = "watch";
                break;
            case "scan" or "--scan":
                parsed.Scan = true;
                break;
            // Validation options
            case "--rules":
                if (i + 1 < args.Length) parsed.RulesFile = args[++i];
                break;
            case "--ruleset":
                if (i + 1 < args.Length) parsed.RuleSetName = args[++i];
                break;
            // Scan mode options
            case "-r" or "--recursive":
                parsed.Recursive = true;
                break;
            case "--no-recursive":
                parsed.Recursive = false;
                break;
            case "-i" or "--include":
                if (i + 1 < args.Length) parsed.Include = args[++i];
                break;
            case "-e" or "--exclude":
                if (i + 1 < args.Length) parsed.Exclude = args[++i];
                break;
            // OCR / Agent options
            case "--ocr":
                parsed.EnableOcr = true;
                break;
            default:
                // Collect positional arguments (for commands like diff that need 2 files)
                if (!arg.StartsWith("-"))
                {
                    positionalArgs.Add(arg);
                }
                break;
        }
    }

    // Assign positional args to file paths
    if (positionalArgs.Count >= 1)
        parsed.FilePath = positionalArgs[0];
    if (positionalArgs.Count >= 2)
        parsed.File2Path = positionalArgs[1];

    return parsed;
}

static void ShowHelp()
{
    Console.WriteLine("XRay - Universal File Reader CLI");
    Console.WriteLine();
    Console.WriteLine("Usage:");
    Console.WriteLine("  xray <file> [options]              Inspect a single file");
    Console.WriteLine("  xray <folder> [options]            Scan a folder (auto-detected)");
    Console.WriteLine("  xray scan <folder> [options]       Explicitly scan a folder");
    Console.WriteLine("  xray watch <folder> [options]      Watch folder for new/changed files");
    Console.WriteLine("  xray diff <file1> <file2> [opts]   Compare two files");
    Console.WriteLine("  xray validate <file> [options]     Validate against rules");
    Console.WriteLine();
    Console.WriteLine("Arguments:");
    Console.WriteLine("  <file>              Path to the file to inspect");
    Console.WriteLine("  <folder>            Path to the folder to scan");
    Console.WriteLine();
    Console.WriteLine("Options:");
    Console.WriteLine("  -o, --output <fmt>  Output format: json, md, text, qa, rag, jsonl");
    Console.WriteLine("  -m, --mode <mode>   Extraction mode: summary, full, metadata, text, tables, forensic");
    Console.WriteLine("  --pretty            Pretty-print JSON output");
    Console.WriteLine("  -q, --quiet         Suppress non-critical output");
    Console.WriteLine("  --out <path>        Write output to file/folder");
    Console.WriteLine("  --ocr               Enable OCR for image text extraction (requires Tesseract)");
    Console.WriteLine("  --max-bytes <n>     Maximum bytes to read (default: 104857600)");
    Console.WriteLine("  --timeout-ms <n>    Timeout per extractor (default: 30000)");
    Console.WriteLine("  --max-table-rows <n> Maximum rows per table (default: 1000)");
    Console.WriteLine("  -h, --help          Show help");
    Console.WriteLine("  -v, --version       Show version");
    Console.WriteLine();
    Console.WriteLine("Output Formats:");
    Console.WriteLine("  text                Human-readable table (default)");
    Console.WriteLine("  json                Full Evidence Pack as JSON");
    Console.WriteLine("  md                  Markdown report");
    Console.WriteLine("  qa                  Agent/Q&A context format (plain text)");
    Console.WriteLine("  rag                 RAG-optimized JSON with chunks for embedding");
    Console.WriteLine("  jsonl               JSON Lines format for batch processing");
    Console.WriteLine();
    Console.WriteLine("Scan/Watch Options:");
    Console.WriteLine("  -r, --recursive     Scan subdirectories (default: true)");
    Console.WriteLine("  --no-recursive      Only scan top-level directory");
    Console.WriteLine("  -i, --include <pat> Include pattern (e.g., *.pdf, *.xlsx)");
    Console.WriteLine("  -e, --exclude <pat> Exclude patterns, comma-separated (e.g., node_modules,bin)");
    Console.WriteLine();
    Console.WriteLine("Validate Options:");
    Console.WriteLine("  --rules <path>      Path to JSON rules file");
    Console.WriteLine("  --ruleset <name>    Built-in ruleset: basic, excel, document");
    Console.WriteLine();
    Console.WriteLine("Examples:");
    Console.WriteLine("  xray report.xlsx                       # Inspect Excel file");
    Console.WriteLine("  xray report.pdf -o json                # Output as JSON");
    Console.WriteLine("  xray mystery.bin -m forensic           # Forensic analysis");
    Console.WriteLine("  xray ./docs -o md                      # Scan folder, output Markdown");
    Console.WriteLine("  xray scan ./data -i *.csv -o json      # Scan for CSV files");
    Console.WriteLine("  xray watch ./inbox --out ./processed   # Watch folder, save JSON results");
    Console.WriteLine("  xray diff old.xlsx new.xlsx -o json    # Compare two files");
    Console.WriteLine("  xray validate data.xlsx --ruleset excel  # Validate with built-in rules");
    Console.WriteLine("  xray image.png --ocr -o qa             # OCR image, output for Q&A");
    Console.WriteLine("  xray ./docs -o rag --out context.json  # Export for RAG pipeline");
}

// ===== OUTPUT FORMATTERS =====

static string FormatJson(EvidencePack pack, JsonSerializerOptions options)
{
    return JsonSerializer.Serialize(pack, options);
}

static string FormatMarkdown(EvidencePack pack)
{
    var sb = new System.Text.StringBuilder();

    sb.AppendLine($"# XRay Report: {pack.File.FileName}");
    sb.AppendLine();
    sb.AppendLine("## File Information");
    sb.AppendLine($"- **Path:** `{pack.File.Path}`");
    sb.AppendLine($"- **Size:** {pack.File.SizeBytes:N0} bytes");
    sb.AppendLine($"- **Type:** {pack.File.DetectedType}");
    sb.AppendLine($"- **SHA-256:** `{pack.File.Sha256}`");
    sb.AppendLine($"- **Created:** {pack.File.Created}");
    sb.AppendLine($"- **Modified:** {pack.File.Modified}");
    sb.AppendLine();

    if (pack.Metadata.Any())
    {
        sb.AppendLine("## Metadata");
        foreach (var kv in pack.Metadata)
        {
            sb.AppendLine($"- **{kv.Key}:** {kv.Value}");
        }
        sb.AppendLine();
    }

    if (pack.Content.Tables.Any())
    {
        sb.AppendLine("## Tables");
        foreach (var table in pack.Content.Tables)
        {
            sb.AppendLine($"### {table.Name}");
            sb.AppendLine($"Rows: {table.RowCount}, Columns: {table.ColumnCount}");
            sb.AppendLine();

            if (table.Headers.Any())
            {
                sb.AppendLine("| " + string.Join(" | ", table.Headers) + " |");
                sb.AppendLine("| " + string.Join(" | ", table.Headers.Select(_ => "---")) + " |");

                foreach (var row in table.Rows.Take(10))
                {
                    sb.AppendLine("| " + string.Join(" | ", row.Select(v => v?.ToString() ?? "")) + " |");
                }

                if (table.Rows.Count > 10)
                {
                    sb.AppendLine($"*... and {table.Rows.Count - 10} more rows*");
                }
            }
            sb.AppendLine();
        }
    }

    if (pack.Content.TextChunks.Any())
    {
        sb.AppendLine("## Text Content");
        sb.AppendLine("```");
        foreach (var chunk in pack.Content.TextChunks.Take(20))
        {
            var loc = chunk.Location != null
                ? $"[{chunk.Location.Page?.ToString() ?? chunk.Location.LineNumber?.ToString() ?? ""}] "
                : "";
            sb.AppendLine($"{loc}{chunk.Text}");
        }
        if (pack.Content.TextChunks.Count > 20)
        {
            sb.AppendLine($"... and {pack.Content.TextChunks.Count - 20} more chunks");
        }
        sb.AppendLine("```");
        sb.AppendLine();
    }

    if (pack.Content.Images.Any())
    {
        sb.AppendLine("## Images");
        foreach (var img in pack.Content.Images)
        {
            sb.AppendLine($"- **{img.Name}**: {img.Width}x{img.Height} ({img.Format})");
        }
        sb.AppendLine();
    }

    if (pack.Warnings.Any())
    {
        sb.AppendLine("## Warnings");
        foreach (var w in pack.Warnings)
        {
            sb.AppendLine($"- ⚠️ {w}");
        }
        sb.AppendLine();
    }

    if (pack.Errors.Any())
    {
        sb.AppendLine("## Errors");
        foreach (var e in pack.Errors)
        {
            sb.AppendLine($"- ❌ {e}");
        }
        sb.AppendLine();
    }

    sb.AppendLine("---");
    sb.AppendLine($"*Generated by XRay in {pack.Telemetry.TimingMs}ms using: {string.Join(", ", pack.Telemetry.ExtractorsUsed)}*");

    return sb.ToString();
}

static string FormatText(EvidencePack pack, bool quiet)
{
    var table = new Table();
    table.Border(TableBorder.Rounded);
    table.AddColumn("Property");
    table.AddColumn("Value");

    table.AddRow("File", pack.File.FileName);
    table.AddRow("Path", pack.File.Path);
    table.AddRow("Size", $"{pack.File.SizeBytes:N0} bytes");
    table.AddRow("Type", pack.File.DetectedType);
    table.AddRow("SHA-256", pack.File.Sha256.Length > 16 ? pack.File.Sha256[..16] + "..." : pack.File.Sha256);
    table.AddRow("Status", pack.Status);

    if (pack.Content.Tables.Any())
    {
        table.AddRow("Tables", string.Join(", ", pack.Content.Tables.Select(t => $"{t.Name} ({t.RowCount} rows)")));
    }

    if (pack.Content.TextChunks.Any())
    {
        table.AddRow("Text Chunks", pack.Content.TextChunks.Count.ToString());
    }

    if (pack.Content.Images.Any())
    {
        table.AddRow("Images", pack.Content.Images.Count.ToString());
    }

    table.AddRow("Time", $"{pack.Telemetry.TimingMs}ms");
    table.AddRow("Extractors", string.Join(", ", pack.Telemetry.ExtractorsUsed));

    var writer = new StringWriter();
    var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });
    console.Write(table);

    var output = writer.ToString();

    // Add warnings and errors
    if (pack.Warnings.Any())
    {
        output += "\n\nWarnings:\n" + string.Join("\n", pack.Warnings.Select(w => $"  ⚠️ {w}"));
    }

    if (pack.Errors.Any())
    {
        output += "\n\nErrors:\n" + string.Join("\n", pack.Errors.Select(e => $"  ❌ {e}"));
    }

    return output;
}

// ===== SCAN FORMATTERS =====

static string FormatScanJson(List<EvidencePack> packs, string folderPath, JsonSerializerOptions options)
{
    var scanResult = new
    {
        scan = new
        {
            folder = folderPath,
            timestamp = DateTime.UtcNow,
            fileCount = packs.Count,
            successCount = packs.Count(p => p.Status == "success"),
            errorCount = packs.Count(p => p.Status == "error")
        },
        files = packs
    };
    return JsonSerializer.Serialize(scanResult, options);
}

static string FormatScanMarkdown(List<EvidencePack> packs, string folderPath)
{
    var sb = new System.Text.StringBuilder();
    
    sb.AppendLine($"# XRay Scan Report");
    sb.AppendLine();
    sb.AppendLine($"**Folder:** `{folderPath}`");
    sb.AppendLine($"**Scanned:** {DateTime.Now}");
    sb.AppendLine($"**Total Files:** {packs.Count}");
    sb.AppendLine();
    
    sb.AppendLine("## Summary");
    sb.AppendLine();
    sb.AppendLine("| Metric | Count |");
    sb.AppendLine("|--------|-------|");
    sb.AppendLine($"| Success | {packs.Count(p => p.Status == "success")} |");
    sb.AppendLine($"| Partial | {packs.Count(p => p.Status == "partial")} |");
    sb.AppendLine($"| Errors | {packs.Count(p => p.Status == "error")} |");
    sb.AppendLine();
    
    // File type breakdown
    var typeGroups = packs.GroupBy(p => p.File.DetectedType).OrderByDescending(g => g.Count());
    sb.AppendLine("## File Types");
    sb.AppendLine();
    sb.AppendLine("| Type | Count |");
    sb.AppendLine("|------|-------|");
    foreach (var group in typeGroups)
    {
        sb.AppendLine($"| {group.Key} | {group.Count()} |");
    }
    sb.AppendLine();
    
    // Files table
    sb.AppendLine("## Files");
    sb.AppendLine();
    sb.AppendLine("| File | Type | Size | Status |");
    sb.AppendLine("|------|------|------|--------|");
    foreach (var pack in packs)
    {
        var statusIcon = pack.Status switch
        {
            "success" => "✅",
            "partial" => "⚠️",
            "error" => "❌",
            _ => "❓"
        };
        sb.AppendLine($"| {pack.File.FileName} | {pack.File.DetectedType} | {FormatBytes(pack.File.SizeBytes)} | {statusIcon} |");
    }
    sb.AppendLine();
    
    // Errors section
    var filesWithErrors = packs.Where(p => p.Errors.Any()).ToList();
    if (filesWithErrors.Any())
    {
        sb.AppendLine("## Errors");
        sb.AppendLine();
        foreach (var pack in filesWithErrors)
        {
            sb.AppendLine($"### {pack.File.FileName}");
            foreach (var error in pack.Errors)
            {
                sb.AppendLine($"- ❌ {error}");
            }
            sb.AppendLine();
        }
    }
    
    return sb.ToString();
}

static string FormatScanText(List<EvidencePack> packs, string folderPath)
{
    var table = new Table();
    table.Border(TableBorder.Rounded);
    table.Title($"Scan: {folderPath}");
    table.AddColumn("File");
    table.AddColumn("Type");
    table.AddColumn("Size");
    table.AddColumn("Status");

    foreach (var pack in packs)
    {
        var statusIcon = pack.Status switch
        {
            "success" => "[green]✓[/]",
            "partial" => "[yellow]⚠[/]",
            "error" => "[red]✗[/]",
            _ => "[grey]?[/]"
        };
        
        table.AddRow(
            pack.File.FileName,
            pack.File.DetectedType,
            FormatBytes(pack.File.SizeBytes),
            statusIcon
        );
    }

    var writer = new StringWriter();
    var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });
    console.Write(table);

    var summary = $"\nTotal: {packs.Count} files | Success: {packs.Count(p => p.Status == "success")} | Errors: {packs.Count(p => p.Status == "error")}";
    
    return writer.ToString() + summary;
}

static string FormatBytes(long bytes)
{
    if (bytes < 1024) return $"{bytes} B";
    if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
    if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
    return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
}

// ===== DIFF FORMATTERS =====

static string FormatDiffText(DiffReport report)
{
    var table = new Table();
    table.Border(TableBorder.Rounded);
    table.Title("File Comparison");
    table.AddColumn("Property");
    table.AddColumn("File 1");
    table.AddColumn("File 2");

    table.AddRow("Name", report.File1.FileName, report.File2.FileName);
    table.AddRow("Size", FormatBytes(report.File1.Size), FormatBytes(report.File2.Size));
    table.AddRow("Type", report.File1.Type, report.File2.Type);
    table.AddRow("Hash", report.File1.Hash[..16] + "...", report.File2.Hash[..16] + "...");

    var writer = new StringWriter();
    var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });
    console.Write(table);

    var output = writer.ToString();
    output += $"\n\nResult: {(report.Identical ? "[green]IDENTICAL[/]" : "[yellow]DIFFERENT[/]")}";
    output += $"\nSummary: {report.Summary}";

    if (report.TextDiff.HasChanges)
    {
        output += $"\n\nText Changes: +{report.TextDiff.LinesAdded} / -{report.TextDiff.LinesRemoved} lines";
    }

    return output;
}

static string FormatDiffMarkdown(DiffReport report)
{
    var sb = new System.Text.StringBuilder();

    sb.AppendLine("# XRay Diff Report");
    sb.AppendLine();
    sb.AppendLine($"**Generated:** {report.GeneratedAt}");
    sb.AppendLine($"**Result:** {(report.Identical ? "✅ IDENTICAL" : "⚠️ DIFFERENT")}");
    sb.AppendLine();

    sb.AppendLine("## Files Compared");
    sb.AppendLine();
    sb.AppendLine("| Property | File 1 | File 2 |");
    sb.AppendLine("|----------|--------|--------|");
    sb.AppendLine($"| Name | {report.File1.FileName} | {report.File2.FileName} |");
    sb.AppendLine($"| Size | {FormatBytes(report.File1.Size)} | {FormatBytes(report.File2.Size)} |");
    sb.AppendLine($"| Type | {report.File1.Type} | {report.File2.Type} |");
    sb.AppendLine($"| Hash | `{report.File1.Hash[..16]}...` | `{report.File2.Hash[..16]}...` |");
    sb.AppendLine();

    sb.AppendLine("## Summary");
    sb.AppendLine();
    sb.AppendLine(report.Summary);
    sb.AppendLine();

    if (report.MetadataDiff.Changed.Any() || report.MetadataDiff.Added.Any() || report.MetadataDiff.Removed.Any())
    {
        sb.AppendLine("## Metadata Changes");
        sb.AppendLine();
        foreach (var change in report.MetadataDiff.Added)
            sb.AppendLine($"- ➕ **{change.Key}**: {change.NewValue}");
        foreach (var change in report.MetadataDiff.Removed)
            sb.AppendLine($"- ➖ **{change.Key}**: {change.OldValue}");
        foreach (var change in report.MetadataDiff.Changed)
            sb.AppendLine($"- 🔄 **{change.Key}**: {change.OldValue} → {change.NewValue}");
        sb.AppendLine();
    }

    if (report.TextDiff.HasChanges)
    {
        sb.AppendLine("## Text Changes");
        sb.AppendLine();
        sb.AppendLine($"- Lines added: **{report.TextDiff.LinesAdded}**");
        sb.AppendLine($"- Lines removed: **{report.TextDiff.LinesRemoved}**");
        sb.AppendLine();

        if (report.TextDiff.ChangePreview.Any())
        {
            sb.AppendLine("### Preview");
            sb.AppendLine("```diff");
            foreach (var line in report.TextDiff.ChangePreview.Take(20))
            {
                var prefix = line.Type switch
                {
                    "Inserted" => "+ ",
                    "Deleted" => "- ",
                    _ => "  "
                };
                sb.AppendLine($"{prefix}{line.Text}");
            }
            sb.AppendLine("```");
        }
    }

    return sb.ToString();
}

// ===== VALIDATION FORMATTERS =====

static string FormatValidationText(ValidationReport report)
{
    var table = new Table();
    table.Border(TableBorder.Rounded);
    table.Title($"Validation: {report.FileName}");
    table.AddColumn("Rule");
    table.AddColumn("Severity");
    table.AddColumn("Result");

    foreach (var result in report.Results)
    {
        var statusIcon = result.Passed 
            ? "[green]✓ PASS[/]" 
            : result.Severity == "error" ? "[red]✗ FAIL[/]" : "[yellow]⚠ WARN[/]";
        
        var severityColor = result.Severity switch
        {
            "error" => "[red]",
            "warning" => "[yellow]",
            _ => "[grey]"
        };
        
        table.AddRow(
            result.RuleName,
            $"{severityColor}{result.Severity}[/]",
            statusIcon
        );
    }

    var writer = new StringWriter();
    var console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });
    console.Write(table);

    var output = writer.ToString();
    output += $"\n\nResult: {(report.OverallPassed ? "[green]PASSED[/]" : "[red]FAILED[/]")}";
    output += $"\nSummary: {report.Summary}";

    return output;
}

static string FormatValidationMarkdown(ValidationReport report)
{
    var sb = new System.Text.StringBuilder();

    sb.AppendLine("# XRay Validation Report");
    sb.AppendLine();
    sb.AppendLine($"**File:** `{report.FilePath}`");
    sb.AppendLine($"**Ruleset:** {report.RuleSetName}");
    sb.AppendLine($"**Validated:** {report.ValidatedAt}");
    sb.AppendLine($"**Result:** {(report.OverallPassed ? "✅ PASSED" : "❌ FAILED")}");
    sb.AppendLine();

    sb.AppendLine("## Summary");
    sb.AppendLine();
    sb.AppendLine($"- Passed: **{report.PassedCount}**");
    sb.AppendLine($"- Failed: **{report.FailedCount}**");
    sb.AppendLine($"- Warnings: **{report.WarningCount}**");
    sb.AppendLine();

    sb.AppendLine("## Rule Results");
    sb.AppendLine();
    sb.AppendLine("| Rule | Severity | Result |");
    sb.AppendLine("|------|----------|--------|");

    foreach (var result in report.Results)
    {
        var icon = result.Passed ? "✅" : result.Severity == "error" ? "❌" : "⚠️";
        sb.AppendLine($"| {result.RuleName} | {result.Severity} | {icon} |");
    }
    sb.AppendLine();

    var failures = report.Results.Where(r => !r.Passed).ToList();
    if (failures.Any())
    {
        sb.AppendLine("## Failures");
        sb.AppendLine();
        foreach (var failure in failures)
        {
            sb.AppendLine($"### {failure.RuleName}");
            sb.AppendLine($"- **Severity:** {failure.Severity}");
            sb.AppendLine($"- **Message:** {failure.Message}");
            if (!string.IsNullOrEmpty(failure.Error))
                sb.AppendLine($"- **Error:** {failure.Error}");
            sb.AppendLine();
        }
    }

    return sb.ToString();
}

// ===== TYPES =====

class ParsedArgs
{
    public string? FilePath { get; set; }
    public string? File2Path { get; set; }  // For diff command
    public string? Command { get; set; }     // diff, validate, scan, watch
    public string Output { get; set; } = "text";
    public string Mode { get; set; } = "summary";
    public bool Pretty { get; set; }
    public bool Quiet { get; set; }
    public string? OutFile { get; set; }
    public long MaxBytes { get; set; } = 100 * 1024 * 1024;
    public int TimeoutMs { get; set; } = 30000;
    public int MaxTableRows { get; set; } = 1000;
    public bool ShowHelp { get; set; }
    public bool ShowVersion { get; set; }
    
    // Scan mode properties
    public bool Scan { get; set; }
    public bool Recursive { get; set; } = true;
    public string? Include { get; set; }
    public string? Exclude { get; set; }
    
    // Validation properties
    public string? RulesFile { get; set; }
    public string? RuleSetName { get; set; }
    
    // OCR / Agent options
    public bool EnableOcr { get; set; }
}
