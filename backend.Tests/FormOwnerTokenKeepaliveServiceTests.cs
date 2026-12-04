using Backend.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Backend.Tests;

public class FormOwnerTokenKeepaliveServiceTests
{
    [Fact]
    public async Task StartAsync_RefreshesAtStartWithoutWaitingForTheInterval()
    {
        var firstRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FormOwnerTokenKeepaliveService(
            _ =>
            {
                firstRun.TrySetResult();
                return Task.CompletedTask;
            },
            NullLogger<FormOwnerTokenKeepaliveService>.Instance,
            TimeSpan.FromDays(1),
            TimeSpan.Zero);

        await service.StartAsync(CancellationToken.None);
        try
        {
            await firstRun.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task StartAsync_KeepsRefreshingAfterAFailedRun()
    {
        var runs = 0;
        var secondRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FormOwnerTokenKeepaliveService(
            _ =>
            {
                if (Interlocked.Increment(ref runs) == 1)
                {
                    throw new InvalidOperationException("database unavailable");
                }

                secondRun.TrySetResult();
                return Task.CompletedTask;
            },
            NullLogger<FormOwnerTokenKeepaliveService>.Instance,
            TimeSpan.FromMilliseconds(50),
            TimeSpan.Zero);

        await service.StartAsync(CancellationToken.None);
        try
        {
            await secondRun.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
