namespace XRay.Cli.Commands;

/// <summary>
/// Parsed command-line arguments
/// </summary>
public class ParsedArgs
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

    /// <summary>
    /// Parse command-line arguments into ParsedArgs
    /// </summary>
    public static ParsedArgs Parse(string[] args)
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
}
