using System.Text.Json;
using System.Text.Json.Serialization;
using XRay.Core.Models;

namespace XRay.Core.Configuration;

/// <summary>
/// XRay configuration that can be loaded from xray.config.json
/// </summary>
public class XRayConfig
{
    private static readonly string[] ConfigFileNames = { "xray.config.json", ".xrayrc", ".xrayrc.json" };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    /// <summary>
    /// Default output format (text, json, md, qa, rag, jsonl)
    /// </summary>
    [JsonPropertyName("outputFormat")]
    public string? OutputFormat { get; set; }

    /// <summary>
    /// Default extraction mode
    /// </summary>
    [JsonPropertyName("mode")]
    public ExtractionMode? Mode { get; set; }

    /// <summary>
    /// Whether to pretty-print JSON output by default
    /// </summary>
    [JsonPropertyName("prettyPrint")]
    public bool? PrettyPrint { get; set; }

    /// <summary>
    /// Enable OCR by default
    /// </summary>
    [JsonPropertyName("enableOcr")]
    public bool? EnableOcr { get; set; }

    /// <summary>
    /// Path to Tesseract tessdata folder (overrides XRAY_TESSDATA env var)
    /// </summary>
    [JsonPropertyName("tessdataPath")]
    public string? TessdataPath { get; set; }

    /// <summary>
    /// Cache settings
    /// </summary>
    [JsonPropertyName("cache")]
    public CacheConfig? Cache { get; set; }

    /// <summary>
    /// Extraction limits
    /// </summary>
    [JsonPropertyName("limits")]
    public LimitsConfig? Limits { get; set; }

    /// <summary>
    /// File patterns to always exclude
    /// </summary>
    [JsonPropertyName("excludePatterns")]
    public List<string>? ExcludePatterns { get; set; }

    /// <summary>
    /// Custom extractor settings
    /// </summary>
    [JsonPropertyName("extractors")]
    public Dictionary<string, Dictionary<string, object>>? Extractors { get; set; }

    /// <summary>
    /// Loads configuration from the current directory, walking up to find a config file.
    /// Falls back to user home directory, then system defaults.
    /// </summary>
    public static XRayConfig Load(string? startDirectory = null)
    {
        startDirectory ??= Directory.GetCurrentDirectory();

        // 1. Walk up from current directory looking for config
        var config = FindAndLoadConfig(startDirectory);
        if (config != null) return config;

        // 2. Check user home directory
        var homeDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        config = LoadFromDirectory(homeDir);
        if (config != null) return config;

        // 3. Check XDG config directory (Linux/Mac)
        var xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
            ?? Path.Combine(homeDir, ".config");
        var xrayConfigDir = Path.Combine(xdgConfig, "xray");
        if (Directory.Exists(xrayConfigDir))
        {
            config = LoadFromDirectory(xrayConfigDir);
            if (config != null) return config;
        }

        // 4. Check Windows AppData
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var windowsConfigDir = Path.Combine(appData, "XRay");
        if (Directory.Exists(windowsConfigDir))
        {
            config = LoadFromDirectory(windowsConfigDir);
            if (config != null) return config;
        }

        // 5. Return default config
        return CreateDefault();
    }

    /// <summary>
    /// Load config from a specific file path
    /// </summary>
    public static XRayConfig LoadFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Configuration file not found: {filePath}");

