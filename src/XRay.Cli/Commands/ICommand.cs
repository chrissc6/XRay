using System.Text.Json;

namespace XRay.Cli.Commands;

/// <summary>
/// Interface for CLI commands
/// </summary>
public interface ICommand
{
    /// <summary>
    /// Execute the command
    /// </summary>
    Task<int> ExecuteAsync(ParsedArgs args, JsonSerializerOptions jsonOptions);
}
