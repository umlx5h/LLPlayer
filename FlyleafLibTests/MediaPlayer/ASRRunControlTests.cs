using AwesomeAssertions;
using AwesomeAssertions.Execution;

namespace FlyleafLib.MediaPlayer;

public class ASRRunControlTests(ASRDispatcherFixture dispatcher) : IClassFixture<ASRDispatcherFixture>
{
    [Fact]
    public async Task PauseAndResumeNotifyOnTheWpfDispatcher()
    {
        using ASRRunControl control = new();
        TaskCompletionSource<bool> paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        control.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(control.IsPaused))
                (control.IsPaused ? paused : resumed).TrySetResult(dispatcher.CheckAccess());
        };

        control.Pause().Should().BeTrue();
        (await paused.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Should().BeTrue();
        control.Resume().Should().BeTrue();
        (await resumed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Should().BeTrue();
    }

    [Fact]
    public void PauseAndResumeKeepsTheSessionActiveAcrossMultipleRounds()
    {
        using ASRRunControl control = new();

        for (int i = 0; i < 3; i++)
        {
            control.Pause().Should().BeTrue();
            control.IsPaused.Should().BeTrue();
            control.IsActive.Should().BeTrue();

            control.Resume().Should().BeTrue();
            control.IsPaused.Should().BeFalse();
        }

        control.Complete();
        using (new AssertionScope())
        {
            control.IsActive.Should().BeFalse();
            control.Pause().Should().BeFalse();
            control.Resume().Should().BeFalse();
        }
    }

    [Fact]
    public async Task PausedWorkWaitsUntilResumedAndCanBeCanceled()
    {
        using CancellationTokenSource cancellation = new();
        using ASRRunControl control = new(cancellation.Token);
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool continued = false;

        control.Pause().Should().BeTrue();
        Task work = Task.Run(async () =>
        {
            entered.TrySetResult();
            await control.WaitUntilResumedAsync(control.Token);
            continued = true;
        }, TestContext.Current.CancellationToken);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        continued.Should().BeFalse();

        control.Resume().Should().BeTrue();
        await work.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        continued.Should().BeTrue();

        control.Pause().Should().BeTrue();
        Task canceledWork = control.WaitUntilResumedAsync(control.Token).AsTask();
        cancellation.Cancel();

        await Xunit.Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await canceledWork);
        control.IsActive.Should().BeFalse();
    }
}