        var json = File.ReadAllText(filePath);
        return JsonSerializer.Deserialize<XRayConfig>(json, JsonOptions) ?? CreateDefault();
    }

    /// <summary>
    /// Save configuration to a file
    /// </summary>
    public void Save(string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    /// <summary>
    /// Creates a default configuration
    /// </summary>
    public static XRayConfig CreateDefault()
    {
        return new XRayConfig
        {
            OutputFormat = "text",
            Mode = ExtractionMode.Summary,
            PrettyPrint = false,
            EnableOcr = false,
            Cache = new CacheConfig
            {
                Enabled = true,
                MaxAgeDays = 7
            },
            Limits = new LimitsConfig
            {
                MaxBytes = 100 * 1024 * 1024,
                TimeoutMs = 30000,
                MaxTableRows = 1000,
                MaxTextChunks = 1000,
                MaxEmbedded = 100,
                ZipMaxFiles = 1000,
                ZipMaxTotalBytes = 500 * 1024 * 1024,
                MaxDepth = 5
            },
            ExcludePatterns = new List<string>
            {
                "**/node_modules/**",
                "**/.git/**",
                "**/bin/**",
                "**/obj/**"
            }
        };
    }

    /// <summary>
    /// Generates a sample configuration file
    /// </summary>
    public static string GenerateSampleConfig()
    {
        var sample = CreateDefault();
        sample.TessdataPath = "/usr/share/tesseract-ocr/4.00/tessdata";
        sample.Extractors = new Dictionary<string, Dictionary<string, object>>
        {
            ["excel"] = new() { ["firstRowAsHeader"] = true },
            ["csv"] = new() { ["delimiter"] = "," }
        };
        return JsonSerializer.Serialize(sample, JsonOptions);
    }

    /// <summary>
    /// Apply configuration to ExtractionOptions
    /// </summary>
    public ExtractionOptions ToExtractionOptions()
    {
        var options = new ExtractionOptions();

        if (Mode.HasValue)
            options.Mode = Mode.Value;

        if (Limits != null)
        {
            if (Limits.MaxBytes.HasValue)
                options.MaxBytes = Limits.MaxBytes.Value;
            if (Limits.TimeoutMs.HasValue)
                options.TimeoutMs = Limits.TimeoutMs.Value;
            if (Limits.MaxTableRows.HasValue)
                options.MaxTableRows = Limits.MaxTableRows.Value;
            if (Limits.MaxTextChunks.HasValue)
                options.MaxTextChunks = Limits.MaxTextChunks.Value;
            if (Limits.MaxEmbedded.HasValue)
                options.MaxEmbedded = Limits.MaxEmbedded.Value;
            if (Limits.ZipMaxFiles.HasValue)
                options.ZipMaxFiles = Limits.ZipMaxFiles.Value;
            if (Limits.ZipMaxTotalBytes.HasValue)
                options.ZipMaxTotalBytes = Limits.ZipMaxTotalBytes.Value;
            if (Limits.MaxDepth.HasValue)
                options.MaxDepth = Limits.MaxDepth.Value;
        }

        return options;
    }

    private static XRayConfig? FindAndLoadConfig(string startDirectory)
    {
        var current = new DirectoryInfo(startDirectory);
        while (current != null)
        {
            var config = LoadFromDirectory(current.FullName);
            if (config != null) return config;
            current = current.Parent;
        }
        return null;
    }

    private static XRayConfig? LoadFromDirectory(string directory)
    {
        foreach (var fileName in ConfigFileNames)
        {
            var filePath = Path.Combine(directory, fileName);
            if (File.Exists(filePath))
            {
                try
                {
                    return LoadFromFile(filePath);
                }
                catch
                {
                    // Invalid config file, continue searching
                }
            }
        }
        return null;
    }
}

/// <summary>
/// Cache configuration settings
/// </summary>
public class CacheConfig
{
    /// <summary>
    /// Whether caching is enabled
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Custom cache directory (overrides default)
    /// </summary>
    [JsonPropertyName("directory")]
    public string? Directory { get; set; }

    /// <summary>
    /// Maximum age of cached entries in days
    /// </summary>
    [JsonPropertyName("maxAgeDays")]
    public int MaxAgeDays { get; set; } = 7;
}

/// <summary>
/// Extraction limit settings
/// </summary>
public class LimitsConfig
{
    /// <summary>
    /// Maximum bytes to read from a file
    /// </summary>
    [JsonPropertyName("maxBytes")]
    public long? MaxBytes { get; set; }

    /// <summary>
    /// Timeout per extractor in milliseconds
    /// </summary>
    [JsonPropertyName("timeoutMs")]
    public int? TimeoutMs { get; set; }

    /// <summary>
    /// Maximum rows per table
    /// </summary>
    [JsonPropertyName("maxTableRows")]
    public int? MaxTableRows { get; set; }

    /// <summary>
    /// Maximum text chunks to include
    /// </summary>
    [JsonPropertyName("maxTextChunks")]
    public int? MaxTextChunks { get; set; }

    /// <summary>
    /// Maximum embedded files to extract
    /// </summary>
    [JsonPropertyName("maxEmbedded")]
    public int? MaxEmbedded { get; set; }

    /// <summary>
    /// Maximum files to extract from archives
    /// </summary>
    [JsonPropertyName("zipMaxFiles")]
    public int? ZipMaxFiles { get; set; }

    /// <summary>
    /// Maximum total bytes from archives
    /// </summary>
    [JsonPropertyName("zipMaxTotalBytes")]
    public long? ZipMaxTotalBytes { get; set; }

    /// <summary>
    /// Maximum recursion depth for nested containers
    /// </summary>
    [JsonPropertyName("maxDepth")]
    public int? MaxDepth { get; set; }
}
