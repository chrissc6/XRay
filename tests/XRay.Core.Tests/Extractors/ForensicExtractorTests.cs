namespace XRay.Core.Tests.Extractors;

/// <summary>
/// Tests for ForensicExtractor - the fallback extractor
/// </summary>
public class ForensicExtractorTests : IDisposable
{
    private readonly string _testDir;
    private readonly ForensicExtractor _extractor;

    public ForensicExtractorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _extractor = new ForensicExtractor();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Fact]
    public void CanHandle_ShouldAlwaysReturnTrue()
    {
        // Forensic extractor handles everything
        _extractor.CanHandle("anything.xyz", "").Should().BeTrue();
        _extractor.CanHandle("file.bin", "application/octet-stream").Should().BeTrue();
        _extractor.CanHandle("", "").Should().BeTrue();
    }

    [Fact]
    public async Task ExtractAsync_ShouldExtractHexPreview()
    {
        // Arrange
        var data = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x00, 0x00 }; // ZIP signature
        var filePath = Path.Combine(_testDir, "test.bin");
        await File.WriteAllBytesAsync(filePath, data);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Analysis.HexPreview.Should().NotBeNullOrEmpty();
        pack.Analysis.HexPreview.Should().StartWith("50 4B 03 04");
    }

    [Fact]
    public async Task ExtractAsync_ShouldDetectFileSignature()
    {
        // Arrange - PDF signature
        var data = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }; // %PDF-
        var filePath = Path.Combine(_testDir, "fake.bin");
        await File.WriteAllBytesAsync(filePath, data);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Analysis.FileSignature.Should().StartWith("25504446");
        pack.Metadata.Should().ContainKey("signatureMatch");
        pack.Metadata["signatureMatch"]?.ToString().Should().Contain("PDF");
    }

    [Fact]
    public async Task ExtractAsync_ShouldExtractStrings()
    {
        // Arrange
        var textPart = System.Text.Encoding.ASCII.GetBytes("Hello World Test String");
        var binaryPart = new byte[] { 0x00, 0x01, 0x02, 0xFF, 0xFE };
        var data = textPart.Concat(binaryPart).Concat(textPart).ToArray();
        var filePath = Path.Combine(_testDir, "mixed.bin");
        await File.WriteAllBytesAsync(filePath, data);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Analysis.StringsPreview.Should().NotBeEmpty();
        pack.Analysis.StringsPreview.Should().Contain(s => s.Contains("Hello") || s.Contains("Test"));
    }

    [Fact]
    public async Task ExtractAsync_ShouldHandleEmptyFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "empty.bin");
        await File.WriteAllBytesAsync(filePath, Array.Empty<byte>());
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_ShouldDetectZipSignature()
    {
        // Arrange
        var data = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00 };
        var filePath = Path.Combine(_testDir, "test.dat");
        await File.WriteAllBytesAsync(filePath, data);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Metadata.Should().ContainKey("signatureMatch");
        pack.Metadata["signatureMatch"]?.ToString().Should().Contain("ZIP");
    }

    [Fact]
    public async Task ExtractAsync_ShouldDetectJpegSignature()
    {
        // Arrange
        var data = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 };
        var filePath = Path.Combine(_testDir, "fake.jpg");
        await File.WriteAllBytesAsync(filePath, data);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Metadata.Should().ContainKey("signatureMatch");
        pack.Metadata["signatureMatch"]?.ToString().Should().Contain("JPEG");
    }

    [Fact]
    public void Name_ShouldReturnForensicExtractor()
    {
        _extractor.Name.Should().Be("ForensicExtractor");
    }

    [Fact]
    public void Priority_ShouldBeHighest()
    {
        // Highest number = lowest priority (runs last)
        _extractor.Priority.Should().Be(1000);
    }
}
