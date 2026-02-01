using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Validation;

/// <summary>
/// Validates Evidence Packs against a set of rules
/// </summary>
public class FileValidator
{
    private readonly FileInspector _inspector;

    public FileValidator()
    {
        _inspector = new FileInspector();
    }
    
    /// <summary>
    /// Helper to convert JsonElement or other values to int
    /// </summary>
    private static int GetIntParam(object? value)
    {
        if (value == null) return 0;
        if (value is JsonElement je)
        {
            return je.ValueKind == JsonValueKind.Number ? je.GetInt32() : 0;
        }
        return Convert.ToInt32(value);
    }
    
    /// <summary>
    /// Helper to convert JsonElement or other values to long
    /// </summary>
    private static long GetLongParam(object? value)
    {
        if (value == null) return 0;
        if (value is JsonElement je)
        {
            return je.ValueKind == JsonValueKind.Number ? je.GetInt64() : 0;
        }
        return Convert.ToInt64(value);
    }
    
    /// <summary>
    /// Helper to convert JsonElement or other values to string
    /// </summary>
    private static string GetStringParam(object? value)
    {
        if (value == null) return "";
        if (value is JsonElement je)
        {
            return je.GetString() ?? "";
        }
        return value.ToString() ?? "";
    }

    /// <summary>
    /// Validate a file against a ruleset
    /// </summary>
    public async Task<ValidationReport> ValidateFileAsync(
        string filePath,
        ValidationRuleSet ruleSet,
        ExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new ExtractionOptions { Mode = ExtractionMode.Full };

        var pack = await _inspector.InspectAsync(filePath, options, cancellationToken);
        return ValidatePack(pack, ruleSet);
    }

    /// <summary>
    /// Validate an Evidence Pack against a ruleset
    /// </summary>
    public ValidationReport ValidatePack(EvidencePack pack, ValidationRuleSet ruleSet)
    {
        var report = new ValidationReport
        {
            FilePath = pack.File.Path,
            FileName = pack.File.FileName,
            RuleSetName = ruleSet.Name,
            ValidatedAt = DateTime.UtcNow
        };

        foreach (var rule in ruleSet.Rules)
        {
            if (!rule.Enabled) continue;

            var result = EvaluateRule(pack, rule);
            report.Results.Add(result);

            // Track pass/fail counts
            if (result.Passed)
                report.PassedCount++;
            else if (result.Severity == "error")
                report.FailedCount++;
            else
                report.WarningCount++;
        }

        report.OverallPassed = report.FailedCount == 0;
        report.Summary = GenerateSummary(report);

        return report;
    }

