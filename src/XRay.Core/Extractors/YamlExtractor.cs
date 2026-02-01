using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structure and content from YAML files (.yml, .yaml)
/// </summary>
public class YamlExtractor : IExtractor
{
    public string Name => "YamlExtractor";
    public int Priority => 14; // After JSON

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".yml", ".yaml"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/x-yaml",
        "text/yaml",
        "text/x-yaml"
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
                var content = File.ReadAllText(filePath);
                var fileName = Path.GetFileName(filePath);
                pack.Metadata["format"] = GetFormatName(fileName);

                // Analyze YAML structure
                var stats = AnalyzeYaml(content);
                pack.Metadata["documentCount"] = stats.DocumentCount;
                pack.Metadata["keyCount"] = stats.KeyCount;
                pack.Metadata["listCount"] = stats.ListCount;
                pack.Metadata["commentCount"] = stats.CommentCount;
                pack.Metadata["maxIndentLevel"] = stats.MaxIndentLevel;
                pack.Metadata["hasAnchors"] = stats.HasAnchors;
                pack.Metadata["hasAliases"] = stats.HasAliases;

                if (stats.TopLevelKeys.Count > 0 && stats.TopLevelKeys.Count <= 50)
                {
                    pack.Metadata["topLevelKeys"] = stats.TopLevelKeys;
                }

