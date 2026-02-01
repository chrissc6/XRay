using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structure and content from CSV/TSV files (.csv, .tsv, .tab)
/// </summary>
public class CsvExtractor : IExtractor
{
    public string Name => "CsvExtractor";
    public int Priority => 17; // After log files

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".csv", ".tsv", ".tab", ".psv", ".dsv"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/csv",
        "text/tab-separated-values",
        "application/csv"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var ext = Path.GetExtension(filePath).ToLowerInvariant();
                pack.Metadata["format"] = GetFormatName(ext);

                // Detect file characteristics
                var fileInfo = new FileInfo(filePath);
                pack.Metadata["fileSizeBytes"] = fileInfo.Length;

                // Read sample to detect delimiter and structure
                var sampleSize = Math.Min(fileInfo.Length, 32768); // 32KB sample
                string sample;
                using (var fs = File.OpenRead(filePath))
                {
                    var buffer = new byte[sampleSize];
                    var read = fs.Read(buffer, 0, (int)sampleSize);
                    sample = Encoding.UTF8.GetString(buffer, 0, read);
                }

                // Detect delimiter
                var delimiter = DetectDelimiter(sample, ext);
                pack.Metadata["delimiter"] = delimiter switch
                {
                    ',' => "comma",
                    '\t' => "tab",
                    '|' => "pipe",
                    ';' => "semicolon",
                    _ => delimiter.ToString()
                };

