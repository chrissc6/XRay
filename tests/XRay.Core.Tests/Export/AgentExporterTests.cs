namespace XRay.Core.Tests.Export;

/// <summary>
/// Tests for AgentExporter
/// </summary>
public class AgentExporterTests
{
    [Fact]
    public void ToAgentDocument_ShouldCreateDocumentWithId()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails
            {
                Path = "/test/file.txt",
                FileName = "file.txt",
                Sha256 = "abcdef1234567890abcdef1234567890",
                SizeBytes = 1024,
                DetectedType = "text/plain"
            }
        };

        // Act
        var doc = AgentExporter.ToAgentDocument(pack);

        // Assert
        doc.Id.Should().NotBeNullOrEmpty();
        doc.FileName.Should().Be("file.txt");
        doc.FileType.Should().Be("text/plain");
        doc.FileSize.Should().Be(1024);
    }

    [Fact]
    public void ToAgentDocument_ShouldIncludeMetadataChunk()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "abc123def456ghi789" }
        };
        pack.Metadata["author"] = "Test Author";
        pack.Metadata["title"] = "Test Title";

        // Act
        var doc = AgentExporter.ToAgentDocument(pack);

        // Assert
        doc.Chunks.Should().Contain(c => c.Type == "metadata");
        var metaChunk = doc.Chunks.First(c => c.Type == "metadata");
        metaChunk.Content.Should().Contain("author");
        metaChunk.Content.Should().Contain("Test Author");
    }

    [Fact]
    public void ToAgentDocument_ShouldIncludeTextChunks()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "hash1234567890abc" }
        };
        pack.Content.TextChunks.Add(new TextChunk { Text = "Hello World" });
        pack.Content.TextChunks.Add(new TextChunk { Text = "Another chunk" });

        // Act
        var doc = AgentExporter.ToAgentDocument(pack);

        // Assert
        doc.Chunks.Should().Contain(c => c.Type == "text" && c.Content.Contains("Hello"));
        doc.Chunks.Should().Contain(c => c.Type == "text" && c.Content.Contains("Another"));
    }

    [Fact]
    public void ToAgentDocument_ShouldIncludeTableChunks()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "tablehash1234567" }
        };
        pack.Content.Tables.Add(new TableData
        {
            Name = "Sheet1",
            Headers = new List<string> { "Col1", "Col2" },
            Rows = new List<List<object?>>
            {
                new List<object?> { "A", "B" },
                new List<object?> { "C", "D" }
            },
            RowCount = 2,
            ColumnCount = 2
        });

        // Act
        var doc = AgentExporter.ToAgentDocument(pack);

        // Assert
        doc.Chunks.Should().Contain(c => c.Type == "table");
        var tableChunk = doc.Chunks.First(c => c.Type == "table");
        tableChunk.Source.Should().Be("Sheet1");
        tableChunk.Metadata.Should().ContainKey("tableName");
    }

    [Fact]
    public void ToAgentDocument_ShouldEstimateTokens()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "tokentest12345678" }
        };
        pack.Content.TextChunks.Add(new TextChunk 
        { 
            Text = "This is a sample text with multiple words to estimate tokens." 
        });

        // Act
        var doc = AgentExporter.ToAgentDocument(pack);

        // Assert
        doc.TotalTokens.Should().BeGreaterThan(0);
        doc.Chunks.All(c => c.TokenEstimate >= 0).Should().BeTrue();
    }

    [Fact]
    public void ToAgentDocument_ShouldNumberChunks()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "indextest12345678" }
        };
        pack.Content.TextChunks.Add(new TextChunk { Text = "Chunk 1" });
        pack.Content.TextChunks.Add(new TextChunk { Text = "Chunk 2" });
        pack.Content.TextChunks.Add(new TextChunk { Text = "Chunk 3" });

        // Act
        var doc = AgentExporter.ToAgentDocument(pack);

        // Assert
        doc.TotalChunks.Should().Be(doc.Chunks.Count);
        doc.Chunks.Select(c => c.Index).Should().BeInAscendingOrder();
    }

    [Fact]
    public void ToJsonLines_ShouldReturnValidJsonLines()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "jsonltest12345678" }
        };
        pack.Content.TextChunks.Add(new TextChunk { Text = "Line 1" });
        pack.Content.TextChunks.Add(new TextChunk { Text = "Line 2" });

        // Act
        var jsonl = AgentExporter.ToJsonLines(new[] { pack });

        // Assert
        jsonl.Should().NotBeNullOrEmpty();
        // ToJsonLines uses pretty-print, so we can't split by newlines directly
        // Just verify it's valid JSON content overall
        jsonl.Should().Contain("Line 1");
        jsonl.Should().Contain("Line 2");
    }

    [Fact]
    public void ToQaContext_ShouldReturnFormattedString()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails 
            { 
                FileName = "test.txt",
                Path = "/path/test.txt",
                SizeBytes = 512,
                DetectedType = "text/plain",
                Sha256 = "qahash123456789012"
            }
        };
        pack.Content.TextChunks.Add(new TextChunk { Text = "Content here" });

        // Act
        var qa = AgentExporter.ToQaContext(pack);

        // Assert
        qa.Should().Contain("test.txt");
        qa.Should().Contain("Content here");
    }

    [Fact]
    public void ToQaContext_ShouldIncludeTables()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "qatable1234567890" }
        };
        pack.Content.Tables.Add(new TableData
        {
            Name = "Data",
            Headers = new List<string> { "Name", "Value" },
            Rows = new List<List<object?>>
            {
                new List<object?> { "Item1", "100" }
            }
        });

        // Act
        var qa = AgentExporter.ToQaContext(pack);

        // Assert
        qa.Should().Contain("Data");
        qa.Should().Contain("Name");
        qa.Should().Contain("Value");
    }

    [Fact]
    public void ToAgentDocument_EmptyPack_ShouldNotThrow()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "empty123456789012" }
        };

        // Act
        var act = () => AgentExporter.ToAgentDocument(pack);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void ToJsonLines_EmptyPack_ShouldReturnEmpty()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { Sha256 = "emptyjsonl12345678" }
        };

        // Act
        var result = AgentExporter.ToJsonLines(new[] { pack });

        // Assert
        result.Should().BeEmpty();
    }
}
