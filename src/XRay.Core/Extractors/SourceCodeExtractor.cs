using System.Text;
using System.Text.RegularExpressions;
using XRay.Core.Models;

namespace XRay.Core.Extractors;

/// <summary>
/// Extracts structure and insights from source code files
/// </summary>
public class SourceCodeExtractor : IExtractor
{
    public string Name => "SourceCodeExtractor";
    public int Priority => 19; // After HTML

    private static readonly Dictionary<string, LanguageInfo> SupportedLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        // C-family
        { ".cs", new("C#", "//", "/*", "*/", new[] { "class", "interface", "struct", "enum", "record", "namespace" }) },
        { ".java", new("Java", "//", "/*", "*/", new[] { "class", "interface", "enum", "@interface" }) },
        { ".kt", new("Kotlin", "//", "/*", "*/", new[] { "class", "interface", "object", "fun" }) },
        { ".c", new("C", "//", "/*", "*/", new[] { "struct", "enum", "typedef" }) },
        { ".h", new("C/C++ Header", "//", "/*", "*/", new[] { "struct", "class", "typedef", "#define" }) },
        { ".cpp", new("C++", "//", "/*", "*/", new[] { "class", "struct", "namespace", "template" }) },
        { ".hpp", new("C++ Header", "//", "/*", "*/", new[] { "class", "struct", "namespace" }) },
        
        // JavaScript/TypeScript
        { ".js", new("JavaScript", "//", "/*", "*/", new[] { "function", "class", "const", "let", "var" }) },
        { ".jsx", new("React JSX", "//", "/*", "*/", new[] { "function", "class", "const", "export" }) },
        { ".ts", new("TypeScript", "//", "/*", "*/", new[] { "function", "class", "interface", "type", "enum" }) },
        { ".tsx", new("React TSX", "//", "/*", "*/", new[] { "function", "class", "interface", "type" }) },
        { ".mjs", new("ES Module", "//", "/*", "*/", new[] { "export", "import", "function", "class" }) },
        
        // Python
        { ".py", new("Python", "#", "\"\"\"", "\"\"\"", new[] { "def", "class", "async def" }) },
        { ".pyw", new("Python (Windows)", "#", "\"\"\"", "\"\"\"", new[] { "def", "class" }) },
        { ".pyi", new("Python Stub", "#", "\"\"\"", "\"\"\"", new[] { "def", "class" }) },
        
        // Ruby
        { ".rb", new("Ruby", "#", "=begin", "=end", new[] { "def", "class", "module" }) },
        { ".rake", new("Rake", "#", "=begin", "=end", new[] { "task", "namespace" }) },
        
        // Go
        { ".go", new("Go", "//", "/*", "*/", new[] { "func", "type", "interface", "struct" }) },
        
        // Rust
        { ".rs", new("Rust", "//", "/*", "*/", new[] { "fn", "struct", "enum", "trait", "impl", "mod" }) },
        
        // Swift
        { ".swift", new("Swift", "//", "/*", "*/", new[] { "func", "class", "struct", "enum", "protocol" }) },
        
        // PHP
        { ".php", new("PHP", "//", "/*", "*/", new[] { "function", "class", "interface", "trait" }) },
        
        // Shell
        { ".sh", new("Shell Script", "#", null, null, new[] { "function" }) },
        { ".bash", new("Bash Script", "#", null, null, new[] { "function" }) },
        { ".zsh", new("Zsh Script", "#", null, null, new[] { "function" }) },
        { ".ps1", new("PowerShell", "#", "<#", "#>", new[] { "function", "class" }) },
        { ".psm1", new("PowerShell Module", "#", "<#", "#>", new[] { "function", "class" }) },
        
        // SQL
        { ".sql", new("SQL", "--", "/*", "*/", new[] { "CREATE", "ALTER", "SELECT", "INSERT" }) },
        
        // Scala
        { ".scala", new("Scala", "//", "/*", "*/", new[] { "def", "class", "trait", "object" }) },
        
        // R
        { ".r", new("R", "#", null, null, new[] { "function" }) },
        
        // Lua
        { ".lua", new("Lua", "--", "--[[", "]]", new[] { "function", "local function" }) },
        
        // Perl
        { ".pl", new("Perl", "#", "=pod", "=cut", new[] { "sub", "package" }) },
        { ".pm", new("Perl Module", "#", "=pod", "=cut", new[] { "sub", "package" }) },
        
        // Haskell
        { ".hs", new("Haskell", "--", "{-", "-}", new[] { "data", "type", "class", "instance" }) },
        
