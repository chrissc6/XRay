namespace XRay.Core.Tests.Extractors;

/// <summary>
/// Tests for TextExtractor
/// </summary>
public class TextExtractorTests : IDisposable
{
    private readonly string _testDir;
    private readonly TextExtractor _extractor;

    public TextExtractorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _extractor = new TextExtractor();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Theory]
    [InlineData(".txt", true)]
    [InlineData(".json", true)]
    [InlineData(".xml", true)]
    [InlineData(".csv", true)]
    [InlineData(".md", true)]
    [InlineData(".log", true)]
    [InlineData(".cs", true)]
    [InlineData(".py", true)]
    [InlineData(".exe", false)]
    [InlineData(".dll", false)]
    [InlineData(".pdf", false)]
    public void CanHandle_ShouldReturnCorrectResult(string extension, bool expected)
    {
        // Arrange
        var filePath = $"test{extension}";

        // Act
        var result = _extractor.CanHandle(filePath, "");

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public async Task ExtractAsync_ShouldExtractPlainTextContent()
    {
        // Arrange
        var content = "Hello, World!\nThis is line 2.\nAnd line 3.";
        var filePath = Path.Combine(_testDir, "test.txt");
        await File.WriteAllTextAsync(filePath, content);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Content.TextChunks.Should().HaveCount(3);
        pack.Content.TextChunks[0].Text.Should().Be("Hello, World!");
        pack.Content.TextChunks[1].Text.Should().Be("This is line 2.");
        pack.Content.TextChunks[2].Text.Should().Be("And line 3.");
        pack.Metadata.Should().ContainKey("lineCount");
        pack.Metadata["lineCount"].Should().Be(3);
    }

    [Fact]
    public async Task ExtractAsync_ShouldHandleEmptyFile()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "empty.txt");
        await File.WriteAllTextAsync(filePath, "");
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Content.TextChunks.Should().BeEmpty();
        pack.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_ShouldDetectUtf8Encoding()
    {
        // Arrange
        var content = "Hello with émojis 🎉 and üñíçödé";
        var filePath = Path.Combine(_testDir, "unicode.txt");
        await File.WriteAllTextAsync(filePath, content, System.Text.Encoding.UTF8);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Metadata.Should().ContainKey("encoding");
        pack.Content.TextChunks.Should().NotBeEmpty();
        pack.Content.TextChunks[0].Text.Should().Contain("émojis");
    }

    [Fact]
    public async Task ExtractAsync_ShouldTruncateLargeFiles()
    {
        // Arrange
        var lines = Enumerable.Range(1, 10000).Select(i => $"Line {i}");
        var content = string.Join("\n", lines);
        var filePath = Path.Combine(_testDir, "large.txt");
        await File.WriteAllTextAsync(filePath, content);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions { MaxTextChunks = 100 };

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Content.TextChunks.Should().HaveCount(100);
        pack.Telemetry.Truncated.Should().BeTrue();
        pack.Warnings.Should().Contain(w => w.Contains("truncated"));
    }

    [Fact]
    public async Task ExtractAsync_ShouldTrackLineNumbers()
    {
        // Arrange
        var content = "Line 1\n\nLine 3\n\nLine 5";
        var filePath = Path.Combine(_testDir, "lines.txt");
        await File.WriteAllTextAsync(filePath, content);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Content.TextChunks.Should().HaveCount(3);
        pack.Content.TextChunks[0].Location?.LineNumber.Should().Be(1);
        pack.Content.TextChunks[1].Location?.LineNumber.Should().Be(3);
        pack.Content.TextChunks[2].Location?.LineNumber.Should().Be(5);
    }

    [Fact]
    public async Task ExtractAsync_ShouldHandleJsonFile()
    {
        // Arrange
        var content = """
        {
            "name": "test",
            "value": 123
        }
        """;
        var filePath = Path.Combine(_testDir, "data.json");
        await File.WriteAllTextAsync(filePath, content);
        
        var pack = new EvidencePack();
        var options = new ExtractionOptions();

        // Act
        await _extractor.ExtractAsync(filePath, pack, options);

        // Assert
        pack.Content.TextChunks.Should().NotBeEmpty();
        pack.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Name_ShouldReturnTextExtractor()
    {
        _extractor.Name.Should().Be("TextExtractor");
    }

    [Fact]
    public void Priority_ShouldBeLow()
    {
        _extractor.Priority.Should().Be(10);
    }
}
