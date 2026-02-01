namespace XRay.Cli.Commands;

/// <summary>
/// Provides console symbols with ASCII fallbacks for Windows terminals that don't support Unicode.
/// </summary>
public static class ConsoleSymbols
{
    private static readonly bool _supportsUnicode = DetectUnicodeSupport();

    /// <summary>
    /// Checkmark: ✓ or [OK]
    /// </summary>
    public static string Checkmark => _supportsUnicode ? "✓" : "[OK]";

    /// <summary>
    /// Cross/X mark: ✗ or [X]
    /// </summary>
    public static string Cross => _supportsUnicode ? "✗" : "[X]";

    /// <summary>
    /// Warning: ⚠ or [!]
    /// </summary>
    public static string Warning => _supportsUnicode ? "⚠" : "[!]";

    /// <summary>
    /// Arrow right: → or ->
    /// </summary>
    public static string Arrow => _supportsUnicode ? "→" : "->";

    /// <summary>
    /// Bullet point: • or *
    /// </summary>
    public static string Bullet => _supportsUnicode ? "•" : "*";

    /// <summary>
    /// Info: ℹ or [i]
    /// </summary>
    public static string Info => _supportsUnicode ? "ℹ" : "[i]";

    /// <summary>
    /// Folder: 📁 or [D]
    /// </summary>
    public static string Folder => _supportsUnicode ? "📁" : "[D]";

    /// <summary>
    /// File: 📄 or [F]
    /// </summary>
    public static string File => _supportsUnicode ? "📄" : "[F]";

    /// <summary>
    /// Refresh/sync: 🔄 or [~]
    /// </summary>
    public static string Refresh => _supportsUnicode ? "🔄" : "[~]";

    /// <summary>
    /// Detects whether the current terminal supports Unicode output.
    /// </summary>
    private static bool DetectUnicodeSupport()
    {
        // Check for common indicators of Unicode support
        
        // Environment variable overrides
        var forceAscii = Environment.GetEnvironmentVariable("XRAY_ASCII");
        if (!string.IsNullOrEmpty(forceAscii) && (forceAscii == "1" || forceAscii.Equals("true", StringComparison.OrdinalIgnoreCase)))
            return false;

        var forceUnicode = Environment.GetEnvironmentVariable("XRAY_UNICODE");
        if (!string.IsNullOrEmpty(forceUnicode) && (forceUnicode == "1" || forceUnicode.Equals("true", StringComparison.OrdinalIgnoreCase)))
            return true;

        // Windows Terminal, VS Code, and modern terminals set WT_SESSION or TERM_PROGRAM
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")))
            return true;

        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TERM_PROGRAM")))
            return true;

        // ConEmu and similar
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ConEmuANSI")))
            return true;

        // Check TERM variable (common on Unix, also set in some Windows terminals)
        var term = Environment.GetEnvironmentVariable("TERM");
        if (!string.IsNullOrEmpty(term) && term != "dumb")
            return true;

        // On Windows, check if we're in a legacy console
        if (OperatingSystem.IsWindows())
        {
            // If stdout is redirected (piping to file/another process), assume UTF-8 is fine
            if (Console.IsOutputRedirected)
                return true;

            // Check console output code page - 65001 is UTF-8
            try
            {
                if (Console.OutputEncoding.CodePage == 65001)
                    return true;
            }
            catch
            {
                // Ignore errors reading console state
            }

            // Legacy Windows console (cmd.exe without UTF-8) - use ASCII
            return false;
        }

        // Unix/Mac typically support Unicode
        return true;
    }

    /// <summary>
    /// Returns whether Unicode is supported in the current terminal.
    /// </summary>
    public static bool SupportsUnicode => _supportsUnicode;
}
