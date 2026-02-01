namespace XRay.Core.Tests.Extractors;

/// <summary>
/// Tests for ImageExtractor
/// </summary>
public class ImageExtractorTests : IDisposable
{
    private readonly string _testDir;
    private readonly ImageExtractor _extractor;

    public ImageExtractorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _extractor = new ImageExtractor();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Theory]
    [InlineData(".jpg", true)]
    [InlineData(".jpeg", true)]
    [InlineData(".png", true)]
    [InlineData(".gif", true)]
    [InlineData(".bmp", true)]
    [InlineData(".tiff", true)]
    [InlineData(".webp", true)]
    [InlineData(".txt", false)]
    [InlineData(".pdf", false)]
    [InlineData(".xlsx", false)]
    public void CanHandle_ShouldReturnCorrectResult(string extension, bool expected)
    {
        var result = _extractor.CanHandle($"image{extension}", "");
        result.Should().Be(expected);
    }

    [Fact]
    public void CanHandle_ShouldMatchImageMimeTypes()
    {
        _extractor.CanHandle("file.dat", "image/jpeg").Should().BeTrue();
        _extractor.CanHandle("file.dat", "image/png").Should().BeTrue();
        _extractor.CanHandle("file.dat", "image/gif").Should().BeTrue();
    }

    [Fact]
    public async Task ExtractAsync_ShouldHandleInvalidImageGracefully()
    {
        // Arrange - Create a fake "image" that's not really an image
        var filePath = Path.Combine(_testDir, "fake.jpg");
        await File.WriteAllTextAsync(filePath, "This is not an image");
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert - Should either have errors or handle gracefully
        // (depends on MetadataExtractor behavior with invalid files)
        pack.Should().NotBeNull();
    }

    [Fact]
    public void Name_ShouldReturnImageExtractor()
    {
        _extractor.Name.Should().Be("ImageExtractor");
    }

    [Fact]
    public void Priority_ShouldBeSet()
    {
        _extractor.Priority.Should().BeGreaterThan(0);
    }
}

/// <summary>
/// Tests for ExcelExtractor
/// </summary>
public class ExcelExtractorTests : IDisposable
{
    private readonly string _testDir;
    private readonly ExcelExtractor _extractor;

    public ExcelExtractorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _extractor = new ExcelExtractor();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Theory]
    [InlineData(".xlsx", true)]
    [InlineData(".xls", true)]
    [InlineData(".xlsm", true)]
    [InlineData(".xlsb", true)]
    [InlineData(".csv", false)] // CSV is handled by TextExtractor
    [InlineData(".txt", false)]
    [InlineData(".pdf", false)]
    public void CanHandle_ShouldReturnCorrectResult(string extension, bool expected)
    {
        var result = _extractor.CanHandle($"file{extension}", "");
        result.Should().Be(expected);
    }

    [Fact]
    public void CanHandle_ShouldMatchExcelMimeTypes()
    {
        _extractor.CanHandle("file.dat", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
            .Should().BeTrue();
        _extractor.CanHandle("file.dat", "application/vnd.ms-excel")
            .Should().BeTrue();
    }

    [Fact]
    public void Name_ShouldReturnExcelExtractor()
    {
        _extractor.Name.Should().Be("ExcelExtractor");
    }

    [Fact]
    public void Priority_ShouldBeHigherThanForensic()
    {
        var forensic = new ForensicExtractor();
        _extractor.Priority.Should().BeLessThan(forensic.Priority);
    }
}

/// <summary>
/// Tests for PdfExtractor
/// </summary>
public class PdfExtractorTests : IDisposable
{
    private readonly string _testDir;
    private readonly PdfExtractor _extractor;

    public PdfExtractorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _extractor = new PdfExtractor();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Theory]
    [InlineData(".pdf", true)]
    [InlineData(".PDF", true)]
    [InlineData(".txt", false)]
    [InlineData(".xlsx", false)]
    [InlineData(".doc", false)]
    public void CanHandle_ShouldReturnCorrectResult(string extension, bool expected)
    {
        var result = _extractor.CanHandle($"document{extension}", "");
        result.Should().Be(expected);
    }

    [Fact]
    public void CanHandle_ShouldMatchPdfMimeType()
    {
        _extractor.CanHandle("file.dat", "application/pdf").Should().BeTrue();
    }

    [Fact]
    public async Task ExtractAsync_ShouldHandleInvalidPdfGracefully()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "fake.pdf");
        await File.WriteAllTextAsync(filePath, "Not a real PDF");
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert - Should handle gracefully with errors
        pack.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public void Name_ShouldReturnPdfExtractor()
    {
        _extractor.Name.Should().Be("PdfExtractor");
    }

    [Fact]
    public void Priority_ShouldBeSet()
    {
        _extractor.Priority.Should().BeGreaterThan(0);
    }
}

/// <summary>
/// Tests for ArchiveExtractor
/// </summary>
public class ArchiveExtractorTests : IDisposable
{
    private readonly string _testDir;
    private readonly ArchiveExtractor _extractor;

    public ArchiveExtractorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _extractor = new ArchiveExtractor();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Theory]
    [InlineData(".zip", true)]
    [InlineData(".rar", true)]
    [InlineData(".7z", true)]
    [InlineData(".tar", true)]
    [InlineData(".gz", true)]
    [InlineData(".bz2", true)]
    [InlineData(".txt", false)]
    [InlineData(".pdf", false)]
    public void CanHandle_ShouldReturnCorrectResult(string extension, bool expected)
    {
        var result = _extractor.CanHandle($"archive{extension}", "");
        result.Should().Be(expected);
    }

    [Fact]
    public void CanHandle_ShouldMatchArchiveMimeTypes()
    {
        _extractor.CanHandle("file.dat", "application/zip").Should().BeTrue();
        _extractor.CanHandle("file.dat", "application/x-rar-compressed").Should().BeTrue();
        _extractor.CanHandle("file.dat", "application/x-7z-compressed").Should().BeTrue();
    }

    [Fact]
    public void Name_ShouldReturnArchiveExtractor()
    {
        _extractor.Name.Should().Be("ArchiveExtractor");
    }

    [Fact]
    public void Priority_ShouldBeHigherThanForensic()
    {
        var forensic = new ForensicExtractor();
        _extractor.Priority.Should().BeLessThan(forensic.Priority);
    }
}
