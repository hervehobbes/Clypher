using Clypher.ViewModels;

namespace Clypher.Tests.ViewModels;

public class RelayCommandTests
{
    [Fact]
    public async Task AsyncRelayCommand_Execute_WhenDelegateThrows_ShouldNotPropagate()
    {
        var sut = new AsyncRelayCommand(() => throw new InvalidOperationException("boom"));

        var exception = Record.Exception(() => sut.Execute(null));
        await WaitUntilAsync(() => sut.CanExecute(null));
        Assert.Null(exception);
    }

    [Fact]
    public async Task AsyncRelayCommand_AfterThrowingExecution_CanExecuteShouldBecomeTrueAgain()
    {
        var sut = new AsyncRelayCommand(() => throw new InvalidOperationException("boom"));

        sut.Execute(null);
        await WaitUntilAsync(() => sut.CanExecute(null));

        Assert.True(sut.CanExecute(null));
    }

    [Fact]
    public async Task AsyncRelayCommand_DuringExecution_CanExecuteShouldBeFalse()
    {
        var tcs = new TaskCompletionSource();
        var sut = new AsyncRelayCommand(() => tcs.Task);

        sut.Execute(null);

        Assert.False(sut.CanExecute(null));

        tcs.SetResult();
        await WaitUntilAsync(() => sut.CanExecute(null));
        Assert.True(sut.CanExecute(null));
    }

    [Fact]
    public async Task AsyncRelayCommandOfT_Execute_WhenDelegateThrows_ShouldNotPropagate()
    {
        var sut = new AsyncRelayCommand<int?>(_ => throw new InvalidOperationException("boom"));

        var exception = Record.Exception(() => sut.Execute(1));
        await WaitUntilAsync(() => sut.CanExecute(null));
        Assert.Null(exception);
    }

    [Fact]
    public async Task AsyncRelayCommandOfT_AfterThrowingExecution_CanExecuteShouldBecomeTrueAgain()
    {
        var sut = new AsyncRelayCommand<int?>(_ => throw new InvalidOperationException("boom"));

        sut.Execute(1);
        await WaitUntilAsync(() => sut.CanExecute(null));

        Assert.True(sut.CanExecute(null));
    }

    [Fact]
    public async Task AsyncRelayCommandOfT_DuringExecution_CanExecuteShouldBeFalse()
    {
        var tcs = new TaskCompletionSource();
        var sut = new AsyncRelayCommand<int?>(_ => tcs.Task);

        sut.Execute(1);

        Assert.False(sut.CanExecute(null));

        tcs.SetResult();
        await WaitUntilAsync(() => sut.CanExecute(null));
        Assert.True(sut.CanExecute(null));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(1);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }
}
