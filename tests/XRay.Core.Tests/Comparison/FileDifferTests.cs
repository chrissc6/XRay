namespace XRay.Core.Tests.Comparison;

/// <summary>
/// Tests for FileDiffer
/// </summary>
public class FileDifferTests : IDisposable
{
    private readonly string _testDir;
    private readonly FileDiffer _differ;

    public FileDifferTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _differ = new FileDiffer();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Fact]
    public async Task DiffFilesAsync_IdenticalFiles_ShouldReportIdentical()
    {
        // Arrange
        var content = "Same content";
        var file1 = Path.Combine(_testDir, "file1.txt");
        var file2 = Path.Combine(_testDir, "file2.txt");
        await File.WriteAllTextAsync(file1, content);
        await File.WriteAllTextAsync(file2, content);

        // Act
        var result = await _differ.DiffFilesAsync(file1, file2);

        // Assert
        result.Identical.Should().BeTrue();
        result.Summary.Should().Contain("identical");
    }

    [Fact]
    public async Task DiffFilesAsync_DifferentContent_ShouldReportDifferences()
    {
        // Arrange
        var file1 = Path.Combine(_testDir, "v1.txt");
        var file2 = Path.Combine(_testDir, "v2.txt");
        await File.WriteAllTextAsync(file1, "Line 1\nLine 2\nLine 3");
        await File.WriteAllTextAsync(file2, "Line 1\nModified Line 2\nLine 3");

        // Act
        var result = await _differ.DiffFilesAsync(file1, file2);

        // Assert
        result.Identical.Should().BeFalse();
        result.TextDiff.Should().NotBeNull();
        result.TextDiff.HasChanges.Should().BeTrue();
    }

    [Fact]
    public async Task DiffFilesAsync_ShouldPopulateFileSummaries()
    {
        // Arrange
        var file1 = Path.Combine(_testDir, "a.txt");
        var file2 = Path.Combine(_testDir, "b.txt");
        await File.WriteAllTextAsync(file1, "Content A");
        await File.WriteAllTextAsync(file2, "Content B");

        // Act
        var result = await _differ.DiffFilesAsync(file1, file2);

        // Assert
        result.File1.FileName.Should().Be("a.txt");
        result.File2.FileName.Should().Be("b.txt");
        result.File1.Hash.Should().NotBeNullOrEmpty();
        result.File2.Hash.Should().NotBeNullOrEmpty();
        result.File1.Hash.Should().NotBe(result.File2.Hash);
    }

    [Fact]
    public void DiffPacks_ShouldCompareMetadata()
    {
        // Arrange
        var pack1 = new EvidencePack
        {
            File = new FileDetails { Sha256 = "hash1" },
            Metadata = new Dictionary<string, object?>
            {
                { "author", "John" },
                { "version", "1.0" },
                { "removed", "value" }
            }
        };
        var pack2 = new EvidencePack
        {
            File = new FileDetails { Sha256 = "hash2" },
            Metadata = new Dictionary<string, object?>
            {
                { "author", "Jane" }, // Changed
                { "version", "1.0" }, // Same
                { "added", "new" }    // Added
                // "removed" is missing
            }
        };

        // Act
        var result = _differ.DiffPacks(pack1, pack2);

        // Assert
        result.MetadataDiff.Changed.Should().Contain(c => c.Key == "author");
        result.MetadataDiff.Added.Should().Contain(c => c.Key == "added");
        result.MetadataDiff.Removed.Should().Contain(c => c.Key == "removed");
    }

    [Fact]
    public void DiffPacks_ShouldCompareTextContent()
    {
        // Arrange
        var pack1 = new EvidencePack
        {
            File = new FileDetails { Sha256 = "a" }
        };
        pack1.Content.TextChunks.Add(new TextChunk { Text = "Hello World" });

        var pack2 = new EvidencePack
        {
            File = new FileDetails { Sha256 = "b" }
        };
        pack2.Content.TextChunks.Add(new TextChunk { Text = "Hello Universe" });

        // Act
        var result = _differ.DiffPacks(pack1, pack2);

        // Assert
        result.Identical.Should().BeFalse();
        result.TextDiff.HasChanges.Should().BeTrue();
    }

    [Fact]
    public void DiffPacks_SameHash_ShouldBeIdentical()
    {
        // Arrange
        var hash = "abc123def456";
        var pack1 = new EvidencePack { File = new FileDetails { Sha256 = hash } };
        var pack2 = new EvidencePack { File = new FileDetails { Sha256 = hash } };

        // Act
        var result = _differ.DiffPacks(pack1, pack2);

        // Assert
        result.Identical.Should().BeTrue();
    }

    [Fact]
    public void DiffPacks_ShouldCompareTables()
    {
        // Arrange
        var pack1 = new EvidencePack { File = new FileDetails { Sha256 = "1" } };
        pack1.Content.Tables.Add(new TableData 
        { 
            Name = "Sheet1", 
            Headers = new List<string> { "A", "B" },
            RowCount = 10
        });

        var pack2 = new EvidencePack { File = new FileDetails { Sha256 = "2" } };
        pack2.Content.Tables.Add(new TableData 
        { 
            Name = "Sheet1", 
            Headers = new List<string> { "A", "B", "C" }, // Added column
            RowCount = 15 // Changed row count
        });

        // Act
        var result = _differ.DiffPacks(pack1, pack2);

        // Assert
        result.TableDiff.Should().NotBeNull();
    }

    [Fact]
    public async Task DiffFilesAsync_ShouldSetGeneratedAt()
    {
        // Arrange
        var file1 = Path.Combine(_testDir, "t1.txt");
        var file2 = Path.Combine(_testDir, "t2.txt");
        await File.WriteAllTextAsync(file1, "x");
        await File.WriteAllTextAsync(file2, "y");
        var before = DateTime.UtcNow;

        // Act
        var result = await _differ.DiffFilesAsync(file1, file2);

        // Assert
        result.GeneratedAt.Should().BeAfter(before.AddSeconds(-1));
        result.GeneratedAt.Should().BeBefore(DateTime.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task DiffFilesAsync_ShouldGenerateSummary()
    {
        // Arrange
        var file1 = Path.Combine(_testDir, "s1.txt");
        var file2 = Path.Combine(_testDir, "s2.txt");
        await File.WriteAllTextAsync(file1, "Original");
        await File.WriteAllTextAsync(file2, "Modified");

        // Act
        var result = await _differ.DiffFilesAsync(file1, file2);

        // Assert
        result.Summary.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void DiffPacks_EmptyPacks_ShouldNotThrow()
    {
        // Arrange
        var pack1 = new EvidencePack { File = new FileDetails { Sha256 = "x" } };
        var pack2 = new EvidencePack { File = new FileDetails { Sha256 = "y" } };

        // Act
        var act = () => _differ.DiffPacks(pack1, pack2);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void DiffPacks_NoTextContent_ShouldHandleGracefully()
    {
        // Arrange
        var pack1 = new EvidencePack { File = new FileDetails { Sha256 = "1" } };
        var pack2 = new EvidencePack { File = new FileDetails { Sha256 = "2" } };

        // Act
        var result = _differ.DiffPacks(pack1, pack2);

        // Assert
        result.TextDiff.HasChanges.Should().BeFalse();
    }
}
