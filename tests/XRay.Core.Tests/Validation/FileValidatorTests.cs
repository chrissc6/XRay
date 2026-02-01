namespace XRay.Core.Tests.Validation;

/// <summary>
/// Tests for FileValidator and RulesEngine
/// </summary>
public class FileValidatorTests : IDisposable
{
    private readonly string _testDir;
    private readonly FileValidator _validator;

    public FileValidatorTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"xray_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
        _validator = new FileValidator();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
            Directory.Delete(_testDir, true);
    }

    [Fact]
    public void ValidatePack_ShouldPassWithEmptyRuleset()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { FileName = "test.txt", SizeBytes = 100 }
        };
        var ruleSet = new ValidationRuleSet { Name = "empty", Rules = new List<ValidationRule>() };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
        result.Results.Should().BeEmpty();
    }

    [Fact]
    public void ValidatePack_FileSizeRule_ShouldPassWhenWithinLimits()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { SizeBytes = 500 }
        };
        var ruleSet = new ValidationRuleSet
        {
            Name = "size-check",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "size",
                    Name = "File size check",
                    Type = "file_size",
                    Severity = "error",
                    Params = new Dictionary<string, object?> { { "min", 100 }, { "max", 1000 } }
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
        result.PassedCount.Should().Be(1);
    }

    [Fact]
    public void ValidatePack_FileSizeRule_ShouldFailWhenTooSmall()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { SizeBytes = 10 }
        };
        var ruleSet = new ValidationRuleSet
        {
            Name = "size-check",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "min-size",
                    Name = "Minimum size",
                    Type = "file_size",
                    Severity = "error",
                    Params = new Dictionary<string, object?> { { "min", 100 } }
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeFalse();
        result.FailedCount.Should().Be(1);
    }

    [Fact]
    public void ValidatePack_HasTextRule_ShouldPassWhenTextExists()
    {
        // Arrange
        var pack = new EvidencePack();
        pack.Content.TextChunks.Add(new TextChunk { Text = "Some content" });

        var ruleSet = new ValidationRuleSet
        {
            Name = "has-text",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "text-exists",
                    Name = "Has text content",
                    Type = "has_text",
                    Severity = "error"
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
    }

    [Fact]
    public void ValidatePack_HasTextRule_ShouldFailWhenNoText()
    {
        // Arrange
        var pack = new EvidencePack();

        var ruleSet = new ValidationRuleSet
        {
            Name = "has-text",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "text-exists",
                    Name = "Has text content",
                    Type = "has_text",
                    Severity = "error"
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeFalse();
    }

    [Fact]
    public void ValidatePack_NoErrorsRule_ShouldPassWhenNoErrors()
    {
        // Arrange
        var pack = new EvidencePack();

        var ruleSet = new ValidationRuleSet
        {
            Name = "no-errors",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "clean",
                    Name = "No extraction errors",
                    Type = "no_errors",
                    Severity = "error"
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
    }

    [Fact]
    public void ValidatePack_NoErrorsRule_ShouldFailWhenErrors()
    {
        // Arrange
        var pack = new EvidencePack();
        pack.Errors.Add("Something went wrong");

        var ruleSet = new ValidationRuleSet
        {
            Name = "no-errors",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "clean",
                    Name = "No extraction errors",
                    Type = "no_errors",
                    Severity = "error"
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeFalse();
    }

    [Fact]
    public void ValidatePack_DisabledRules_ShouldBeSkipped()
    {
        // Arrange
        var pack = new EvidencePack(); // No text

        var ruleSet = new ValidationRuleSet
        {
            Name = "disabled-rules",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "disabled",
                    Name = "Disabled rule",
                    Type = "has_text",
                    Severity = "error",
                    Enabled = false
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
        result.Results.Should().BeEmpty();
    }

    [Fact]
    public void ValidatePack_WarningsDoNotFailValidation()
    {
        // Arrange
        var pack = new EvidencePack();

        var ruleSet = new ValidationRuleSet
        {
            Name = "warnings",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "warn",
                    Name = "Warning rule",
                    Type = "has_text",
                    Severity = "warning" // Not error
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue(); // Warnings don't fail
        result.WarningCount.Should().Be(1);
        result.FailedCount.Should().Be(0);
    }

    [Fact]
    public void ValidatePack_ShouldGenerateSummary()
    {
        // Arrange
        var pack = new EvidencePack
        {
            File = new FileDetails { FileName = "test.txt" }
        };
        var ruleSet = new ValidationRuleSet
        {
            Name = "test-rules",
            Rules = new List<ValidationRule>()
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.Summary.Should().NotBeNull();
        result.RuleSetName.Should().Be("test-rules");
        result.FileName.Should().Be("test.txt");
    }

    [Fact]
    public void ValidatePack_TableExistsRule_ShouldPass()
    {
        // Arrange
        var pack = new EvidencePack();
        pack.Content.Tables.Add(new TableData { Name = "Sheet1" });

        var ruleSet = new ValidationRuleSet
        {
            Name = "tables",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "has-tables",
                    Name = "Has tables",
                    Type = "has_tables",
                    Severity = "error"
                }
            }
        };

        // Act
        var result = _validator.ValidatePack(pack, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
    }

    [Fact]
    public void ParseRuleSet_ShouldDeserializeJson()
    {
        // Arrange
        var json = """
        {
            "name": "test",
            "description": "Test ruleset",
            "rules": [
                {
                    "id": "r1",
                    "name": "Rule 1",
                    "type": "has_text",
                    "severity": "error"
                }
            ]
        }
        """;

        // Act
        var ruleSet = FileValidator.ParseRuleSet(json);

        // Assert
        ruleSet.Name.Should().Be("test");
        ruleSet.Description.Should().Be("Test ruleset");
        ruleSet.Rules.Should().HaveCount(1);
        ruleSet.Rules[0].Id.Should().Be("r1");
        ruleSet.Rules[0].Type.Should().Be("has_text");
    }

    [Fact]
    public async Task ValidateFileAsync_ShouldInspectAndValidate()
    {
        // Arrange
        var filePath = Path.Combine(_testDir, "validate.txt");
        await File.WriteAllTextAsync(filePath, "Content here");

        var ruleSet = new ValidationRuleSet
        {
            Name = "file-test",
            Rules = new List<ValidationRule>
            {
                new ValidationRule
                {
                    Id = "has-text",
                    Name = "Has text",
                    Type = "has_text",
                    Severity = "error"
                }
            }
        };

        // Act
        var result = await _validator.ValidateFileAsync(filePath, ruleSet);

        // Assert
        result.OverallPassed.Should().BeTrue();
        result.FilePath.Should().Be(filePath);
    }
}
