using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using XRay.Cli.Commands;
using XRay.Core;
using XRay.Core.Configuration;

// Enable UTF-8 output on Windows console
Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

// JSON serialization options
var jsonOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
};

// Parse arguments (this also loads configuration)
var parsedArgs = ParsedArgs.Parse(args);

if (parsedArgs.ShowHelp || args.Length == 0)
{
    ShowHelp();
    return 0;
}

if (parsedArgs.ShowVersion)
{
    ShowVersion();
    return 0;
}

// Configure DI container with loaded config
var services = new ServiceCollection();
services.AddXRay(parsedArgs.Config);
services.AddSingleton(jsonOptions);
var serviceProvider = services.BuildServiceProvider();

// Route to appropriate command
ICommand command = parsedArgs.Command switch
{
    "watch" => new WatchCommand(serviceProvider),
    "diff" => new DiffCommand(serviceProvider),
    "validate" => new ValidateCommand(serviceProvider),
    _ => ResolveDefaultCommand(parsedArgs, serviceProvider)
};

return await command.ExecuteAsync(parsedArgs, jsonOptions);

// ===== HELPER FUNCTIONS =====

static ICommand ResolveDefaultCommand(ParsedArgs args, IServiceProvider serviceProvider)
{
    // If no path specified, show help
    if (string.IsNullOrEmpty(args.FilePath))
    {
        return new HelpCommand();
    }

    var targetPath = Path.GetFullPath(args.FilePath);

    // Check if it's a directory (scan mode) or file (inspect mode)
    if (Directory.Exists(targetPath) || args.Scan)
    {
        return new ScanCommand(serviceProvider);
    }
    
    return new InspectCommand(serviceProvider);
}

static void ShowVersion()
{
    var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    Console.WriteLine($"XRay v{version}");
    Console.WriteLine("Universal File Reader CLI");
    Console.WriteLine("https://github.com/chrissc6/XRay");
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
    Console.WriteLine("  -c, --config <path> Path to configuration file");
    Console.WriteLine("  -h, --help          Show help");
    Console.WriteLine("  -v, --version       Show version");
    Console.WriteLine();
    Console.WriteLine("Configuration:");
    Console.WriteLine("  XRay auto-loads config from xray.config.json, .xrayrc, or .xrayrc.json");
    Console.WriteLine("  Searches: current dir -> parent dirs -> home dir -> ~/.config/xray/");
    Console.WriteLine("  CLI arguments override config file settings.");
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

/// <summary>
/// Simple command that shows help text
/// </summary>
file class HelpCommand : ICommand
{
    public Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions)
    {
        Console.Error.WriteLine("Error: No file or folder specified");
        Console.Error.WriteLine("Use 'xray --help' for usage information.");
        return Task.FromResult(1);
    }
}
