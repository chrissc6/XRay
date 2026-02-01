using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structure and content from configuration files (.ini, .env, .properties, .toml, .conf)
/// </summary>
public class ConfigExtractor : IExtractor
{
    public string Name => "ConfigExtractor";
    public int Priority => 15; // After YAML

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ini", ".cfg", ".conf", ".config", ".env", ".properties", 
        ".toml", ".editorconfig", ".gitconfig", ".npmrc", ".yarnrc"
    };

    private static readonly HashSet<string> SupportedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".env", ".env.local", ".env.development", ".env.production", ".env.test",
        ".gitconfig", ".gitignore", ".gitattributes",
        ".npmrc", ".yarnrc", ".nvmrc",
        ".editorconfig", ".prettierrc", ".eslintignore",
        "Dockerfile", "Makefile", ".dockerignore"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        var fileName = Path.GetFileName(filePath);
        
        return SupportedExtensions.Contains(ext) || SupportedFileNames.Contains(fileName);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var content = File.ReadAllText(filePath);
                var fileName = Path.GetFileName(filePath);
                var ext = Path.GetExtension(filePath).ToLowerInvariant();

                // Determine format and parse accordingly
                var format = DetermineFormat(fileName, ext, content);
                pack.Metadata["format"] = format.Name;

                switch (format.Type)
                {
                    case ConfigType.Ini:
                        ParseIni(content, pack);
                        break;
                    case ConfigType.Env:
                        ParseEnv(content, pack);
                        break;
                    case ConfigType.Properties:
                        ParseProperties(content, pack);
                        break;
                    case ConfigType.Toml:
                        ParseToml(content, pack);
                        break;
                    case ConfigType.EditorConfig:
                        ParseEditorConfig(content, pack);
                        break;
                    case ConfigType.Dockerfile:
                        ParseDockerfile(content, pack);
                        break;
                    case ConfigType.Makefile:
                        ParseMakefile(content, pack);
                        break;
                    case ConfigType.GitIgnore:
                        ParseGitIgnore(content, pack);
                        break;
                    default:
                        ParseGeneric(content, pack);
                        break;
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"ConfigExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static (ConfigType Type, string Name) DetermineFormat(string fileName, string ext, string content)
    {
        var lowerName = fileName.ToLowerInvariant();

        if (lowerName == "dockerfile" || lowerName.StartsWith("dockerfile."))
            return (ConfigType.Dockerfile, "Dockerfile");
        if (lowerName == "makefile" || lowerName == "gnumakefile")
            return (ConfigType.Makefile, "Makefile");
        if (lowerName == ".gitignore" || lowerName == ".dockerignore" || lowerName == ".eslintignore")
            return (ConfigType.GitIgnore, $"Ignore File ({fileName})");
        if (lowerName == ".editorconfig")
            return (ConfigType.EditorConfig, "EditorConfig");
        if (lowerName.StartsWith(".env"))
            return (ConfigType.Env, "Environment Variables (.env)");
        if (ext == ".toml")
            return (ConfigType.Toml, "TOML Configuration");
        if (ext == ".properties")
            return (ConfigType.Properties, "Java Properties");
        if (ext is ".ini" or ".cfg")
            return (ConfigType.Ini, "INI Configuration");
        if (lowerName == ".gitconfig")
            return (ConfigType.Ini, "Git Configuration");
        if (lowerName is ".npmrc" or ".yarnrc")
            return (ConfigType.Ini, "NPM/Yarn Configuration");

        // Try to detect format from content
        if (content.Contains("[") && Regex.IsMatch(content, @"^\[[^\]]+\]", RegexOptions.Multiline))
            return (ConfigType.Ini, "INI-style Configuration");
        if (Regex.IsMatch(content, @"^[A-Z_]+=", RegexOptions.Multiline))
            return (ConfigType.Env, "Environment-style Configuration");

        return (ConfigType.Generic, "Configuration File");
    }

    private static void ParseIni(string content, EvidencePack pack)
    {
        var sections = new List<string>();
        var keyCount = 0;
        var currentSection = "";
        var sectionKeys = new Dictionary<string, List<string>>();

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                continue;

            // Section header
            var sectionMatch = Regex.Match(trimmed, @"^\[([^\]]+)\]");
            if (sectionMatch.Success)
            {
                currentSection = sectionMatch.Groups[1].Value;
                sections.Add(currentSection);
                sectionKeys[currentSection] = new List<string>();
                continue;
            }

            // Key-value pair
            var kvMatch = Regex.Match(trimmed, @"^([^=]+)=(.*)$");
            if (kvMatch.Success)
            {
                keyCount++;
                var key = kvMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(currentSection) && sectionKeys.ContainsKey(currentSection))
                {
                    sectionKeys[currentSection].Add(key);
                }
            }
        }

        pack.Metadata["sectionCount"] = sections.Count;
        pack.Metadata["keyCount"] = keyCount;
        if (sections.Count <= 20)
            pack.Metadata["sections"] = sections;

        // Store section structure
        if (sectionKeys.Count > 0 && sectionKeys.Count <= 10)
        {
            foreach (var (section, keys) in sectionKeys)
            {
                if (keys.Count <= 20)
                    pack.Metadata[$"section_{section}"] = keys;
            }
        }
    }

    private static void ParseEnv(string content, EvidencePack pack)
    {
        var variables = new List<string>();
        var sensitiveVars = new List<string>();
        var emptyVars = new List<string>();

        var sensitivePatterns = new[] { "KEY", "SECRET", "PASSWORD", "TOKEN", "CREDENTIAL", "AUTH", "PRIVATE" };

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                continue;

            var match = Regex.Match(trimmed, @"^([A-Za-z_][A-Za-z0-9_]*)=(.*)$");
            if (match.Success)
            {
                var key = match.Groups[1].Value;
                var value = match.Groups[2].Value;

                variables.Add(key);

                // Check if value is empty or placeholder
                if (string.IsNullOrEmpty(value) || value == "\"\"" || value == "''")
                {
                    emptyVars.Add(key);
                }

                // Check for sensitive variable names
                if (sensitivePatterns.Any(p => key.ToUpperInvariant().Contains(p)))
                {
                    sensitiveVars.Add(key);
                }
            }
        }

        pack.Metadata["variableCount"] = variables.Count;
        pack.Metadata["emptyVariableCount"] = emptyVars.Count;
        pack.Metadata["sensitiveVariableCount"] = sensitiveVars.Count;

        if (variables.Count <= 50)
            pack.Metadata["variables"] = variables;
        if (sensitiveVars.Count > 0 && sensitiveVars.Count <= 20)
            pack.Metadata["sensitiveVariables"] = sensitiveVars;

        // Don't extract actual values for security
        pack.Warnings.Add("Environment variable values are not extracted for security reasons.");
    }

    private static void ParseProperties(string content, EvidencePack pack)
    {
        var properties = new Dictionary<string, int>(); // prefix -> count
        var keyCount = 0;

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#") || trimmed.StartsWith("!"))
                continue;

            var separatorIdx = trimmed.IndexOfAny(new[] { '=', ':' });
            if (separatorIdx > 0)
            {
                keyCount++;
                var key = trimmed[..separatorIdx].Trim();

                // Group by prefix (first part before dot)
                var dotIdx = key.IndexOf('.');
                var prefix = dotIdx > 0 ? key[..dotIdx] : key;
                properties[prefix] = properties.GetValueOrDefault(prefix) + 1;
            }
        }

        pack.Metadata["propertyCount"] = keyCount;
        
        if (properties.Count <= 30)
        {
            pack.Metadata["propertyPrefixes"] = properties
                .OrderByDescending(p => p.Value)
                .Select(p => $"{p.Key} ({p.Value})")
                .ToList();
        }
    }

    private static void ParseToml(string content, EvidencePack pack)
    {
        var tables = new List<string>();
        var keyCount = 0;
        var arrayTables = new List<string>();

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                continue;

            // Array of tables [[table]]
            var arrayMatch = Regex.Match(trimmed, @"^\[\[([^\]]+)\]\]");
            if (arrayMatch.Success)
            {
                arrayTables.Add(arrayMatch.Groups[1].Value);
                continue;
            }

            // Table [table]
            var tableMatch = Regex.Match(trimmed, @"^\[([^\]]+)\]");
            if (tableMatch.Success)
            {
                tables.Add(tableMatch.Groups[1].Value);
                continue;
            }

            // Key-value
            if (trimmed.Contains("="))
            {
                keyCount++;
            }
        }

        pack.Metadata["tableCount"] = tables.Count;
        pack.Metadata["arrayTableCount"] = arrayTables.Count;
        pack.Metadata["keyCount"] = keyCount;

        if (tables.Count <= 30)
            pack.Metadata["tables"] = tables;
        if (arrayTables.Count <= 20)
            pack.Metadata["arrayTables"] = arrayTables;
    }

    private static void ParseEditorConfig(string content, EvidencePack pack)
    {
        var sections = new List<string>();
        var rules = new Dictionary<string, string>();

        var currentSection = "";
        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#") || trimmed.StartsWith(";"))
                continue;

            var sectionMatch = Regex.Match(trimmed, @"^\[([^\]]+)\]");
            if (sectionMatch.Success)
            {
                currentSection = sectionMatch.Groups[1].Value;
                sections.Add(currentSection);
                continue;
            }

            var kvMatch = Regex.Match(trimmed, @"^(\w+)\s*=\s*(.+)$");
            if (kvMatch.Success)
            {
                var key = kvMatch.Groups[1].Value.ToLowerInvariant();
                var value = kvMatch.Groups[2].Value.Trim();

                // Store common settings
                if (key is "indent_style" or "indent_size" or "end_of_line" or "charset" or 
                    "trim_trailing_whitespace" or "insert_final_newline")
                {
                    rules[key] = value;
                }
            }
        }

        pack.Metadata["patternCount"] = sections.Count;
        if (sections.Count <= 20)
            pack.Metadata["patterns"] = sections;

        foreach (var (key, value) in rules)
        {
            pack.Metadata[$"editorConfig_{key}"] = value;
        }
    }

    private static void ParseDockerfile(string content, EvidencePack pack)
    {
        var instructions = new Dictionary<string, int>();
        var fromImages = new List<string>();
        var exposedPorts = new List<string>();
        var envVars = new List<string>();

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                continue;

            var parts = trimmed.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            var instruction = parts[0].ToUpperInvariant();
            instructions[instruction] = instructions.GetValueOrDefault(instruction) + 1;

            switch (instruction)
            {
                case "FROM":
                    if (parts.Length > 1)
                    {
                        var image = parts[1].Split(' ')[0]; // Handle "FROM image AS alias"
                        fromImages.Add(image);
                    }
                    break;
                case "EXPOSE":
                    if (parts.Length > 1)
                        exposedPorts.AddRange(parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries));
                    break;
                case "ENV":
                    if (parts.Length > 1)
                    {
                        var envMatch = Regex.Match(parts[1], @"^(\w+)");
                        if (envMatch.Success)
                            envVars.Add(envMatch.Groups[1].Value);
                    }
                    break;
            }
        }

        pack.Metadata["instructionCounts"] = instructions;
        pack.Metadata["stageCount"] = fromImages.Count;

        if (fromImages.Count > 0)
            pack.Metadata["baseImages"] = fromImages;
        if (exposedPorts.Count > 0)
            pack.Metadata["exposedPorts"] = exposedPorts;
        if (envVars.Count > 0 && envVars.Count <= 30)
            pack.Metadata["environmentVariables"] = envVars;
    }

    private static void ParseMakefile(string content, EvidencePack pack)
    {
        var targets = new List<string>();
        var variables = new List<string>();
        var phonyTargets = new List<string>();

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.TrimEnd();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#") || trimmed.StartsWith("\t"))
                continue;

            // Variable definition
            var varMatch = Regex.Match(trimmed, @"^([A-Za-z_][A-Za-z0-9_]*)\s*[:?+]?=");
            if (varMatch.Success)
            {
                variables.Add(varMatch.Groups[1].Value);
                continue;
            }

            // Target definition
            var targetMatch = Regex.Match(trimmed, @"^([a-zA-Z_][a-zA-Z0-9_\-.]*):");
            if (targetMatch.Success && !trimmed.Contains("="))
            {
                targets.Add(targetMatch.Groups[1].Value);
            }

            // .PHONY
            if (trimmed.StartsWith(".PHONY:"))
            {
                var phonyNames = trimmed[7..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                phonyTargets.AddRange(phonyNames);
            }
        }

        pack.Metadata["targetCount"] = targets.Count;
        pack.Metadata["variableCount"] = variables.Count;

        if (targets.Count <= 30)
            pack.Metadata["targets"] = targets;
        if (variables.Count <= 20)
            pack.Metadata["variables"] = variables;
        if (phonyTargets.Count > 0)
            pack.Metadata["phonyTargets"] = phonyTargets;
    }

    private static void ParseGitIgnore(string content, EvidencePack pack)
    {
        var patterns = new List<string>();
        var negatedPatterns = new List<string>();
        var directories = new List<string>();

        foreach (var line in content.Split('\n'))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                continue;

            if (trimmed.StartsWith("!"))
            {
                negatedPatterns.Add(trimmed[1..]);
            }
            else if (trimmed.EndsWith("/"))
            {
                directories.Add(trimmed);
            }
            else
            {
                patterns.Add(trimmed);
            }
        }

        pack.Metadata["patternCount"] = patterns.Count;
        pack.Metadata["negatedPatternCount"] = negatedPatterns.Count;
        pack.Metadata["directoryPatternCount"] = directories.Count;

        if (patterns.Count + directories.Count <= 50)
        {
            pack.Metadata["patterns"] = patterns.Concat(directories).ToList();
        }
    }

    private static void ParseGeneric(string content, EvidencePack pack)
    {
        var lineCount = content.Split('\n').Length;
        var commentCount = content.Split('\n')
            .Count(l => l.TrimStart().StartsWith("#") || l.TrimStart().StartsWith(";"));
        var keyValueCount = Regex.Matches(content, @"^[^#;][^=]*=", RegexOptions.Multiline).Count;

        pack.Metadata["lineCount"] = lineCount;
        pack.Metadata["commentCount"] = commentCount;
        pack.Metadata["keyValuePairCount"] = keyValueCount;

        // Extract content as text
        var nonCommentLines = content.Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l) && 
                       !l.TrimStart().StartsWith("#") && 
                       !l.TrimStart().StartsWith(";"))
            .Take(100)
            .ToList();

        if (nonCommentLines.Count > 0)
        {
            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = string.Join("\n", nonCommentLines),
                Location = new ChunkLocation { Section = "content" }
            });
        }
    }

    private enum ConfigType
    {
        Generic,
        Ini,
        Env,
        Properties,
        Toml,
        EditorConfig,
        Dockerfile,
        Makefile,
        GitIgnore
    }
}
