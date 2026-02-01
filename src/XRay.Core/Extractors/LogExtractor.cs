using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts patterns and insights from log files (.log, .logs, access logs, error logs)
/// </summary>
public class LogExtractor : IExtractor
{
    public string Name => "LogExtractor";
    public int Priority => 16; // After config files

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log", ".logs", ".out", ".err", ".trace"
    };

    private static readonly HashSet<string> SupportedPatterns = new(StringComparer.OrdinalIgnoreCase)
    {
        "access.log", "error.log", "debug.log", "app.log", "server.log",
        "application.log", "system.log", "syslog", "messages", "auth.log",
        "npm-debug.log", "yarn-error.log", "pip.log"
    };

    // Common log level patterns
    private static readonly Regex LogLevelPattern = new(
        @"\b(TRACE|DEBUG|INFO|WARN(?:ING)?|ERROR|FATAL|CRITICAL|SEVERE)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Common timestamp patterns
    private static readonly Regex[] TimestampPatterns = 
    {
        // ISO 8601: 2024-01-15T10:30:45.123Z
        new(@"\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:?\d{2})?", RegexOptions.Compiled),
        // Common log: 15/Jan/2024:10:30:45 +0000
        new(@"\d{2}/\w{3}/\d{4}:\d{2}:\d{2}:\d{2} [+-]\d{4}", RegexOptions.Compiled),
        // Simple: 2024-01-15 10:30:45
        new(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", RegexOptions.Compiled),
        // US format: 01/15/2024 10:30:45
        new(@"\d{2}/\d{2}/\d{4} \d{2}:\d{2}:\d{2}", RegexOptions.Compiled),
    };

    // Error patterns
    private static readonly Regex ExceptionPattern = new(
        @"(?:Exception|Error|Failure|Failed|Crashed|Panic|Fault)\b[:\s]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StackTracePattern = new(
        @"^\s+at\s+|^\s+in\s+.*:\d+|Traceback \(most recent|File ""[^""]+"".*line \d+",
        RegexOptions.Multiline | RegexOptions.Compiled);

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        var fileName = Path.GetFileName(filePath);

        return SupportedExtensions.Contains(ext) || 
               SupportedPatterns.Any(p => fileName.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var fileName = Path.GetFileName(filePath);
                pack.Metadata["format"] = DetermineLogType(fileName);

                // Read file with size limit
                var fileInfo = new FileInfo(filePath);
                var fileSize = fileInfo.Length;
                pack.Metadata["fileSizeBytes"] = fileSize;

                string content;
                if (fileSize > options.MaxBytes)
                {
                    // Read first and last portions for large files
                    content = ReadLargeLogFile(filePath, options.MaxBytes);
                    pack.Warnings.Add($"Large log file ({fileSize:N0} bytes). Only first and last portions analyzed.");
                }
                else
                {
                    content = File.ReadAllText(filePath);
                }

                var lines = content.Split('\n');
                pack.Metadata["lineCount"] = lines.Length;

                // Analyze log structure
                var analysis = AnalyzeLogContent(lines);
                
                pack.Metadata["logLevels"] = analysis.LogLevelCounts;
                pack.Metadata["errorCount"] = analysis.ErrorCount;
                pack.Metadata["warningCount"] = analysis.WarningCount;
                pack.Metadata["hasTimestamps"] = analysis.HasTimestamps;
                pack.Metadata["timestampFormat"] = analysis.TimestampFormat;
                pack.Metadata["hasStackTraces"] = analysis.HasStackTraces;
                pack.Metadata["uniqueLogSources"] = analysis.LogSources.Count;

                if (analysis.TimeRange.HasValue)
                {
                    pack.Metadata["timeRangeStart"] = analysis.TimeRange.Value.Start;
                    pack.Metadata["timeRangeEnd"] = analysis.TimeRange.Value.End;
                }

                // Extract errors and exceptions
                if (analysis.ErrorLines.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n", analysis.ErrorLines.Take(50)),
                        Location = new ChunkLocation { Section = "errors" }
                    });
                }

                // Extract sample log entries
                var sampleLines = lines
                    .Where(l => !string.IsNullOrWhiteSpace(l))
                    .Take(20)
                    .ToList();

                if (sampleLines.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n", sampleLines),
                        Location = new ChunkLocation { Section = "sample_entries" }
                    });
                }

                // Extract unique patterns (for alerting/monitoring)
                if (analysis.UniquePatterns.Count > 0)
                {
                    pack.Metadata["uniqueMessagePatterns"] = analysis.UniquePatterns.Take(30).ToList();
                }

                // IP addresses if present (for access logs)
                if (analysis.IpAddresses.Count > 0)
                {
                    pack.Metadata["uniqueIpAddresses"] = analysis.IpAddresses.Count;
                    pack.Metadata["topIpAddresses"] = analysis.IpAddresses
                        .OrderByDescending(kv => kv.Value)
                        .Take(10)
                        .Select(kv => $"{kv.Key} ({kv.Value})")
                        .ToList();
                }

                // HTTP status codes if present
                if (analysis.HttpStatusCodes.Count > 0)
                {
                    pack.Metadata["httpStatusCodes"] = analysis.HttpStatusCodes;
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"LogExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static string ReadLargeLogFile(string filePath, long maxBytes)
    {
        var halfSize = maxBytes / 2;
        
        using var fs = File.OpenRead(filePath);
        
        // Read first half
        var firstBuffer = new byte[halfSize];
        var firstRead = fs.Read(firstBuffer, 0, (int)halfSize);
        var firstPart = System.Text.Encoding.UTF8.GetString(firstBuffer, 0, firstRead);
        
        // Read last half
        fs.Seek(-halfSize, SeekOrigin.End);
        var lastBuffer = new byte[halfSize];
        var lastRead = fs.Read(lastBuffer, 0, (int)halfSize);
        var lastPart = System.Text.Encoding.UTF8.GetString(lastBuffer, 0, lastRead);

        return firstPart + "\n\n[... truncated ...]\n\n" + lastPart;
    }

    private static LogAnalysis AnalyzeLogContent(string[] lines)
    {
        var analysis = new LogAnalysis();

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Count log levels
            var levelMatch = LogLevelPattern.Match(line);
            if (levelMatch.Success)
            {
                var level = levelMatch.Value.ToUpperInvariant();
                // Normalize WARNING/WARN
                if (level == "WARNING") level = "WARN";
                analysis.LogLevelCounts[level] = analysis.LogLevelCounts.GetValueOrDefault(level) + 1;

                if (level is "ERROR" or "FATAL" or "CRITICAL" or "SEVERE")
                    analysis.ErrorCount++;
                else if (level == "WARN")
                    analysis.WarningCount++;
            }

            // Check for timestamps
            if (!analysis.HasTimestamps)
            {
                foreach (var pattern in TimestampPatterns)
                {
                    if (pattern.IsMatch(line))
                    {
                        analysis.HasTimestamps = true;
                        analysis.TimestampFormat = GetTimestampFormatName(pattern);
                        
                        // Try to extract time range
                        var match = pattern.Match(line);
                        if (match.Success && DateTime.TryParse(match.Value, out var dt))
                        {
                            if (!analysis.TimeRange.HasValue)
                                analysis.TimeRange = (dt.ToString("o"), dt.ToString("o"));
                            else
                                analysis.TimeRange = (analysis.TimeRange.Value.Start, dt.ToString("o"));
                        }
                        break;
                    }
                }
            }

            // Check for exceptions/errors
            if (ExceptionPattern.IsMatch(line))
            {
                analysis.ErrorLines.Add(line.Length > 500 ? line[..500] + "..." : line);
            }

            // Check for stack traces
            if (!analysis.HasStackTraces && StackTracePattern.IsMatch(line))
            {
                analysis.HasStackTraces = true;
            }

            // Extract log source/class/module
            var sourceMatch = Regex.Match(line, @"\[([a-zA-Z][\w.]+)\]|\{([a-zA-Z][\w.]+)\}|<([a-zA-Z][\w.]+)>");
            if (sourceMatch.Success)
            {
                var source = sourceMatch.Groups[1].Value + sourceMatch.Groups[2].Value + sourceMatch.Groups[3].Value;
                analysis.LogSources.Add(source);
            }

            // Extract IP addresses (for access logs)
            var ipMatch = Regex.Match(line, @"\b(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})\b");
            if (ipMatch.Success)
            {
                var ip = ipMatch.Groups[1].Value;
                analysis.IpAddresses[ip] = analysis.IpAddresses.GetValueOrDefault(ip) + 1;
            }

            // Extract HTTP status codes
            var statusMatch = Regex.Match(line, @"\b([2-5]\d{2})\b");
            if (statusMatch.Success)
            {
                var status = statusMatch.Groups[1].Value;
                analysis.HttpStatusCodes[status] = analysis.HttpStatusCodes.GetValueOrDefault(status) + 1;
            }

            // Extract message patterns (normalize numbers/IDs)
            var msgPattern = NormalizeLogMessage(line);
            if (msgPattern.Length > 10 && msgPattern.Length < 200)
            {
                analysis.UniquePatterns.Add(msgPattern);
            }
        }

        return analysis;
    }

    private static string NormalizeLogMessage(string line)
    {
        // Remove timestamps
        foreach (var pattern in TimestampPatterns)
        {
            line = pattern.Replace(line, "[TIME]");
        }

        // Normalize numbers
        line = Regex.Replace(line, @"\b\d{4,}\b", "[ID]");
        line = Regex.Replace(line, @"\b0x[0-9a-fA-F]+\b", "[HEX]");
        
        // Normalize IPs
        line = Regex.Replace(line, @"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b", "[IP]");
        
        // Normalize UUIDs/GUIDs
        line = Regex.Replace(line, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "[UUID]");
        
        // Normalize file paths
        line = Regex.Replace(line, @"[a-zA-Z]:\\[^\s]+|/[^\s]+", "[PATH]");

        return line.Trim();
    }

    private static string GetTimestampFormatName(Regex pattern)
    {
        var patternStr = pattern.ToString();
        if (patternStr.Contains("T"))
            return "ISO 8601";
        if (patternStr.Contains("/\\w{3}/"))
            return "Common Log Format";
        return "Standard";
    }

    private static string DetermineLogType(string fileName)
    {
        var lower = fileName.ToLowerInvariant();
        
        if (lower.Contains("access"))
            return "Access Log";
        if (lower.Contains("error"))
            return "Error Log";
        if (lower.Contains("debug"))
            return "Debug Log";
        if (lower.Contains("audit"))
            return "Audit Log";
        if (lower.Contains("syslog") || lower == "messages" || lower == "system.log")
            return "System Log";
        if (lower.Contains("auth"))
            return "Authentication Log";
        if (lower.Contains("npm") || lower.Contains("yarn") || lower.Contains("pip"))
            return "Package Manager Log";
        if (lower.Contains("application") || lower.Contains("app"))
            return "Application Log";

        return "Log File";
    }

    private class LogAnalysis
    {
        public Dictionary<string, int> LogLevelCounts { get; } = new();
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public bool HasTimestamps { get; set; }
        public string TimestampFormat { get; set; } = "Unknown";
        public (string Start, string End)? TimeRange { get; set; }
        public bool HasStackTraces { get; set; }
        public List<string> ErrorLines { get; } = new();
        public HashSet<string> LogSources { get; } = new();
        public HashSet<string> UniquePatterns { get; } = new();
        public Dictionary<string, int> IpAddresses { get; } = new();
        public Dictionary<string, int> HttpStatusCodes { get; } = new();
    }
}