    /// <summary>
    /// Load a ruleset from a JSON file
    /// </summary>
    public static ValidationRuleSet LoadRuleSet(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<ValidationRuleSet>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }) ?? new ValidationRuleSet();
    }

    /// <summary>
    /// Load a ruleset from JSON string
    /// </summary>
    public static ValidationRuleSet ParseRuleSet(string json)
    {
        return JsonSerializer.Deserialize<ValidationRuleSet>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }) ?? new ValidationRuleSet();
    }

    private RuleResult EvaluateRule(EvidencePack pack, ValidationRule rule)
    {
        var result = new RuleResult
        {
            RuleId = rule.Id,
            RuleName = rule.Name,
            Description = rule.Description,
            Severity = rule.Severity
        };

        try
        {
            var passed = rule.Type switch
            {
                "file_size" => EvaluateFileSizeRule(pack, rule),
                "file_type" => EvaluateFileTypeRule(pack, rule),
                "file_extension" => EvaluateFileExtensionRule(pack, rule),
                "metadata_exists" => EvaluateMetadataExistsRule(pack, rule),
                "metadata_value" => EvaluateMetadataValueRule(pack, rule),
                "text_contains" => EvaluateTextContainsRule(pack, rule),
                "text_not_contains" => EvaluateTextNotContainsRule(pack, rule),
                "text_regex" or "text_pattern" => EvaluateTextRegexRule(pack, rule),
                "table_exists" => EvaluateTableExistsRule(pack, rule),
                "table_row_count" => EvaluateTableRowCountRule(pack, rule),
                "table_column_exists" => EvaluateTableColumnExistsRule(pack, rule),
                "has_text" => pack.Content.TextChunks.Any(),
                "has_tables" => pack.Content.Tables.Any(),
                "has_images" => pack.Content.Images.Any(),
                "no_errors" => !pack.Errors.Any(),
                "status" => EvaluateStatusRule(pack, rule),
                "custom" => EvaluateCustomRule(pack, rule),
                _ => throw new ArgumentException($"Unknown rule type: {rule.Type}")
            };

            result.Passed = passed;
            result.Message = passed 
                ? $"Rule passed: {rule.Name}" 
                : $"Rule failed: {rule.Name}. {rule.FailureMessage}";
        }
        catch (Exception ex)
        {
            result.Passed = false;
            result.Message = $"Rule evaluation error: {ex.Message}";
            result.Error = ex.Message;
        }

        return result;
    }

    private bool EvaluateFileSizeRule(EvidencePack pack, ValidationRule rule)
    {
        var size = pack.File.SizeBytes;
        
        if (rule.Params.TryGetValue("min", out var minObj) && minObj != null)
        {
            var min = GetLongParam(minObj);
            if (size < min) return false;
        }
        
        // Also support min_bytes
        if (rule.Params.TryGetValue("min_bytes", out var minBytesObj) && minBytesObj != null)
        {
            var minBytes = GetLongParam(minBytesObj);
            if (size < minBytes) return false;
        }

        if (rule.Params.TryGetValue("max", out var maxObj) && maxObj != null)
        {
            var max = GetLongParam(maxObj);
            if (size > max) return false;
        }
        
        // Also support max_bytes
        if (rule.Params.TryGetValue("max_bytes", out var maxBytesObj) && maxBytesObj != null)
        {
            var maxBytes = GetLongParam(maxBytesObj);
            if (size > maxBytes) return false;
        }

        return true;
    }

    private bool EvaluateFileTypeRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("allowed", out var allowedObj) || allowedObj == null)
            return true;

        var allowed = allowedObj switch
        {
            JsonElement je when je.ValueKind == JsonValueKind.Array => 
                je.EnumerateArray().Select(e => e.GetString() ?? "").ToList(),
            IEnumerable<object> list => list.Select(o => o.ToString() ?? "").ToList(),
            string s => new List<string> { s },
            _ => new List<string>()
        };

        return allowed.Any(t => pack.File.DetectedType.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private bool EvaluateFileExtensionRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("allowed", out var allowedObj) || allowedObj == null)
            return true;

        var allowed = allowedObj switch
        {
            JsonElement je when je.ValueKind == JsonValueKind.Array => 
                je.EnumerateArray().Select(e => e.GetString() ?? "").ToList(),
            IEnumerable<object> list => list.Select(o => o.ToString() ?? "").ToList(),
            string s => new List<string> { s },
            _ => new List<string>()
        };

        return allowed.Any(e => pack.File.Extension.Equals(e, StringComparison.OrdinalIgnoreCase));
    }

    private bool EvaluateMetadataExistsRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("key", out var keyObj) || keyObj == null)
            return false;

        var key = keyObj.ToString() ?? "";
        return pack.Metadata.ContainsKey(key);
    }

    private bool EvaluateMetadataValueRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("key", out var keyObj) || keyObj == null)
            return false;

        var key = keyObj.ToString() ?? "";
        if (!pack.Metadata.TryGetValue(key, out var value))
            return false;

        if (rule.Params.TryGetValue("equals", out var equalsObj) && equalsObj != null)
        {
            return value?.ToString() == equalsObj.ToString();
        }

        if (rule.Params.TryGetValue("contains", out var containsObj) && containsObj != null)
        {
            return value?.ToString()?.Contains(containsObj.ToString() ?? "", StringComparison.OrdinalIgnoreCase) ?? false;
        }

        if (rule.Params.TryGetValue("regex", out var regexObj) && regexObj != null)
        {
            return Regex.IsMatch(value?.ToString() ?? "", regexObj.ToString() ?? "");
        }

        return true;
    }

    private bool EvaluateTextContainsRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("text", out var textObj) || textObj == null)
            return false;

        var searchText = textObj.ToString() ?? "";
        var caseSensitive = rule.Params.TryGetValue("caseSensitive", out var csObj) && 
                           csObj != null && Convert.ToBoolean(csObj);

        var allText = string.Join(" ", pack.Content.TextChunks.Select(c => c.Text));

        return caseSensitive 
            ? allText.Contains(searchText)
            : allText.Contains(searchText, StringComparison.OrdinalIgnoreCase);
    }

    private bool EvaluateTextNotContainsRule(EvidencePack pack, ValidationRule rule)
    {
        return !EvaluateTextContainsRule(pack, rule);
    }

    private bool EvaluateTextRegexRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("pattern", out var patternObj) || patternObj == null)
            return false;

        var pattern = GetStringParam(patternObj);
        var allText = string.Join("\n", pack.Content.TextChunks.Select(c => c.Text));

        // Support min_matches parameter
        if (rule.Params.TryGetValue("min_matches", out var minMatchesObj) && minMatchesObj != null)
        {
            var minMatches = GetIntParam(minMatchesObj);
            var matches = Regex.Matches(allText, pattern, RegexOptions.Multiline);
            return matches.Count >= minMatches;
        }

        return Regex.IsMatch(allText, pattern, RegexOptions.Multiline);
    }

    private bool EvaluateTableExistsRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("name", out var nameObj) || nameObj == null)
            return pack.Content.Tables.Any();

        var name = nameObj.ToString() ?? "";
        return pack.Content.Tables.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private bool EvaluateTableRowCountRule(EvidencePack pack, ValidationRule rule)
    {
        var tableName = rule.Params.TryGetValue("name", out var nameObj) ? GetStringParam(nameObj) : null;
        
        var table = string.IsNullOrEmpty(tableName)
            ? pack.Content.Tables.FirstOrDefault()
            : pack.Content.Tables.FirstOrDefault(t => t.Name.Equals(tableName, StringComparison.OrdinalIgnoreCase));

        if (table == null) return false;

        if (rule.Params.TryGetValue("min", out var minObj) && minObj != null)
        {
            var min = GetIntParam(minObj);
            if (table.RowCount < min) return false;
        }

        if (rule.Params.TryGetValue("max", out var maxObj) && maxObj != null)
        {
            var max = GetIntParam(maxObj);
            if (table.RowCount > max) return false;
        }

        return true;
    }

    private bool EvaluateTableColumnExistsRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("column", out var columnObj) || columnObj == null)
            return false;

        var column = columnObj.ToString() ?? "";
        var tableName = rule.Params.TryGetValue("name", out var nameObj) ? nameObj?.ToString() : null;

        var tables = string.IsNullOrEmpty(tableName)
            ? pack.Content.Tables
            : pack.Content.Tables.Where(t => t.Name.Equals(tableName, StringComparison.OrdinalIgnoreCase));

        return tables.Any(t => t.Headers.Any(h => h.Equals(column, StringComparison.OrdinalIgnoreCase)));
    }

    private bool EvaluateStatusRule(EvidencePack pack, ValidationRule rule)
    {
        if (!rule.Params.TryGetValue("expected", out var expectedObj) || expectedObj == null)
            return pack.Status == "success";

        var expected = expectedObj.ToString() ?? "success";
        return pack.Status == expected;
    }

    private bool EvaluateCustomRule(EvidencePack pack, ValidationRule rule)
    {
        // Custom rules use a simple expression evaluator
        if (!rule.Params.TryGetValue("expression", out var exprObj) || exprObj == null)
            return false;

        var expression = exprObj.ToString() ?? "";
        
        // Simple variable substitution
        expression = expression
            .Replace("$file.size", pack.File.SizeBytes.ToString())
            .Replace("$file.type", $"\"{pack.File.DetectedType}\"")
            .Replace("$file.extension", $"\"{pack.File.Extension}\"")
            .Replace("$file.hash", $"\"{pack.File.Sha256}\"")
            .Replace("$text.count", pack.Content.TextChunks.Count.ToString())
            .Replace("$table.count", pack.Content.Tables.Count.ToString())
            .Replace("$image.count", pack.Content.Images.Count.ToString())
            .Replace("$error.count", pack.Errors.Count.ToString())
            .Replace("$warning.count", pack.Warnings.Count.ToString())
            .Replace("$status", $"\"{pack.Status}\"");

        // For now, just check simple comparisons
        // Future: implement full expression parser
        if (expression.Contains("=="))
        {
            var parts = expression.Split("==");
            return parts[0].Trim() == parts[1].Trim();
        }
        if (expression.Contains("!="))
        {
            var parts = expression.Split("!=");
            return parts[0].Trim() != parts[1].Trim();
        }
        if (expression.Contains(">="))
        {
            var parts = expression.Split(">=");
            return double.Parse(parts[0].Trim()) >= double.Parse(parts[1].Trim());
        }
        if (expression.Contains("<="))
        {
            var parts = expression.Split("<=");
            return double.Parse(parts[0].Trim()) <= double.Parse(parts[1].Trim());
        }
        if (expression.Contains(">"))
        {
            var parts = expression.Split(">");
            return double.Parse(parts[0].Trim()) > double.Parse(parts[1].Trim());
        }
        if (expression.Contains("<"))
        {
            var parts = expression.Split("<");
            return double.Parse(parts[0].Trim()) < double.Parse(parts[1].Trim());
        }

        return false;
    }

    private string GenerateSummary(ValidationReport report)
    {
        if (report.OverallPassed)
        {
            return $"All {report.PassedCount} rule(s) passed";
        }

        var parts = new List<string>();
        if (report.FailedCount > 0)
            parts.Add($"{report.FailedCount} error(s)");
        if (report.WarningCount > 0)
            parts.Add($"{report.WarningCount} warning(s)");
        if (report.PassedCount > 0)
            parts.Add($"{report.PassedCount} passed");

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Get built-in validation rulesets
    /// </summary>
    public static ValidationRuleSet GetBuiltInRuleSet(string name)
    {
        return name.ToLowerInvariant() switch
        {
            "basic" => new ValidationRuleSet
            {
                Name = "Basic",
                Description = "Basic file validation rules",
                Rules = new List<ValidationRule>
                {
                    new() { Id = "no-errors", Name = "No Extraction Errors", Type = "no_errors", Severity = "error" },
                    new() { Id = "has-content", Name = "Has Some Content", Type = "has_text", Severity = "warning" },
                    new() { Id = "success-status", Name = "Successful Status", Type = "status", Severity = "error", 
                            Params = new() { ["expected"] = "success" } }
                }
            },
            "excel" => new ValidationRuleSet
            {
                Name = "Excel Validation",
                Description = "Validation rules for Excel files",
                Rules = new List<ValidationRule>
                {
                    new() { Id = "is-excel", Name = "Is Excel File", Type = "file_extension", Severity = "error",
                            Params = new() { ["allowed"] = new[] { ".xlsx", ".xls", ".xlsm" } } },
                    new() { Id = "has-tables", Name = "Has Table Data", Type = "has_tables", Severity = "error" },
                    new() { Id = "not-empty", Name = "Not Empty", Type = "table_row_count", Severity = "warning",
                            Params = new() { ["min"] = 1 } }
                }
            },
            "document" => new ValidationRuleSet
            {
                Name = "Document Validation",
                Description = "Validation rules for text documents",
                Rules = new List<ValidationRule>
                {
                    new() { Id = "has-text", Name = "Has Text Content", Type = "has_text", Severity = "error" },
                    new() { Id = "no-pii-ssn", Name = "No SSN Pattern", Type = "text_not_contains", Severity = "warning",
                            Params = new() { ["text"] = "\\d{3}-\\d{2}-\\d{4}" }, FailureMessage = "Possible SSN detected" }
                }
            },
            _ => new ValidationRuleSet { Name = "Empty", Description = "No rules" }
        };
    }
}