                // Parse the file
                var lines = sample.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0)
                {
                    pack.Warnings.Add("Empty CSV file");
                    return;
                }

                // Detect if first line is header
                var hasHeader = DetectHeader(lines, delimiter);
                pack.Metadata["hasHeader"] = hasHeader;

                // Parse header
                var headerLine = lines[0];
                var headers = ParseCsvLine(headerLine, delimiter);
                pack.Metadata["columnCount"] = headers.Length;

                if (hasHeader && headers.Length <= 100)
                {
                    pack.Metadata["columns"] = headers.ToList();
                }

                // Count total rows (estimate for large files)
                int rowCount;
                if (fileInfo.Length <= options.MaxBytes)
                {
                    var content = File.ReadAllText(filePath);
                    rowCount = content.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
                    if (hasHeader) rowCount--;
                }
                else
                {
                    // Estimate based on sample
                    var avgLineLength = sample.Length / (double)lines.Length;
                    rowCount = (int)(fileInfo.Length / avgLineLength) - (hasHeader ? 1 : 0);
                    pack.Metadata["rowCountEstimated"] = true;
                }
                pack.Metadata["rowCount"] = rowCount;

                // Analyze column types
                var columnAnalysis = AnalyzeColumns(lines, delimiter, hasHeader);
                if (columnAnalysis.Count <= 50)
                {
                    pack.Metadata["columnTypes"] = columnAnalysis
                        .Select(c => $"{c.Name}: {c.InferredType}")
                        .ToList();
                }

                // Extract statistics for numeric columns
                var numericStats = columnAnalysis
                    .Where(c => c.InferredType is "integer" or "decimal")
                    .Take(10)
                    .Select(c => new
                    {
                        c.Name,
                        c.Min,
                        c.Max,
                        c.NullCount
                    })
                    .ToList();

                if (numericStats.Count > 0)
                {
                    pack.Metadata["numericColumnStats"] = numericStats;
                }

                // Extract sample data
                var sampleData = new List<string>();
                var dataLines = hasHeader ? lines.Skip(1) : lines;
                foreach (var line in dataLines.Take(5))
                {
                    var values = ParseCsvLine(line.Trim(), delimiter);
                    if (hasHeader && values.Length == headers.Length)
                    {
                        var pairs = headers.Zip(values, (h, v) => $"{h}: {(v.Length > 50 ? v[..50] + "..." : v)}");
                        sampleData.Add(string.Join(", ", pairs));
                    }
                    else
                    {
                        sampleData.Add(string.Join(", ", values.Select(v => v.Length > 50 ? v[..50] + "..." : v)));
                    }
                }

                if (sampleData.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n", sampleData),
                        Location = new ChunkLocation { Section = "sample_rows" }
                    });
                }

                // Check for potential issues
                DetectIssues(lines, delimiter, hasHeader, pack);
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"CsvExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static char DetectDelimiter(string sample, string ext)
    {
        // Use extension hint
        if (ext is ".tsv" or ".tab")
            return '\t';
        if (ext == ".psv")
            return '|';

        // Count potential delimiters in first few lines
        var lines = sample.Split('\n').Take(10).ToArray();
        var delimiters = new[] { ',', '\t', '|', ';' };
        var scores = new Dictionary<char, int>();

        foreach (var delimiter in delimiters)
        {
            var counts = lines.Select(l => CountUnquotedDelimiters(l, delimiter)).ToList();
            
            // Good delimiter should have consistent counts across lines
            if (counts.All(c => c == counts[0]) && counts[0] > 0)
            {
                scores[delimiter] = counts[0] * 100; // High score for consistency
            }
            else if (counts.Count > 0 && counts[0] > 0)
            {
                scores[delimiter] = counts[0];
            }
        }

        return scores.Count > 0 
            ? scores.OrderByDescending(s => s.Value).First().Key 
            : ',';
    }

    private static int CountUnquotedDelimiters(string line, char delimiter)
    {
        var count = 0;
        var inQuotes = false;

        foreach (var c in line)
        {
            if (c == '"')
                inQuotes = !inQuotes;
            else if (c == delimiter && !inQuotes)
                count++;
        }

        return count;
    }

    private static bool DetectHeader(string[] lines, char delimiter)
    {
        if (lines.Length < 2)
            return false;

        var firstLine = ParseCsvLine(lines[0], delimiter);
        var secondLine = ParseCsvLine(lines[1], delimiter);

        // Headers tend to be strings, data might be numeric
        var firstLineTypes = firstLine.Select(InferType).ToArray();
        var secondLineTypes = secondLine.Select(InferType).ToArray();

        // If first line is all strings and second line has numbers, likely a header
        var firstAllStrings = firstLineTypes.All(t => t == "string");
        var secondHasNumbers = secondLineTypes.Any(t => t is "integer" or "decimal");

        if (firstAllStrings && secondHasNumbers)
            return true;

        // Check if first line values look like headers (no spaces, CamelCase, snake_case, etc.)
        var headerPattern = new Regex(@"^[A-Za-z_][A-Za-z0-9_\- ]*$");
        var looksLikeHeaders = firstLine.All(v => headerPattern.IsMatch(v) && v.Length < 50);

        return looksLikeHeaders;
    }

    private static string[] ParseCsvLine(string line, char delimiter)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];

            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    // Escaped quote
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == delimiter && !inQuotes)
            {
                values.Add(current.ToString().Trim());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString().Trim());
        return values.ToArray();
    }

    private static List<ColumnInfo> AnalyzeColumns(string[] lines, char delimiter, bool hasHeader)
    {
        var columns = new List<ColumnInfo>();
        var headerLine = ParseCsvLine(lines[0], delimiter);
        var dataLines = (hasHeader ? lines.Skip(1) : lines).Take(100).ToArray();

        for (int i = 0; i < headerLine.Length; i++)
        {
            var colInfo = new ColumnInfo
            {
                Name = hasHeader ? headerLine[i] : $"Column{i + 1}",
                Index = i
            };

            var values = dataLines
                .Select(l => ParseCsvLine(l, delimiter))
                .Where(vals => vals.Length > i)
                .Select(vals => vals[i])
                .ToList();

            // Analyze values
            var types = values.Select(InferType).ToList();
            colInfo.NullCount = values.Count(v => string.IsNullOrEmpty(v));
            
            // Determine most common type
            var typeCounts = types.Where(t => t != "null")
                .GroupBy(t => t)
                .OrderByDescending(g => g.Count())
                .ToList();

            colInfo.InferredType = typeCounts.Count > 0 ? typeCounts[0].Key : "string";

            // Get numeric stats if applicable
            if (colInfo.InferredType is "integer" or "decimal")
            {
                var numericValues = values
                    .Where(v => double.TryParse(v, out _))
                    .Select(double.Parse)
                    .ToList();

                if (numericValues.Count > 0)
                {
                    colInfo.Min = numericValues.Min();
                    colInfo.Max = numericValues.Max();
                }
            }

            columns.Add(colInfo);
        }

        return columns;
    }

    private static string InferType(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "null";

        if (int.TryParse(value, out _))
            return "integer";

        if (double.TryParse(value, out _))
            return "decimal";

        if (DateTime.TryParse(value, out _))
            return "datetime";

        if (bool.TryParse(value, out _) || value.ToLower() is "yes" or "no" or "true" or "false" or "1" or "0")
            return "boolean";

        if (Regex.IsMatch(value, @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$"))
            return "email";

        if (Uri.TryCreate(value, UriKind.Absolute, out _))
            return "url";

        return "string";
    }

    private static void DetectIssues(string[] lines, char delimiter, bool hasHeader, EvidencePack pack)
    {
        var issues = new List<string>();
        var expectedColumns = CountUnquotedDelimiters(lines[0], delimiter) + 1;

        var inconsistentRows = 0;
        var emptyRows = 0;

        foreach (var line in lines.Skip(hasHeader ? 1 : 0))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                emptyRows++;
                continue;
            }

            var columnCount = CountUnquotedDelimiters(line, delimiter) + 1;
            if (columnCount != expectedColumns)
            {
                inconsistentRows++;
            }
        }

        if (inconsistentRows > 0)
        {
            issues.Add($"{inconsistentRows} rows have inconsistent column counts");
        }

        if (emptyRows > 0)
        {
            issues.Add($"{emptyRows} empty rows detected");
        }

        // Check for potential encoding issues
        if (lines.Any(l => l.Contains('\uFFFD')))
        {
            issues.Add("Possible encoding issues detected (replacement characters found)");
        }

        if (issues.Count > 0)
        {
            pack.Metadata["dataQualityIssues"] = issues;
        }
    }

    private static string GetFormatName(string ext) => ext.ToLowerInvariant() switch
    {
        ".csv" => "Comma-Separated Values (CSV)",
        ".tsv" => "Tab-Separated Values (TSV)",
        ".tab" => "Tab-Delimited File",
        ".psv" => "Pipe-Separated Values (PSV)",
        ".dsv" => "Delimiter-Separated Values (DSV)",
        _ => $"Delimited File ({ext})"
    };

    private class ColumnInfo
    {
        public string Name { get; set; } = "";
        public int Index { get; set; }
        public string InferredType { get; set; } = "string";
        public int NullCount { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
    }
}
