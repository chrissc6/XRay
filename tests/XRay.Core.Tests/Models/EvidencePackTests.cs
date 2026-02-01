namespace XRay.Core.Tests.Models;

/// <summary>
/// Tests for EvidencePack model
/// </summary>
public class EvidencePackTests
{
    [Fact]
    public void EvidencePack_ShouldInitializeWithDefaults()
    {
        // Arrange & Act
        var pack = new EvidencePack();

        // Assert
        pack.File.Should().NotBeNull();
        pack.Metadata.Should().NotBeNull();
        pack.Content.Should().NotBeNull();
        pack.Analysis.Should().NotBeNull();
        pack.Telemetry.Should().NotBeNull();
        pack.Errors.Should().NotBeNull().And.BeEmpty();
        pack.Warnings.Should().NotBeNull().And.BeEmpty();
        pack.Children.Should().NotBeNull().And.BeEmpty();
        pack.Status.Should().Be("success");
    }

    [Fact]
    public void FileDetails_ShouldInitializeWithDefaults()
    {
        var details = new FileDetails();

        details.Path.Should().BeEmpty();
        details.FileName.Should().BeEmpty();
        details.Extension.Should().BeEmpty();
        details.SizeBytes.Should().Be(0);
        details.Sha256.Should().BeEmpty();
        details.DetectedType.Should().BeEmpty();
        details.DetectedTypeConfidence.Should().Be(0);
        details.Created.Should().BeNull();
        details.Modified.Should().BeNull();
    }

    [Fact]
    public void ContentData_ShouldInitializeWithEmptyCollections()
    {
        var content = new ContentData();

        content.TextChunks.Should().NotBeNull().And.BeEmpty();
        content.Tables.Should().NotBeNull().And.BeEmpty();
        content.Images.Should().NotBeNull().And.BeEmpty();
        content.Attachments.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void TextChunk_ShouldHaveLocationInfo()
    {
        var chunk = new TextChunk
        {
            Text = "Hello",
            Location = new ChunkLocation
            {
                Page = 1,
                LineNumber = 5
            }
        };

        chunk.Text.Should().Be("Hello");
        chunk.Location?.Page.Should().Be(1);
        chunk.Location?.LineNumber.Should().Be(5);
    }

    [Fact]
    public void TableData_ShouldStoreHeaders()
    {
        var table = new TableData
        {
            Name = "Sheet1",
            Headers = new List<string> { "A", "B", "C" },
            RowCount = 10
        };

        table.Name.Should().Be("Sheet1");
        table.Headers.Should().HaveCount(3);
        table.RowCount.Should().Be(10);
    }

    [Fact]
    public void EvidencePack_ShouldSupportNestedChildren()
    {
        var parent = new EvidencePack();
        var child1 = new EvidencePack { File = new FileDetails { FileName = "child1.txt" } };
        var child2 = new EvidencePack { File = new FileDetails { FileName = "child2.txt" } };

        parent.Children.Add(child1);
        parent.Children.Add(child2);

        parent.Children.Should().HaveCount(2);
        parent.Children[0].File.FileName.Should().Be("child1.txt");
        parent.Children[1].File.FileName.Should().Be("child2.txt");
    }

    [Fact]
    public void EvidencePack_ShouldSupportMetadataDictionary()
    {
        var pack = new EvidencePack();
        pack.Metadata["author"] = "John Doe";
        pack.Metadata["pageCount"] = 10;
        pack.Metadata["isConfidential"] = true;

        pack.Metadata.Should().HaveCount(3);
        pack.Metadata["author"].Should().Be("John Doe");
        pack.Metadata["pageCount"].Should().Be(10);
        pack.Metadata["isConfidential"].Should().Be(true);
    }

    [Fact]
    public void EvidencePack_ShouldSupportErrorsAndWarnings()
    {
        var pack = new EvidencePack();
        pack.Errors.Add("Error 1");
        pack.Errors.Add("Error 2");
        pack.Warnings.Add("Warning 1");

        pack.Errors.Should().HaveCount(2);
        pack.Warnings.Should().HaveCount(1);
        pack.Errors.Should().Contain("Error 1");
        pack.Warnings.Should().Contain("Warning 1");
    }
}

/// <summary>
/// Tests for ExtractionOptions model
/// </summary>
public class ExtractionOptionsTests
{
    [Fact]
    public void ExtractionOptions_ShouldHaveDefaultValues()
    {
        var options = new ExtractionOptions();

        options.Mode.Should().Be(ExtractionMode.Summary);
        options.MaxBytes.Should().BeGreaterThan(0);
        options.TimeoutMs.Should().BeGreaterThan(0);
    }

    [Fact]
    public void ExtractionOptions_ShouldAllowModeChange()
    {
        var options = new ExtractionOptions { Mode = ExtractionMode.Full };

        options.Mode.Should().Be(ExtractionMode.Full);
    }

    [Theory]
    [InlineData(ExtractionMode.Summary)]
    [InlineData(ExtractionMode.Full)]
    [InlineData(ExtractionMode.Metadata)]
    [InlineData(ExtractionMode.Text)]
    [InlineData(ExtractionMode.Tables)]
    [InlineData(ExtractionMode.Forensic)]
    public void ExtractionMode_ShouldHaveAllExpectedValues(ExtractionMode mode)
    {
        // Just verifying all modes exist
        var options = new ExtractionOptions { Mode = mode };
        options.Mode.Should().Be(mode);
    }
}
