using Clypher.Models;
using Clypher.Services;
using Moq;

namespace Clypher.Tests.Services;

public class ScriptingServiceTests
{
    private static ScriptingService CreateSut(params ClypherScript[] scripts) =>
        new(scripts.ToList());

    [Fact]
    public void ScriptingService_Ctor_ShouldReadScriptsFromRepository()
    {
        // Arrange
        var repository = new Mock<IScriptRepository>();
        repository.Setup(r => r.GetAll()).Returns([new ClypherScript { Name = "S1" }]);

        // Act
        var sut = new ScriptingService(repository.Object);

        // Assert
        Assert.Single(sut.Scripts);
        Assert.Equal("S1", sut.Scripts[0].Name);
    }

    [Fact]
    public async Task ScriptingService_SaveAsync_ShouldReplaceAllScriptsInRepository()
    {
        // Arrange
        var repository = new Mock<IScriptRepository>();
        repository.Setup(r => r.GetAll()).Returns([]);
        var sut = new ScriptingService(repository.Object);
        sut.AddScript(new ClypherScript { Name = "S1" });

        // Act
        await sut.SaveAsync();

        // Assert
        repository.Verify(r => r.ReplaceAllAsync(
            It.Is<IEnumerable<ClypherScript>>(scripts => scripts.Single().Name == "S1"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ScriptingService_TouchLastUsedAsync_ShouldForwardIdsToRepository()
    {
        // Arrange
        var repository = new Mock<IScriptRepository>();
        repository.Setup(r => r.GetAll()).Returns([]);
        var sut = new ScriptingService(repository.Object);
        var id = Guid.NewGuid();
        var usedAt = new DateTime(2026, 1, 1);

        // Act
        await sut.TouchLastUsedAsync([id], usedAt);

        // Assert
        repository.Verify(r => r.TouchLastUsedAsync(
            It.Is<IEnumerable<Guid>>(ids => ids.Single() == id), usedAt, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithTrimScript_ShouldReturnTrimmedText()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("return input.trim();", "  hello  ");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithReturnNull_ShouldReturnOriginalInput()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("return null;", "hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithSyntaxError_ShouldReturnOriginalInput()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("return (((invalid javascript", "hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public async Task ScriptingService_ExecuteAsync_WithInfiniteLoop_ShouldReturnOriginalInputAfterTimeout()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("while(true) {}", "hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithEntryObject_ShouldAccessSourceApp()
    {
        // Arrange
        var sut = CreateSut(new ClypherScript
        {
            ExecutionMode = ExecutionMode.Systematique,
            Code = "return entry.sourceApp === 'notepad' ? input.toUpperCase() : input;",
        });
        var entry = new ClipboardEntry { SourceApp = "notepad" };

        // Act
        var result = await sut.ApplySystematicAsync(EntryWithContent(entry, "hello"));

        // Assert
        Assert.Equal("HELLO", result);
    }

    [Fact]
    public async Task ScriptingService_ApplySystematicAsync_WithDisabledScript_ShouldNotApply()
    {
        // Arrange
        var sut = CreateSut(new ClypherScript
        {
            IsEnabled = false,
            ExecutionMode = ExecutionMode.Systematique,
            Code = "return 'modified';",
        });
        var entry = EntryWithContent(new ClipboardEntry(), "hello");

        // Act
        var result = await sut.ApplySystematicAsync(entry);

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ApplySystematicAsync_WithOnDemandScript_ShouldNotApply()
    {
        // Arrange
        var sut = CreateSut(new ClypherScript
        {
            IsEnabled = true,
            ExecutionMode = ExecutionMode.ALaDemande,
            Code = "return 'modified';",
        });
        var entry = EntryWithContent(new ClipboardEntry(), "hello");

        // Act
        var result = await sut.ApplySystematicAsync(entry);

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ApplySystematicAsync_WithSystematicScript_ShouldApply()
    {
        // Arrange
        var sut = CreateSut(new ClypherScript
        {
            IsEnabled = true,
            ExecutionMode = ExecutionMode.Systematique,
            Code = "return input + '!';",
        });
        var entry = EntryWithContent(new ClipboardEntry(), "hello");

        // Act
        var result = await sut.ApplySystematicAsync(entry);

        // Assert
        Assert.Equal("hello!", result);
    }

    [Fact]
    public async Task ScriptingService_ApplySystematicAsync_WithMultipleScripts_ShouldChainResults()
    {
        // Arrange
        var sut = CreateSut(
            new ClypherScript { Order = 0, ExecutionMode = ExecutionMode.Systematique, Code = "return input + ' world';" },
            new ClypherScript { Order = 1, ExecutionMode = ExecutionMode.Systematique, Code = "return input.toUpperCase();" });
        var entry = EntryWithContent(new ClipboardEntry(), "hello");

        // Act
        var result = await sut.ApplySystematicAsync(entry);

        // Assert
        Assert.Equal("HELLO WORLD", result);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithRuntimeThrow_ShouldReturnOriginalInput()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("throw new Error('boom');", "hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ApplyOnDemandAsync_WithThrowingScript_ShouldLeaveContentAndReportFailure()
    {
        // Arrange
        var sut = CreateSut();
        var script = new ClypherScript { Name = "Boom", Code = "throw new Error('boom');" };
        var entry = EntryWithContent(new ClipboardEntry(), "hello");
        var failures = new List<TransformFailure>();

        // Act
        var result = await sut.ApplyOnDemandAsync(script, entry, failures: failures);

        // Assert — contenu inchangé, échec rapporté.
        Assert.Equal("hello", result);
        var failure = Assert.Single(failures);
        Assert.Equal(TransformKind.Script, failure.Kind);
        Assert.Equal("Boom", failure.Name);
        Assert.Equal(TransformFailureReason.ScriptError, failure.Reason);
    }

    [Fact]
    public async Task ScriptingService_ApplySystematicAsync_WithThrowingScript_ShouldSkipItAndContinue()
    {
        // Arrange — le script fautif en premier, un script sain derrière :
        // l'échec est sauté sans interrompre le pipeline.
        var sut = CreateSut(
            new ClypherScript { Order = 0, Name = "Boom", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique, Code = "throw new Error('boom');" },
            new ClypherScript { Order = 1, Name = "Sain", IsEnabled = true, ExecutionMode = ExecutionMode.Systematique, Code = "return input + '!';" });
        var entry = EntryWithContent(new ClipboardEntry(), "hello");
        var failures = new List<TransformFailure>();

        // Act
        var result = await sut.ApplySystematicAsync(entry, failures: failures);

        // Assert
        Assert.Equal("hello!", result);
        var failure = Assert.Single(failures);
        Assert.Equal(TransformKind.Script, failure.Kind);
        Assert.Equal("Boom", failure.Name);
        Assert.Equal(TransformFailureReason.ScriptError, failure.Reason);
    }

    [Fact]
    public async Task ScriptingService_ApplySystematicAsync_WithoutFailure_ShouldReportNothing()
    {
        // Arrange
        var sut = CreateSut(new ClypherScript { IsEnabled = true, ExecutionMode = ExecutionMode.Systematique, Code = "return input + '!';" });
        var entry = EntryWithContent(new ClipboardEntry(), "hello");
        var failures = new List<TransformFailure>();

        // Act
        var result = await sut.ApplySystematicAsync(entry, failures: failures);

        // Assert
        Assert.Equal("hello!", result);
        Assert.Empty(failures);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithNumericReturn_ShouldReturnOriginalInput()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("return 42;", "hello");

        // Assert
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithoutEntry_ShouldExposeNullEntry()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("return entry === null ? 'no-entry' : 'has-entry';", "hello");

        // Assert
        Assert.Equal("no-entry", result);
    }

    [Fact]
    public async Task ScriptingService_ExecuteAsync_WithConsoleLog_ShouldStillReturnResult()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.ExecuteAsync("console.log('hi'); return input.toUpperCase();", "hello");

        // Assert
        Assert.Equal("HELLO", result);
    }

    private static ClipboardEntry EntryWithContent(ClipboardEntry entry, string content)
    {
        entry.Content = content;
        return entry;
    }
}