// ===== VALIDATION MODELS =====

public class ValidationRuleSet
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0";

    [JsonPropertyName("rules")]
    public List<ValidationRule> Rules { get; set; } = new();
}

public class ValidationRule
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = "error"; // error, warning, info

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("params")]
    public Dictionary<string, object?> Params { get; set; } = new();

    [JsonPropertyName("failureMessage")]
    public string FailureMessage { get; set; } = "";
}

public class ValidationReport
{
    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = "";

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = "";

    [JsonPropertyName("ruleSetName")]
    public string RuleSetName { get; set; } = "";

    [JsonPropertyName("validatedAt")]
    public DateTime ValidatedAt { get; set; }

    [JsonPropertyName("overallPassed")]
    public bool OverallPassed { get; set; }

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = "";

    [JsonPropertyName("passedCount")]
    public int PassedCount { get; set; }

    [JsonPropertyName("failedCount")]
    public int FailedCount { get; set; }

    [JsonPropertyName("warningCount")]
    public int WarningCount { get; set; }

    [JsonPropertyName("results")]
    public List<RuleResult> Results { get; set; } = new();
}

public class RuleResult
{
    [JsonPropertyName("ruleId")]
    public string RuleId { get; set; } = "";

    [JsonPropertyName("ruleName")]
    public string RuleName { get; set; } = "";

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = "";

    [JsonPropertyName("passed")]
    public bool Passed { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}
