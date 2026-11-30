using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace XRay.Mcp;

/// <summary>
/// Writes a small local record for each MCP tool call without recording file paths or contents.
/// Set XRAY_MCP_AUDIT_LOG=0 or false to disable it.
/// </summary>
internal static class McpUsageAudit
{
    private const long MaxLogBytes = 1024 * 1024;
    private static readonly object Sync = new();
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static async Task<string> RunAsync(
        string tool,
        IEnumerable<string?> inputPaths,
        Func<Task<string>> operation)
    {
        var elapsed = Stopwatch.StartNew();
        var outcome = "ok";

        try
        {
            var response = await operation();
            if (ContainsError(response))
                outcome = "error";

            return response;
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
            throw;
        }
        catch
        {
            outcome = "error";
            throw;
        }
        finally
        {
            elapsed.Stop();
            try
            {
                WriteEntry(tool, elapsed.ElapsedMilliseconds, outcome, inputPaths);
            }
            catch
            {
                // Audit logging must never interfere with an MCP tool call.
            }
        }
    }

    private static bool ContainsError(string response)
    {
        try
        {
            using var document = JsonDocument.Parse(response);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("error", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string[] GetExtensions(IEnumerable<string?> paths)
    {
        return paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetExtension(path))
            .Where(extension => !string.IsNullOrWhiteSpace(extension) && extension != ".*")
            .Select(extension => extension!.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(extension => extension, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void WriteEntry(string tool, long durationMs, string outcome, IEnumerable<string?> inputPaths)
    {
        if (IsDisabled())
            return;

        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
                return;

            var directory = Path.Combine(localAppData, "XRay");
            var logPath = Path.Combine(directory, "mcp-usage.jsonl");
            var extensions = GetExtensions(inputPaths);
            var entry = JsonSerializer.Serialize(new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                tool,
                durationMs,
                outcome,
                extensions
            });
            var line = entry + Environment.NewLine;
            var lineBytes = Utf8WithoutBom.GetByteCount(line);

            lock (Sync)
            {
                Directory.CreateDirectory(directory);
                if (File.Exists(logPath) && new FileInfo(logPath).Length + lineBytes > MaxLogBytes)
                {
                    var previousLog = logPath + ".1";
                    if (File.Exists(previousLog))
                        File.Delete(previousLog);
                    File.Move(logPath, previousLog);
                }

                File.AppendAllText(logPath, line, Utf8WithoutBom);
            }
        }
        catch
        {
            // Audit logging must never interfere with an MCP tool call.
        }
    }

    private static bool IsDisabled()
    {
        var value = Environment.GetEnvironmentVariable("XRAY_MCP_AUDIT_LOG");
        return string.Equals(value, "0", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
    }
}
