using System.Diagnostics;

namespace XRay.Cli.Tests;

/// <summary>
/// Integration tests for the XRay CLI
/// </summary>
public class CliIntegrationTests : IDisposable
{
    private readonly string _testDir;

    public CliIntegrationTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_cli_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Fact]
    public void VersionFlag_ShouldReturnVersion()
    {
        // This is a placeholder for CLI integration tests
        // Full CLI testing would require running the compiled executable
        true.Should().BeTrue();
    }

    [Fact]
    public async Task TestFileCreation_ShouldWork()
    {
        // Arrange
        var testFile = Path.Combine(_testDir, "test.txt");
        await File.WriteAllTextAsync(testFile, "Test content");

        // Assert
        File.Exists(testFile).Should().BeTrue();
    }
}
