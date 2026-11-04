using System;
using System.Threading;
using SiemensMCPServer.Mcp;
using Xunit;

public class LocalWorkerIdleRetirementTests
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (LocalWorkerIdleRetirement idle, WeakReference payload) CreateTimerInsideRequestContext()
    {
        var ambient = new AsyncLocal<object?> { Value = new byte[16 * 1024 * 1024] };
        var weak = new WeakReference(ambient.Value);
        var idle = new LocalWorkerIdleRetirement(30, () => true);
        ambient.Value = null; return (idle, weak);
    }
    [Fact] public void IdleTimerDoesNotCaptureTheCreatingRequestContext()
    {
        var created = CreateTimerInsideRequestContext(); using var idle = created.idle;
        Assert.True(SpinWait.SpinUntil(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return !created.payload.IsAlive; }, TimeSpan.FromSeconds(3)));
    }
    [Fact] public void ActiveAndProtectedWorkPreventsRetirementAndNewWorkRearmsIt()
    {
        long now = 0; int drains = 0; bool protectedNative = false;
        using var idle = new LocalWorkerIdleRetirement(30, () => { if (protectedNative) return false; drains++; return true; }, () => now, automatic: false);
        now = 100000; idle.Check(); Assert.Equal(0, drains);
        idle.Enter(); now += 100000; idle.Check(); Assert.Equal(0, drains);
        idle.Leave(); now += 29999; idle.Check(); Assert.Equal(0, drains);
        protectedNative = true; now++; idle.Check(); Assert.Equal(0, drains);
        protectedNative = false; idle.Check(); Assert.Equal(1, drains);
        now += 100000; idle.Check(); Assert.Equal(1, drains);
        idle.Enter(); idle.Leave(); now += 30000; idle.Check(); Assert.Equal(2, drains);
        idle.Dispose(); idle.Enter(); idle.Leave(); now += 30000; idle.Check(); Assert.Equal(2, drains);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void DisabledOrUncertainCleanupNeverAutomaticallyRetries(bool fails)
    {
        long now = 0; int attempts = 0;
        using var idle = new LocalWorkerIdleRetirement(fails ? 1 : 0, () => { attempts++; throw new InvalidOperationException("Original cleanup outcome remains unknown."); }, () => now, automatic: false);
        idle.Enter(); idle.Leave(); now = 10000; idle.Check(); idle.Check();
        idle.Enter(); idle.Leave(); now += 10000; idle.Check();
        Assert.Equal(fails ? 1 : 0, attempts);
    }
}
