using Clypher.Models;
using Clypher.Services;
using Moq;

namespace Clypher.Tests.Services;

public class TextTransformServiceTests
{
    private static TextTransformService CreateSut(params TransformRule[] rules) =>
        new(rules.ToList());

    [Fact]
    public void TextTransformService_Ctor_ShouldReadRulesFromRepository()
    {
        // Arrange
        var repository = new Mock<ITransformRuleRepository>();
        repository.Setup(r => r.GetAll()).Returns([new TransformRule { Name = "R1" }]);

        // Act
        var sut = new TextTransformService(repository.Object);

        // Assert
        Assert.Single(sut.Rules);
        Assert.Equal("R1", sut.Rules[0].Name);
    }

    [Fact]
    public async Task TextTransformService_SaveAsync_ShouldReplaceAllRulesInRepository()
    {
        // Arrange
        var repository = new Mock<ITransformRuleRepository>();
        repository.Setup(r => r.GetAll()).Returns([]);
        var sut = new TextTransformService(repository.Object);
        sut.AddRule(new TransformRule { Name = "R1" });

        // Act
        await sut.SaveAsync();

        // Assert
        repository.Verify(r => r.ReplaceAllAsync(
            It.Is<IEnumerable<TransformRule>>(rules => rules.Single().Name == "R1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TextTransformService_TouchLastUsedAsync_ShouldForwardIdsToRepository()
    {
        // Arrange
        var repository = new Mock<ITransformRuleRepository>();
        repository.Setup(r => r.GetAll()).Returns([]);
        var sut = new TextTransformService(repository.Object);
        var id = Guid.NewGuid();
        var usedAt = new DateTime(2026, 1, 1);

        // Act
        await sut.TouchLastUsedAsync([id], usedAt);

        // Assert
        repository.Verify(r => r.TouchLastUsedAsync(
            It.Is<IEnumerable<Guid>>(ids => ids.Single() == id), usedAt, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void TextTransformService_Apply_WithLiteralRule_ShouldReplaceText()
    {
        // Arrange
        var sut = CreateSut(new TransformRule { Pattern = "hello", Replacement = "world", IsRegex = false, ExecutionMode = ExecutionMode.Systematique });

        // Act
        var result = sut.Apply("hello there");

        // Assert
        Assert.Equal("world there", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithRegexRule_ShouldReplaceWithGroup()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            Pattern = @"(\d{4})-(\d{2})-(\d{2})",
            Replacement = "$3/$2/$1",
            IsRegex = true,
            ExecutionMode = ExecutionMode.Systematique,
        });

        // Act
        var result = sut.Apply("Date : 2024-06-15");

        // Assert
        Assert.Equal("Date : 15/06/2024", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithIgnoreCase_ShouldMatchCaseInsensitive()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            Pattern = "HELLO",
            Replacement = "world",
            IsRegex = false,
            IgnoreCase = true,
            ExecutionMode = ExecutionMode.Systematique,
        });

        // Act
        var result = sut.Apply("hello");

        // Assert
        Assert.Equal("world", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithDisabledRule_ShouldNotApply()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            IsEnabled = false,
            Pattern = "hello",
            Replacement = "world",
            ExecutionMode = ExecutionMode.Systematique,
        });

        // Act
        var result = sut.Apply("hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithInvalidRegex_ShouldSkipRuleAndReturnInput()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            Pattern = "[invalid(",
            IsRegex = true,
            Replacement = "x",
            ExecutionMode = ExecutionMode.Systematique,
        });

        // Act
        var result = sut.Apply("test");

        // Assert
        Assert.Equal("test", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithInvalidRegex_ShouldReportFailureAndNotInterruptFollowing()
    {
        // Arrange — la règle fautive en premier, une règle saine derrière :
        // l'échec est sauté sans interrompre le pipeline.
        var sut = CreateSut(
            new TransformRule { Order = 0, Name = "Fautive", Pattern = "[invalid(", IsRegex = true, Replacement = "x", ExecutionMode = ExecutionMode.Systematique },
            new TransformRule { Order = 1, Name = "Saine", Pattern = "hello", Replacement = "world", ExecutionMode = ExecutionMode.Systematique });
        var failures = new List<TransformFailure>();

        // Act
        var result = sut.Apply("hello test", failures);

        // Assert
        Assert.Equal("world test", result);
        var failure = Assert.Single(failures);
        Assert.Equal(TransformKind.Rule, failure.Kind);
        Assert.Equal("Fautive", failure.Name);
        Assert.Equal(TransformFailureReason.InvalidPattern, failure.Reason);
    }

    [Fact]
    public void TextTransformService_Apply_WithCatastrophicRegex_ShouldReportTimeoutAndNotInterruptFollowing()
    {
        // Arrange — la règle fautive en premier, une règle saine derrière : le dépassement
        // est sauté sans interrompre le pipeline, comme un motif invalide.
        // Le « ! » après les 40 'a' ne peut pas matcher « $ » : c'est lui qui force le
        // backtracking exponentiel — sans lui, le motif réussit vite.
        var sut = CreateSut(
            new TransformRule { Order = 0, Name = "Fautive", Pattern = "(a+)+$", IsRegex = true, Replacement = "x", ExecutionMode = ExecutionMode.Systematique },
            new TransformRule { Order = 1, Name = "Saine", Pattern = "hello", Replacement = "world", ExecutionMode = ExecutionMode.Systematique });
        var failures = new List<TransformFailure>();

        // Act
        var result = sut.Apply(new string('a', 40) + "!" + " hello", failures);

        // Assert
        Assert.Contains("world", result);
        var failure = Assert.Single(failures);
        Assert.Equal(TransformKind.Rule, failure.Kind);
        Assert.Equal("Fautive", failure.Name);
        Assert.Equal(TransformFailureReason.Timeout, failure.Reason);
    }

    [Fact]
    public void TextTransformService_Preview_WithCatastrophicRegex_ShouldReportTimeout()
    {
        // Arrange — même motif via Preview : l'aperçu en direct de l'éditeur de règles
        // emprunte ce chemin.
        var rules = new List<TransformRule>
        {
            new() { Order = 0, Name = "Fautive", IsEnabled = true, Pattern = "(a+)+$", IsRegex = true, Replacement = "x", ExecutionMode = ExecutionMode.ALaDemande },
            new() { Order = 1, Name = "Saine", IsEnabled = true, Pattern = "hello", Replacement = "world", ExecutionMode = ExecutionMode.ALaDemande },
        };
        var sut = CreateSut();
        var failures = new List<TransformFailure>();

        // Act
        var result = sut.Preview(new string('a', 40) + "!" + " hello", rules, failures);

        // Assert
        Assert.Contains("world", result);
        var failure = Assert.Single(failures);
        Assert.Equal(TransformKind.Rule, failure.Kind);
        Assert.Equal("Fautive", failure.Name);
        Assert.Equal(TransformFailureReason.Timeout, failure.Reason);
    }

    [Fact]
    public void TextTransformService_Apply_WithoutFailure_ShouldReportNothing()
    {
        // Arrange
        var sut = CreateSut(new TransformRule { Pattern = "hello", Replacement = "world", ExecutionMode = ExecutionMode.Systematique });
        var failures = new List<TransformFailure>();

        // Act
        var result = sut.Apply("hello");

        // Assert
        Assert.Equal("world", result);
        Assert.Empty(failures);
    }

    [Fact]
    public void TextTransformService_Apply_WithMultipleRules_ShouldApplyInOrder()
    {
        // Arrange
        var sut = CreateSut(
            new TransformRule { Order = 0, Pattern = "a", Replacement = "b", ExecutionMode = ExecutionMode.Systematique },
            new TransformRule { Order = 1, Pattern = "b", Replacement = "c", ExecutionMode = ExecutionMode.Systematique });

        // Act
        var result = sut.Apply("a");

        // Assert
        Assert.Equal("c", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithEmptyInput_ShouldReturnEmpty()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = sut.Apply("");

        // Assert
        Assert.Equal("", result);
    }

    [Fact]
    public void TextTransformService_Preview_WithOnDemandRule_ShouldApply()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            IsEnabled = true,
            Pattern = "hello",
            Replacement = "world",
            ExecutionMode = ExecutionMode.ALaDemande,
        });

        // Act
        var result = sut.Preview("hello", sut.Rules);

        // Assert
        Assert.Equal("world", result);
    }

    [Fact]
    public void TextTransformService_Preview_WithSystematicRule_ShouldApply()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            IsEnabled = true,
            Pattern = "hello",
            Replacement = "world",
            ExecutionMode = ExecutionMode.Systematique,
        });

        // Act
        var result = sut.Preview("hello", sut.Rules);

        // Assert
        Assert.Equal("world", result);
    }

    [Fact]
    public void TextTransformService_Preview_WithDisabledRule_ShouldNotApply()
    {
        // Arrange
        var sut = CreateSut();
        var rules = new[]
        {
            new TransformRule { IsEnabled = false, Pattern = "hello", Replacement = "world", IsRegex = false, ExecutionMode = ExecutionMode.Systematique },
        };

        // Act
        var result = sut.Preview("hello", rules);

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithOnDemandRule_ShouldNotApply()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            IsEnabled = true,
            Pattern = "hello",
            Replacement = "world",
            ExecutionMode = ExecutionMode.ALaDemande,
        });

        // Act
        var result = sut.Apply("hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public void TextTransformService_Apply_WithMultilineRule_ShouldMatchPerLine()
    {
        // Arrange
        var sut = CreateSut(new TransformRule
        {
            Pattern = "^>",
            Replacement = "-",
            IsRegex = true,
            Multiline = true,
            ExecutionMode = ExecutionMode.Systematique,
        });

        // Act
        var result = sut.Apply("> ligne1\n> ligne2");

        // Assert
        Assert.Equal("- ligne1\n- ligne2", result);
    }
}
