using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexWakeupTests
{
    [Fact]
    public async Task RequestsCoalesceAndOnlyTwoDelayedFreshAttemptsAreAllowed()
    {
        using var release = new SemaphoreSlim(0); using var waiting = new SemaphoreSlim(0);
        int attempts = 0, delays = 0, queued = 0;
        var lane = new NativeIndexWakeup(async token => { Interlocked.Increment(ref delays); waiting.Release(); await release.WaitAsync(token); });
        Assert.True(lane.Request(() => { Interlocked.Increment(ref attempts); return true; }, CancellationToken.None, () => queued++));
        await waiting.WaitAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(lane.Request(() => throw new Exception("must coalesce"), CancellationToken.None, () => queued++));
        release.Release(); await waiting.WaitAsync().WaitAsync(TimeSpan.FromSeconds(3)); release.Release();
        await lane.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(3, attempts); Assert.Equal(2, delays); Assert.Equal(1, queued);
        Assert.False(lane.Request(() => true, CancellationToken.None, () => queued++)); // original cooldown retained after exhaustion
    }

    [Fact]
    public async Task HostStopCancelsThePendingWakeupWithoutAnotherAttempt()
    {
        using var stopping = new CancellationTokenSource(); var waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); int attempts = 0;
        var lane = new NativeIndexWakeup(token => { waiting.SetResult(true); return Task.Delay(Timeout.Infinite, token); });
        Assert.True(lane.Request(() => { attempts++; return true; }, stopping.Token, () => { }));
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(3)); stopping.Cancel(); await lane.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(1, attempts); Assert.False(lane.Request(() => true, stopping.Token, () => throw new Exception("stopped")));
    }

    [Fact]
    public async Task AnIneligibleOutcomeNeverQueuesADelayedAttempt()
    {
        int attempts = 0; var lane = new NativeIndexWakeup(_ => throw new Exception("no timer after ineligible outcome"));
        Assert.True(lane.Request(() => { attempts++; return false; }, CancellationToken.None, () => { }));
        await lane.Completion.WaitAsync(TimeSpan.FromSeconds(3)); Assert.Equal(1, attempts);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void AWriteRiskOrHostStopMakesEvenASharingRefusalIneligible(bool writeRisk, bool stopped, bool expected)
    {
        using var stopping = new CancellationTokenSource(); if (stopped) stopping.Cancel();
        var state = new NativeIndexMaintenance.AutomaticAttempt { WritesStarted = writeRisk };
        Assert.Equal(expected, NativeIndexMaintenance.Retryable(state, new IOException("synthetic sharing refusal", unchecked((int)0x80070020)), stopping.Token));
        Assert.False(NativeIndexMaintenance.Retryable(state, new IOException("Commit deadline exceeded; preserve partial batch and do not retry."), stopping.Token));
        Assert.False(NativeIndexMaintenance.Retryable(state, new IOException("Claim preimage changed; preserved."), stopping.Token));
        Assert.False(NativeIndexMaintenance.Retryable(state, new IOException("Bounded index scan deadline exceeded; no commit."), stopping.Token));
    }
}
