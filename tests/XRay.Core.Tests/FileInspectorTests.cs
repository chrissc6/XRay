namespace XRay.Core.Tests;

/// <summary>
/// Tests for FileInspector - the main orchestration class
/// </summary>
public class FileInspectorTests : IDisposable
{
    private readonly string _testDir;
    private readonly FileInspector _inspector;

    public FileInspectorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _inspector = new FileInspector();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Fact]
    public async Task InspectAsync_ShouldReturnErrorForNonExistentFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "nonexistent.txt");

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.Status.Should().Be("error");
        result.Errors.Should().ContainSingle(e => e.Contains("File not found"));
    }

    [Fact]
    public async Task InspectAsync_ShouldPopulateFileDetails()
    {
        // Arrange
        var content = "Test content";
        var filePath = Path.Combine(_testDir, "test.txt");
        await File.WriteAllTextAsync(filePath, content);

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.File.Path.Should().Be(filePath);
        result.File.FileName.Should().Be("test.txt");
        result.File.Extension.Should().Be(".txt");
        result.File.SizeBytes.Should().BeGreaterThan(0);
        result.File.Sha256.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task InspectAsync_ShouldCalculateSha256Hash()
    {
        // Arrange
        var content = "Hello, World!";
        var filePath = Path.Combine(_testDir, "hash.txt");
        await File.WriteAllTextAsync(filePath, content);

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.File.Sha256.Should().NotBeNullOrEmpty();
        result.File.Sha256.Should().HaveLength(64); // SHA-256 = 64 hex chars
    }

    [Fact]
    public async Task InspectAsync_ShouldDetectMimeType()
    {
        // Arrange
        var content = "Plain text content";
        var filePath = Path.Combine(_testDir, "detect.txt");
        await File.WriteAllTextAsync(filePath, content);

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.File.DetectedType.Should().NotBeNullOrEmpty();
        result.File.DetectedTypeConfidence.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public async Task InspectAsync_ShouldUseTextExtractorForTxtFiles()
    {
        // Arrange
        var content = "Line 1\nLine 2";
        var filePath = Path.Combine(_testDir, "text.txt");
        await File.WriteAllTextAsync(filePath, content);

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.Telemetry.ExtractorsUsed.Should().Contain("TextExtractor");
        result.Content.TextChunks.Should().HaveCountGreaterThan(0);
    }

    [Fact]
    public async Task InspectAsync_MetadataOnlyMode_ShouldNotExtractContent()
    {
        // Arrange
        var content = "Should not be extracted";
        var filePath = Path.Combine(_testDir, "metadata.txt");
        await File.WriteAllTextAsync(filePath, content);
        var options = new ExtractionOptions { Mode = ExtractionMode.Metadata };

        // Act
        var result = await _inspector.InspectAsync(filePath, options);

        // Assert
        result.Content.TextChunks.Should().BeEmpty();
        result.Telemetry.ExtractorsUsed.Should().Contain("MetadataOnly");
        result.File.FileName.Should().Be("metadata.txt");
        result.File.Sha256.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task InspectAsync_ShouldRecordTiming()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "timing.txt");
        await File.WriteAllTextAsync(filePath, "content");

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.Telemetry.TimingMs.Should().BeGreaterOrEqualTo(0);
    }

    [Fact]
    public async Task InspectAsync_ShouldHandleEmptyFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "empty.txt");
        await File.WriteAllTextAsync(filePath, "");

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.Status.Should().NotBe("error");
        result.File.SizeBytes.Should().Be(0);
    }

    [Fact]
    public async Task InspectAsync_ShouldHandleBinaryFiles()
    {
        // Arrange
        var data = new byte[] { 0x00, 0x01, 0x02, 0xFF, 0xFE, 0xFD };
        var filePath = Path.Combine(_testDir, "binary.dat");
        await File.WriteAllBytesAsync(filePath, data);

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.Telemetry.ExtractorsUsed.Should().Contain("ForensicExtractor");
        result.Analysis.HexPreview.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task InspectAsync_ShouldRespectCancellation()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "cancel.txt");
        await File.WriteAllTextAsync(filePath, "content");
        var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        var result = await _inspector.InspectAsync(filePath, null, cts.Token);
        
        // Should still return a pack, but may have limited content
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task InspectAsync_ShouldWarnForLargeFiles()
    {
        // Arrange
        var content = new string('X', 100_000);
        var filePath = Path.Combine(_testDir, "large.txt");
        await File.WriteAllTextAsync(filePath, content);
        var options = new ExtractionOptions { MaxBytes = 1_000 };

        // Act
        var result = await _inspector.InspectAsync(filePath, options);

        // Assert
        result.Warnings.Should().Contain(w => w.Contains("exceeds limit"));
    }

    [Fact]
    public async Task InspectAsync_ShouldSetCreatedAndModifiedDates()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "dates.txt");
        await File.WriteAllTextAsync(filePath, "content");

        // Act
        var result = await _inspector.InspectAsync(filePath);

        // Assert
        result.File.Created.Should().NotBeNull();
        result.File.Modified.Should().NotBeNull();
        result.File.Created.Should().BeBefore(DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task InspectAsync_FullMode_ShouldExtractEverything()
    {
        // Arrange
        var content = "Full extraction test";
        var filePath = Path.Combine(_testDir, "full.txt");
        await File.WriteAllTextAsync(filePath, content);
        var options = new ExtractionOptions { Mode = ExtractionMode.Full };

        // Act
        var result = await _inspector.InspectAsync(filePath, options);

        // Assert
        result.Content.TextChunks.Should().NotBeEmpty();
        result.Telemetry.ExtractorsUsed.Should().NotBeEmpty();
    }

    [Fact]
    public async Task InspectAsync_ForensicMode_ShouldRunForensicExtractor()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "forensic.txt");
        await File.WriteAllTextAsync(filePath, "forensic test");
        var options = new ExtractionOptions { Mode = ExtractionMode.Forensic };

        // Act
        var result = await _inspector.InspectAsync(filePath, options);

        // Assert
        result.Telemetry.ExtractorsUsed.Should().Contain("ForensicExtractor");
        result.Analysis.HexPreview.Should().NotBeNullOrEmpty();
    }
}