                // Extract comments
                var comments = ExtractComments(content);
                if (comments.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n", comments.Take(50)),
                        Location = new ChunkLocation { Section = "comments" }
                    });
                }

                // Extract string values
                var strings = ExtractStringValues(content);
                if (strings.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n", strings.Take(200)),
                        Location = new ChunkLocation { Section = "string_values" }
                    });
                }

                // Handle specific YAML types
                HandleSpecificFormats(content, fileName, pack);
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"YamlExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static YamlStats AnalyzeYaml(string content)
    {
        var stats = new YamlStats();
        var lines = content.Split('\n');

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            
            // Skip empty lines
            if (string.IsNullOrWhiteSpace(trimmed))
                continue;

            // Count document separators
            if (trimmed.StartsWith("---"))
            {
                stats.DocumentCount++;
                continue;
            }

            // Count comments
            if (trimmed.StartsWith("#"))
            {
                stats.CommentCount++;
                continue;
            }

            // Calculate indent level
            var indent = line.Length - line.TrimStart().Length;
            var indentLevel = indent / 2; // Assume 2-space indentation
            stats.MaxIndentLevel = Math.Max(stats.MaxIndentLevel, indentLevel);

            // Count keys (lines with colon)
            if (trimmed.Contains(':'))
            {
                stats.KeyCount++;
                
                // Track top-level keys
                if (indent == 0)
                {
                    var keyMatch = Regex.Match(trimmed, @"^([a-zA-Z_][a-zA-Z0-9_\-]*):");
                    if (keyMatch.Success)
                    {
                        stats.TopLevelKeys.Add(keyMatch.Groups[1].Value);
                    }
                }
            }

            // Count list items
            if (trimmed.StartsWith("-"))
            {
                stats.ListCount++;
            }

            // Check for anchors and aliases
            if (trimmed.Contains("&"))
                stats.HasAnchors = true;
            if (trimmed.Contains("*") && !trimmed.StartsWith("#"))
                stats.HasAliases = true;
        }

        // If no document separator found but has content, count as 1 document
        if (stats.DocumentCount == 0 && stats.KeyCount > 0)
            stats.DocumentCount = 1;

        return stats;
    }

    private static List<string> ExtractComments(string content)
    {
        var comments = new List<string>();
        var lines = content.Split('\n');

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("#"))
            {
                var comment = trimmed[1..].Trim();
                if (!string.IsNullOrEmpty(comment) && comment.Length > 2)
                {
                    comments.Add(comment);
                }
            }
            else if (trimmed.Contains(" #"))
            {
                // Inline comment
                var idx = trimmed.LastIndexOf(" #");
                var comment = trimmed[(idx + 2)..].Trim();
                if (!string.IsNullOrEmpty(comment) && comment.Length > 2)
                {
                    comments.Add(comment);
                }
            }
        }

        return comments;
    }

    private static List<string> ExtractStringValues(string content)
    {
        var strings = new List<string>();
        var lines = content.Split('\n');
        var inMultilineString = false;
        var multilineBuilder = new StringBuilder();

        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("#"))
                continue;

            // Handle multiline strings (| or >)
            if (inMultilineString)
            {
                if (line.StartsWith(" ") || line.StartsWith("\t"))
                {
                    multilineBuilder.AppendLine(trimmed);
                    continue;
                }
                else
                {
                    var multilineValue = multilineBuilder.ToString().Trim();
                    if (multilineValue.Length > 5 && multilineValue.Length < 1000)
                    {
                        strings.Add(multilineValue);
                    }
                    multilineBuilder.Clear();
                    inMultilineString = false;
                }
            }

            if (trimmed.EndsWith("|") || trimmed.EndsWith(">"))
            {
                inMultilineString = true;
                continue;
            }

            // Extract simple string values
            if (trimmed.Contains(':'))
            {
                var colonIdx = trimmed.IndexOf(':');
                var value = trimmed[(colonIdx + 1)..].Trim();

                // Remove quotes if present
                if (value.StartsWith("\"") && value.EndsWith("\"") && value.Length > 2)
                    value = value[1..^1];
                else if (value.StartsWith("'") && value.EndsWith("'") && value.Length > 2)
                    value = value[1..^1];

                // Only include meaningful string values
                if (!string.IsNullOrEmpty(value) && 
                    value.Length > 3 && 
                    value.Length < 500 &&
                    !value.All(c => char.IsDigit(c) || c == '.' || c == '-') &&
                    value != "true" && value != "false" && value != "null" &&
                    !value.StartsWith("$") && !value.StartsWith("{{"))
                {
                    strings.Add(value);
                }
            }
        }

        return strings;
    }

    private static void HandleSpecificFormats(string content, string fileName, EvidencePack pack)
    {
        var lowerFileName = fileName.ToLowerInvariant();

        // GitHub Actions workflow
        if (content.Contains("on:") && (content.Contains("jobs:") || content.Contains("steps:")))
        {
            pack.Metadata["yamlType"] = "GitHub Actions Workflow";
            ExtractGitHubActionsInfo(content, pack);
        }
        // Docker Compose
        else if (lowerFileName.Contains("docker-compose") || 
                (content.Contains("services:") && content.Contains("image:")))
        {
            pack.Metadata["yamlType"] = "Docker Compose";
            ExtractDockerComposeInfo(content, pack);
        }
        // Kubernetes manifest
        else if (content.Contains("apiVersion:") && content.Contains("kind:"))
        {
            pack.Metadata["yamlType"] = "Kubernetes Manifest";
            ExtractKubernetesInfo(content, pack);
        }
        // Azure Pipelines
        else if (content.Contains("trigger:") && content.Contains("pool:"))
        {
            pack.Metadata["yamlType"] = "Azure Pipelines";
        }
        // Ansible playbook
        else if (content.Contains("hosts:") && content.Contains("tasks:"))
        {
            pack.Metadata["yamlType"] = "Ansible Playbook";
        }
        // OpenAPI/Swagger
        else if (content.Contains("openapi:") || content.Contains("swagger:"))
        {
            pack.Metadata["yamlType"] = "OpenAPI/Swagger";
            ExtractOpenApiInfo(content, pack);
        }
    }

    private static void ExtractGitHubActionsInfo(string content, EvidencePack pack)
    {
        // Extract workflow name
        var nameMatch = Regex.Match(content, @"^name:\s*(.+)$", RegexOptions.Multiline);
        if (nameMatch.Success)
            pack.Metadata["workflowName"] = nameMatch.Groups[1].Value.Trim();

        // Count jobs
        var jobMatches = Regex.Matches(content, @"^\s{2}[a-zA-Z_][a-zA-Z0-9_-]*:\s*$", RegexOptions.Multiline);
        pack.Metadata["jobCount"] = jobMatches.Count;

        // Extract trigger events
        var triggers = new List<string>();
        var onMatch = Regex.Match(content, @"^on:\s*\n((?:\s+.+\n)*)", RegexOptions.Multiline);
        if (onMatch.Success)
        {
            var triggerLines = onMatch.Groups[1].Value.Split('\n');
            foreach (var line in triggerLines)
            {
                var trigger = line.Trim().TrimEnd(':');
                if (!string.IsNullOrEmpty(trigger) && !trigger.StartsWith("-"))
                    triggers.Add(trigger);
            }
        }
        if (triggers.Count > 0)
            pack.Metadata["triggers"] = triggers;
    }

    private static void ExtractDockerComposeInfo(string content, EvidencePack pack)
    {
        // Extract version
        var versionMatch = Regex.Match(content, @"^version:\s*['""]?([^'""]+)['""]?", RegexOptions.Multiline);
        if (versionMatch.Success)
            pack.Metadata["composeVersion"] = versionMatch.Groups[1].Value.Trim();

        // Count services
        var serviceMatches = Regex.Matches(content, @"^\s{2}[a-zA-Z_][a-zA-Z0-9_-]*:\s*$", RegexOptions.Multiline);
        pack.Metadata["serviceCount"] = serviceMatches.Count;

        // Check for volumes and networks
        pack.Metadata["hasVolumes"] = content.Contains("\nvolumes:");
        pack.Metadata["hasNetworks"] = content.Contains("\nnetworks:");
    }

    private static void ExtractKubernetesInfo(string content, EvidencePack pack)
    {
        var apiVersionMatch = Regex.Match(content, @"^apiVersion:\s*(.+)$", RegexOptions.Multiline);
        if (apiVersionMatch.Success)
            pack.Metadata["k8sApiVersion"] = apiVersionMatch.Groups[1].Value.Trim();

        var kindMatch = Regex.Match(content, @"^kind:\s*(.+)$", RegexOptions.Multiline);
        if (kindMatch.Success)
            pack.Metadata["k8sKind"] = kindMatch.Groups[1].Value.Trim();

        var nameMatch = Regex.Match(content, @"^\s+name:\s*(.+)$", RegexOptions.Multiline);
        if (nameMatch.Success)
            pack.Metadata["k8sName"] = nameMatch.Groups[1].Value.Trim();

        var namespaceMatch = Regex.Match(content, @"^\s+namespace:\s*(.+)$", RegexOptions.Multiline);
        if (namespaceMatch.Success)
            pack.Metadata["k8sNamespace"] = namespaceMatch.Groups[1].Value.Trim();
    }

    private static void ExtractOpenApiInfo(string content, EvidencePack pack)
    {
        var versionMatch = Regex.Match(content, @"^(?:openapi|swagger):\s*['""]?([^'""]+)['""]?", RegexOptions.Multiline);
        if (versionMatch.Success)
            pack.Metadata["openApiVersion"] = versionMatch.Groups[1].Value.Trim();

        var titleMatch = Regex.Match(content, @"^\s+title:\s*(.+)$", RegexOptions.Multiline);
        if (titleMatch.Success)
            pack.Metadata["apiTitle"] = titleMatch.Groups[1].Value.Trim();

        // Count paths/endpoints
        var pathCount = Regex.Matches(content, @"^\s{2}/[a-zA-Z0-9_\-/{}\[\]]+:\s*$", RegexOptions.Multiline).Count;
        pack.Metadata["endpointCount"] = pathCount;
    }

    private static string GetFormatName(string fileName)
    {
        var lower = fileName.ToLowerInvariant();
        
        if (lower.Contains("docker-compose"))
            return "Docker Compose Configuration";
        if (lower.Contains("github") || lower.Contains("workflow"))
            return "GitHub Actions Workflow";
        if (lower.Contains("azure-pipelines"))
            return "Azure Pipelines Configuration";
        if (lower.Contains("kubernetes") || lower.Contains("k8s"))
            return "Kubernetes Manifest";

        return "YAML Document";
    }

    private class YamlStats
    {
        public int DocumentCount { get; set; }
        public int KeyCount { get; set; }
        public int ListCount { get; set; }
        public int CommentCount { get; set; }
        public int MaxIndentLevel { get; set; }
        public bool HasAnchors { get; set; }
        public bool HasAliases { get; set; }
        public List<string> TopLevelKeys { get; } = new();
    }
}
