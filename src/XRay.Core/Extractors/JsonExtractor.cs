using System.Text;
using System.Text.Json;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structure and content from JSON files (.json, .jsonc, .geojson, etc.)
/// </summary>
public class JsonExtractor : IExtractor
{
    public string Name => "JsonExtractor";
    public int Priority => 13; // After XML

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".jsonc", ".geojson", ".topojson", ".jsonl", ".ndjson",
        ".har", ".ipynb", ".jsonfig", ".json5", ".webmanifest",
        ".eslintrc", ".prettierrc", ".babelrc", ".swcrc"
    };

    private static readonly HashSet<string> SupportedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/json",
        "text/json",
        "application/geo+json",
        "application/manifest+json",
        "application/ld+json"
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        var fileName = Path.GetFileName(filePath);
        
        // Handle files like .eslintrc that don't have .json extension
        if (fileName.StartsWith(".") && fileName.EndsWith("rc"))
        {
            // Try to detect if it's JSON by reading first chars
            try
            {
                using var stream = File.OpenRead(filePath);
                var buffer = new byte[1];
                if (stream.Read(buffer, 0, 1) == 1)
                {
                    var firstChar = (char)buffer[0];
                    if (firstChar == '{' || firstChar == '[')
                        return true;
                }
            }
            catch { }
        }

        return SupportedExtensions.Contains(ext) || SupportedMimeTypes.Contains(detectedMimeType);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var ext = Path.GetExtension(filePath).ToLowerInvariant();
                var fileName = Path.GetFileName(filePath);
                pack.Metadata["format"] = GetFormatName(ext, fileName);

                var content = File.ReadAllText(filePath);
                
                // Handle JSONC (JSON with comments) by stripping comments
                if (ext == ".jsonc" || fileName.EndsWith("rc"))
                {
                    content = StripJsonComments(content);
                }

                // Handle JSONL/NDJSON (newline-delimited JSON)
                if (ext is ".jsonl" or ".ndjson")
                {
                    ExtractJsonLines(content, pack, options);
                    return;
                }

                // Parse JSON
                JsonDocument doc;
                try
                {
                    doc = JsonDocument.Parse(content, new JsonDocumentOptions
                    {
                        AllowTrailingCommas = true,
                        CommentHandling = JsonCommentHandling.Skip
                    });
                }
                catch (JsonException ex)
                {
                    pack.Errors.Add($"JSON parsing error at position {ex.BytePositionInLine}: {ex.Message}");
                    // Store raw content
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = content.Length > options.MaxBytes ? content[..(int)options.MaxBytes] : content,
                        Location = new ChunkLocation { Section = "raw_content" }
                    });
                    return;
                }

                using (doc)
                {
                    // Analyze structure
                    var stats = AnalyzeStructure(doc.RootElement);
                    pack.Metadata["rootType"] = doc.RootElement.ValueKind.ToString();
                    pack.Metadata["propertyCount"] = stats.PropertyCount;
                    pack.Metadata["arrayCount"] = stats.ArrayCount;
                    pack.Metadata["objectCount"] = stats.ObjectCount;
                    pack.Metadata["stringCount"] = stats.StringCount;
                    pack.Metadata["numberCount"] = stats.NumberCount;
                    pack.Metadata["booleanCount"] = stats.BooleanCount;
                    pack.Metadata["nullCount"] = stats.NullCount;
                    pack.Metadata["maxDepth"] = stats.MaxDepth;
                    pack.Metadata["maxArrayLength"] = stats.MaxArrayLength;

                    if (stats.UniqueKeys.Count <= 100)
                    {
                        pack.Metadata["uniqueKeys"] = stats.UniqueKeys.ToList();
                    }

                    // Extract string values
                    ExtractStringValues(doc.RootElement, pack, options);

                    // Handle specific JSON types
                    HandleSpecificFormats(doc.RootElement, pack, ext, fileName);
                }
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"JsonExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static string StripJsonComments(string json)
    {
        var sb = new StringBuilder();
        var inString = false;
        var inSingleLineComment = false;
        var inMultiLineComment = false;

        for (int i = 0; i < json.Length; i++)
        {
            var c = json[i];
            var next = i + 1 < json.Length ? json[i + 1] : '\0';

            if (inSingleLineComment)
            {
                if (c == '\n')
                {
                    inSingleLineComment = false;
                    sb.Append(c);
                }
                continue;
            }

            if (inMultiLineComment)
            {
                if (c == '*' && next == '/')
                {
                    inMultiLineComment = false;
                    i++; // Skip the '/'
                }
                continue;
            }

            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < json.Length)
                {
                    sb.Append(json[++i]);
                }
                else if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (c == '"')
            {
                inString = true;
                sb.Append(c);
                continue;
            }

            if (c == '/' && next == '/')
            {
                inSingleLineComment = true;
                i++; // Skip the second '/'
                continue;
            }

            if (c == '/' && next == '*')
            {
                inMultiLineComment = true;
                i++; // Skip the '*'
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static void ExtractJsonLines(string content, EvidencePack pack, ExtractionOptions options)
    {
        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        pack.Metadata["lineCount"] = lines.Length;

        var validLines = 0;
        var invalidLines = 0;
        var allKeys = new HashSet<string>();

        foreach (var line in lines.Take(1000)) // Limit to first 1000 lines
        {
            try
            {
                using var doc = JsonDocument.Parse(line.Trim());
                validLines++;
                
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        allKeys.Add(prop.Name);
                    }
                }
            }
            catch
            {
                invalidLines++;
            }
        }

        pack.Metadata["validLines"] = validLines;
        pack.Metadata["invalidLines"] = invalidLines;
        
        if (allKeys.Count <= 100)
            pack.Metadata["uniqueKeys"] = allKeys.ToList();

        // Extract sample content
        var sampleLines = lines.Take(10).ToList();
        pack.Content.TextChunks.Add(new TextChunk
        {
            Text = string.Join("\n", sampleLines),
            Location = new ChunkLocation { Section = "sample_lines" }
        });
    }

    private static JsonStats AnalyzeStructure(JsonElement element, int depth = 0)
    {
        var stats = new JsonStats { MaxDepth = depth };

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                stats.ObjectCount = 1;
                foreach (var prop in element.EnumerateObject())
                {
                    stats.PropertyCount++;
                    stats.UniqueKeys.Add(prop.Name);
                    var childStats = AnalyzeStructure(prop.Value, depth + 1);
                    stats.Merge(childStats);
                }
                break;

            case JsonValueKind.Array:
                stats.ArrayCount = 1;
                var length = 0;
                foreach (var item in element.EnumerateArray())
                {
                    length++;
                    var childStats = AnalyzeStructure(item, depth + 1);
                    stats.Merge(childStats);
                }
                stats.MaxArrayLength = length;
                break;

            case JsonValueKind.String:
                stats.StringCount = 1;
                break;

            case JsonValueKind.Number:
                stats.NumberCount = 1;
                break;

            case JsonValueKind.True:
            case JsonValueKind.False:
                stats.BooleanCount = 1;
                break;

            case JsonValueKind.Null:
                stats.NullCount = 1;
                break;
        }

        return stats;
    }

    private static void ExtractStringValues(JsonElement element, EvidencePack pack, ExtractionOptions options)
    {
        var strings = new List<string>();
        var totalLength = 0;

        void Extract(JsonElement el)
        {
            if (totalLength >= options.MaxBytes) return;

            switch (el.ValueKind)
            {
                case JsonValueKind.String:
                    var value = el.GetString();
                    if (!string.IsNullOrWhiteSpace(value) && value.Length > 3 && value.Length < 1000)
                    {
                        strings.Add(value);
                        totalLength += value.Length;
                    }
                    break;

                case JsonValueKind.Object:
                    foreach (var prop in el.EnumerateObject())
                    {
                        Extract(prop.Value);
                    }
                    break;

                case JsonValueKind.Array:
                    foreach (var item in el.EnumerateArray())
                    {
                        Extract(item);
                    }
                    break;
            }
        }

        Extract(element);

        if (strings.Count > 0)
        {
            pack.Content.TextChunks.Add(new TextChunk
            {
                Text = string.Join("\n", strings.Take(500)),
                Location = new ChunkLocation { Section = "string_values" }
            });
        }
    }

    private static void HandleSpecificFormats(JsonElement root, EvidencePack pack, string ext, string fileName)
    {
        if (root.ValueKind != JsonValueKind.Object) return;

        // package.json
        if (fileName.Equals("package.json", StringComparison.OrdinalIgnoreCase))
        {
            ExtractPackageJson(root, pack);
        }
        // tsconfig.json
        else if (fileName.Equals("tsconfig.json", StringComparison.OrdinalIgnoreCase))
        {
            ExtractTsConfig(root, pack);
        }
        // GeoJSON
        else if (ext == ".geojson" || root.TryGetProperty("type", out var typeEl) && 
                 typeEl.GetString() is "FeatureCollection" or "Feature" or "Point" or "LineString" or "Polygon")
        {
            ExtractGeoJson(root, pack);
        }
        // Jupyter Notebook
        else if (ext == ".ipynb")
        {
            ExtractJupyterNotebook(root, pack);
        }
    }

    private static void ExtractPackageJson(JsonElement root, EvidencePack pack)
    {
        if (root.TryGetProperty("name", out var name))
            pack.Metadata["packageName"] = name.GetString();
        if (root.TryGetProperty("version", out var version))
            pack.Metadata["packageVersion"] = version.GetString();
        if (root.TryGetProperty("description", out var desc))
            pack.Metadata["packageDescription"] = desc.GetString();

        // Count dependencies
        var depCount = 0;
        var devDepCount = 0;
        if (root.TryGetProperty("dependencies", out var deps))
            depCount = deps.EnumerateObject().Count();
        if (root.TryGetProperty("devDependencies", out var devDeps))
            devDepCount = devDeps.EnumerateObject().Count();

        pack.Metadata["dependencyCount"] = depCount;
        pack.Metadata["devDependencyCount"] = devDepCount;

        // Scripts
        if (root.TryGetProperty("scripts", out var scripts))
        {
            var scriptNames = scripts.EnumerateObject().Select(p => p.Name).ToList();
            pack.Metadata["scripts"] = scriptNames;
        }
    }

    private static void ExtractTsConfig(JsonElement root, EvidencePack pack)
    {
        if (root.TryGetProperty("compilerOptions", out var options))
        {
            if (options.TryGetProperty("target", out var target))
                pack.Metadata["tsTarget"] = target.GetString();
            if (options.TryGetProperty("module", out var module))
                pack.Metadata["tsModule"] = module.GetString();
            if (options.TryGetProperty("strict", out var strict))
                pack.Metadata["tsStrict"] = strict.GetBoolean();
        }

        if (root.TryGetProperty("extends", out var extends))
            pack.Metadata["tsExtends"] = extends.GetString();
    }

    private static void ExtractGeoJson(JsonElement root, EvidencePack pack)
    {
        if (root.TryGetProperty("type", out var type))
            pack.Metadata["geoType"] = type.GetString();

        if (root.TryGetProperty("features", out var features) && features.ValueKind == JsonValueKind.Array)
        {
            var featureCount = features.GetArrayLength();
            pack.Metadata["featureCount"] = featureCount;

            // Get geometry types
            var geometryTypes = features.EnumerateArray()
                .Where(f => f.TryGetProperty("geometry", out var g) && g.TryGetProperty("type", out _))
                .Select(f => f.GetProperty("geometry").GetProperty("type").GetString())
                .Where(t => t != null)
                .GroupBy(t => t)
                .ToDictionary(g => g.Key!, g => g.Count());

            if (geometryTypes.Count > 0)
                pack.Metadata["geometryTypes"] = geometryTypes;
        }
    }

    private static void ExtractJupyterNotebook(JsonElement root, EvidencePack pack)
    {
        if (root.TryGetProperty("cells", out var cells) && cells.ValueKind == JsonValueKind.Array)
        {
            var cellCount = cells.GetArrayLength();
            pack.Metadata["cellCount"] = cellCount;

            var cellTypes = cells.EnumerateArray()
                .Where(c => c.TryGetProperty("cell_type", out _))
                .Select(c => c.GetProperty("cell_type").GetString())
                .Where(t => t != null)
                .GroupBy(t => t)
                .ToDictionary(g => g.Key!, g => g.Count());

            pack.Metadata["cellTypes"] = cellTypes;
        }

        if (root.TryGetProperty("metadata", out var metadata))
        {
            if (metadata.TryGetProperty("kernelspec", out var kernel) && 
                kernel.TryGetProperty("language", out var lang))
            {
                pack.Metadata["notebookLanguage"] = lang.GetString();
            }
        }
    }

    private static string GetFormatName(string ext, string fileName) => ext.ToLowerInvariant() switch
    {
        ".json" when fileName.Equals("package.json", StringComparison.OrdinalIgnoreCase) => "Node.js Package (package.json)",
        ".json" when fileName.Equals("tsconfig.json", StringComparison.OrdinalIgnoreCase) => "TypeScript Config (tsconfig.json)",
        ".json" when fileName.Equals("composer.json", StringComparison.OrdinalIgnoreCase) => "PHP Composer (composer.json)",
        ".json" => "JavaScript Object Notation (JSON)",
        ".jsonc" => "JSON with Comments (JSONC)",
        ".geojson" => "GeoJSON",
        ".topojson" => "TopoJSON",
        ".jsonl" or ".ndjson" => "Newline Delimited JSON",
        ".har" => "HTTP Archive (HAR)",
        ".ipynb" => "Jupyter Notebook",
        ".webmanifest" => "Web App Manifest",
        _ when fileName.EndsWith("rc") => "Configuration File (JSON)",
        _ => $"JSON ({ext})"
    };

    private class JsonStats
    {
        public int PropertyCount { get; set; }
        public int ArrayCount { get; set; }
        public int ObjectCount { get; set; }
        public int StringCount { get; set; }
        public int NumberCount { get; set; }
        public int BooleanCount { get; set; }
        public int NullCount { get; set; }
        public int MaxDepth { get; set; }
        public int MaxArrayLength { get; set; }
        public HashSet<string> UniqueKeys { get; } = new();

        public void Merge(JsonStats other)
        {
            PropertyCount += other.PropertyCount;
            ArrayCount += other.ArrayCount;
            ObjectCount += other.ObjectCount;
            StringCount += other.StringCount;
            NumberCount += other.NumberCount;
            BooleanCount += other.BooleanCount;
            NullCount += other.NullCount;
            MaxDepth = Math.Max(MaxDepth, other.MaxDepth);
            MaxArrayLength = Math.Max(MaxArrayLength, other.MaxArrayLength);
            foreach (var key in other.UniqueKeys)
                UniqueKeys.Add(key);
        }
    }
}