        // Elixir
        { ".ex", new("Elixir", "#", "@doc", null, new[] { "def", "defp", "defmodule" }) },
        { ".exs", new("Elixir Script", "#", "@doc", null, new[] { "def", "defp" }) },
        
        // Dart
        { ".dart", new("Dart", "//", "/*", "*/", new[] { "class", "void", "Future" }) },
        
        // Groovy
        { ".groovy", new("Groovy", "//", "/*", "*/", new[] { "def", "class", "interface" }) },
        
        // Visual Basic
        { ".vb", new("Visual Basic", "'", null, null, new[] { "Sub", "Function", "Class", "Module" }) },
    };

    public bool CanHandle(string filePath, string detectedMimeType)
    {
        var ext = Path.GetExtension(filePath);
        return SupportedLanguages.ContainsKey(ext);
    }

    public async Task ExtractAsync(string filePath, EvidencePack pack, ExtractionOptions options, CancellationToken cancellationToken = default)
    {
        await Task.Run(() =>
        {
            try
            {
                var ext = Path.GetExtension(filePath).ToLowerInvariant();
                var langInfo = SupportedLanguages[ext];

                pack.Metadata["format"] = $"{langInfo.Name} Source Code";
                pack.Metadata["language"] = langInfo.Name;

                var content = File.ReadAllText(filePath);
                var lines = content.Split('\n');

                // Basic metrics
                pack.Metadata["totalLines"] = lines.Length;
                pack.Metadata["blankLines"] = lines.Count(l => string.IsNullOrWhiteSpace(l));

                // Count comments
                var commentMetrics = CountComments(content, langInfo);
                pack.Metadata["commentLines"] = commentMetrics.CommentLines;
                pack.Metadata["codeLines"] = lines.Length - commentMetrics.CommentLines - (int)pack.Metadata["blankLines"]!;

                // Extract imports/includes
                var imports = ExtractImports(content, ext, langInfo);
                if (imports.Count > 0)
                {
                    pack.Metadata["importCount"] = imports.Count;
                    if (imports.Count <= 50)
                        pack.Metadata["imports"] = imports;
                }

                // Extract declarations
                var declarations = ExtractDeclarations(content, langInfo);
                if (declarations.Count > 0)
                {
                    pack.Metadata["declarationCount"] = declarations.Count;
                    pack.Metadata["declarations"] = declarations.Take(50).ToList();
                }

                // Extract TODO/FIXME comments
                var todos = ExtractTodos(content);
                if (todos.Count > 0)
                {
                    pack.Metadata["todoCount"] = todos.Count;
                    pack.Metadata["todos"] = todos.Take(20).ToList();
                }

                // Complexity indicators
                var complexity = AnalyzeComplexity(content, langInfo);
                pack.Metadata["cyclomaticIndicators"] = complexity;

                // Extract string literals (potential text content)
                var strings = ExtractStringLiterals(content);
                if (strings.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n", strings.Take(100)),
                        Location = new ChunkLocation { Section = "string_literals" }
                    });
                }

                // Extract doc comments
                var docComments = ExtractDocComments(content, langInfo);
                if (docComments.Count > 0)
                {
                    pack.Content.TextChunks.Add(new TextChunk
                    {
                        Text = string.Join("\n\n", docComments.Take(30)),
                        Location = new ChunkLocation { Section = "documentation" }
                    });
                }

                // Detect patterns
                DetectPatterns(content, ext, pack);
            }
            catch (Exception ex)
            {
                pack.Errors.Add($"SourceCodeExtractor failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static CommentMetrics CountComments(string content, LanguageInfo langInfo)
    {
        var metrics = new CommentMetrics();
        var lines = content.Split('\n');
        var inMultiLine = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            if (inMultiLine)
            {
                metrics.CommentLines++;
                if (langInfo.MultiLineEnd != null && trimmed.Contains(langInfo.MultiLineEnd))
                    inMultiLine = false;
                continue;
            }

            if (langInfo.SingleLine != null && trimmed.StartsWith(langInfo.SingleLine))
            {
                metrics.CommentLines++;
                continue;
            }

            if (langInfo.MultiLineStart != null && trimmed.Contains(langInfo.MultiLineStart))
            {
                metrics.CommentLines++;
                if (langInfo.MultiLineEnd == null || !trimmed.Contains(langInfo.MultiLineEnd))
                    inMultiLine = true;
            }
        }

        return metrics;
    }

    private static List<string> ExtractImports(string content, string ext, LanguageInfo langInfo)
    {
        var imports = new List<string>();

        // Language-specific import patterns
        var patterns = ext switch
        {
            ".cs" => new[] { @"using\s+(?:static\s+)?([A-Za-z][\w.]*);", @"using\s+(\w+)\s*=" },
            ".java" => new[] { @"import\s+(?:static\s+)?([A-Za-z][\w.]*(?:\.\*)?);?" },
            ".py" or ".pyw" or ".pyi" => new[] { @"^import\s+(\S+)", @"^from\s+(\S+)\s+import" },
            ".js" or ".jsx" or ".ts" or ".tsx" or ".mjs" => new[] { @"import\s+.*?from\s+['""]([^'""]+)['""]", @"require\(['""]([^'""]+)['""]\)" },
            ".go" => new[] { @"import\s+(?:\(\s*)?""([^""]+)""" },
            ".rs" => new[] { @"use\s+([A-Za-z][\w:]*);", @"extern\s+crate\s+(\w+)" },
            ".rb" or ".rake" => new[] { @"require\s+['""]([^'""]+)['""]", @"require_relative\s+['""]([^'""]+)['""]" },
            ".php" => new[] { @"use\s+([A-Za-z\\][\w\\]*);", @"require(?:_once)?\s+['""]([^'""]+)['""]" },
            ".swift" => new[] { @"import\s+(\w+)" },
            ".kt" => new[] { @"import\s+([A-Za-z][\w.]*)" },
            ".scala" => new[] { @"import\s+([A-Za-z][\w.{}_,\s]*)" },
            ".c" or ".cpp" or ".h" or ".hpp" => new[] { @"#include\s*[<""]([^>""]+)[>""]" },
            _ => Array.Empty<string>()
        };

        foreach (var pattern in patterns)
        {
            var matches = Regex.Matches(content, pattern, RegexOptions.Multiline);
            foreach (Match match in matches)
            {
                var import = match.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(import) && !imports.Contains(import))
                    imports.Add(import);
            }
        }

        return imports;
    }

    private static List<string> ExtractDeclarations(string content, LanguageInfo langInfo)
    {
        var declarations = new List<string>();

        foreach (var keyword in langInfo.DeclarationKeywords)
        {
            // Build pattern for declaration
            var pattern = keyword switch
            {
                "class" or "interface" or "struct" or "enum" or "trait" or "protocol" => 
                    $@"\b{keyword}\s+(\w+)",
                "function" or "func" or "def" or "fn" or "sub" => 
                    $@"\b{keyword}\s+(\w+)\s*\(",
                "const" or "let" or "var" => 
                    $@"\b{keyword}\s+(\w+)\s*[=:]",
                "namespace" or "module" or "package" => 
                    $@"\b{keyword}\s+([\w.]+)",
                "#define" => 
                    $@"#define\s+(\w+)",
                _ => $@"\b{keyword}\s+(\w+)"
            };

            var matches = Regex.Matches(content, pattern, RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                var name = match.Groups[1].Value;
                var decl = $"{keyword} {name}";
                if (!declarations.Contains(decl))
                    declarations.Add(decl);
            }
        }

        return declarations;
    }

    private static List<string> ExtractTodos(string content)
    {
        var todos = new List<string>();
        var pattern = @"(?://|#|--|/\*|\*)\s*(?:TODO|FIXME|HACK|XXX|BUG|NOTE):\s*(.+?)(?:\*/|\n|$)";

        var matches = Regex.Matches(content, pattern, RegexOptions.IgnoreCase);
        foreach (Match match in matches)
        {
            var todo = match.Value.Trim();
            if (todo.Length > 200)
                todo = todo[..200] + "...";
            todos.Add(todo);
        }

        return todos;
    }

    private static Dictionary<string, int> AnalyzeComplexity(string content, LanguageInfo langInfo)
    {
        var indicators = new Dictionary<string, int>();

        // Control flow keywords that increase complexity
        var patterns = new Dictionary<string, string>
        {
            { "if_statements", @"\bif\s*\(" },
            { "else_branches", @"\belse\b" },
            { "loops", @"\b(for|while|foreach|do)\s*[\(\{]" },
            { "switch_cases", @"\b(switch|case)\b" },
            { "try_catch", @"\b(try|catch|except)\b" },
            { "ternary_operators", @"\?[^?:]+:" },
            { "logical_operators", @"(\&\&|\|\|)" },
            { "nested_functions", @"=>\s*\{|function\s*\(" }
        };

        foreach (var (name, pattern) in patterns)
        {
            var count = Regex.Matches(content, pattern, RegexOptions.IgnoreCase).Count;
            if (count > 0)
                indicators[name] = count;
        }

        return indicators;
    }

    private static List<string> ExtractStringLiterals(string content)
    {
        var strings = new List<string>();

        // Match quoted strings (simplified, doesn't handle all escape sequences)
        var patterns = new[]
        {
            @"""([^""\\]*(?:\\.[^""\\]*)*)""", // Double quotes
            @"'([^'\\]*(?:\\.[^'\\]*)*)'",     // Single quotes (for languages that use them)
            @"`([^`]*)`"                         // Template literals
        };

        foreach (var pattern in patterns)
        {
            var matches = Regex.Matches(content, pattern);
            foreach (Match match in matches)
            {
                var str = match.Groups[1].Value;
                // Only include meaningful strings
                if (str.Length > 5 && str.Length < 500 && 
                    !Regex.IsMatch(str, @"^[\s\W]*$") &&
                    !str.StartsWith("http") &&
                    !Regex.IsMatch(str, @"^\d+$"))
                {
                    strings.Add(str);
                }
            }
        }

        return strings.Distinct().Take(100).ToList();
    }

    private static List<string> ExtractDocComments(string content, LanguageInfo langInfo)
    {
        var docComments = new List<string>();

        // Language-specific doc comment patterns
        var patterns = langInfo.Name switch
        {
            "C#" => new[] { @"///\s*<summary>([\s\S]*?)</summary>", @"///\s*(.+)" },
            "Java" or "JavaScript" or "TypeScript" => new[] { @"/\*\*([\s\S]*?)\*/", @"//\s*@\w+\s+(.+)" },
            "Python" => new[] { "\"\"\"([\\s\\S]*?)\"\"\"", "'''([\\s\\S]*?)'''" },
            "Ruby" => new[] { @"=begin([\s\S]*?)=end", @"#\s*@\w+\s+(.+)" },
            "Rust" => new[] { @"///\s*(.+)", @"//!\s*(.+)" },
            "Go" => new[] { @"//\s*(\w+\s+.+)" },
            _ => Array.Empty<string>()
        };

        foreach (var pattern in patterns)
        {
            var matches = Regex.Matches(content, pattern);
            foreach (Match match in matches)
            {
                var comment = match.Groups[1].Value.Trim();
                // Clean up XML/HTML tags
                comment = Regex.Replace(comment, @"<[^>]+>", " ");
                comment = Regex.Replace(comment, @"\*", " ");
                comment = Regex.Replace(comment, @"\s+", " ").Trim();

                if (comment.Length > 10)
                    docComments.Add(comment);
            }
        }

        return docComments;
    }

    private static void DetectPatterns(string content, string ext, EvidencePack pack)
    {
        var patterns = new List<string>();

        // Design patterns
        if (Regex.IsMatch(content, @"class\s+\w+Singleton|getInstance\(\)|private\s+static\s+\w+\s+instance"))
            patterns.Add("Singleton");
        if (Regex.IsMatch(content, @"class\s+\w+Factory|createInstance|Factory\s*[<{]"))
            patterns.Add("Factory");
        if (Regex.IsMatch(content, @"Observer|addEventListener|subscribe\(|on\w+\s*\("))
            patterns.Add("Observer/Event");
        if (Regex.IsMatch(content, @"Builder|\.build\(\)|with\w+\s*\("))
            patterns.Add("Builder");
        if (Regex.IsMatch(content, @"Adapter|implements.*Adapter"))
            patterns.Add("Adapter");

        // Architectural patterns
        if (Regex.IsMatch(content, @"Controller|@Controller|Route|router"))
            patterns.Add("MVC/Controller");
        if (Regex.IsMatch(content, @"Repository|@Repository|IRepository"))
            patterns.Add("Repository");
        if (Regex.IsMatch(content, @"Service|@Service|IService"))
            patterns.Add("Service Layer");
        if (Regex.IsMatch(content, @"async\s+|await\s+|Promise|Task<|Future<"))
            patterns.Add("Async/Await");

        // Testing patterns
        if (Regex.IsMatch(content, @"\[Test\]|\[Fact\]|@Test|describe\(|it\(|test\("))
            patterns.Add("Unit Tests");
        if (Regex.IsMatch(content, @"Mock|Stub|Fake|@Mock"))
            patterns.Add("Mocking");

        if (patterns.Count > 0)
            pack.Metadata["detectedPatterns"] = patterns;
    }

    private record LanguageInfo(
        string Name,
        string? SingleLine,
        string? MultiLineStart,
        string? MultiLineEnd,
        string[] DeclarationKeywords
    );

    private class CommentMetrics
    {
        public int CommentLines { get; set; }
    }
}
