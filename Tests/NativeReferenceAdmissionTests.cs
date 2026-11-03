using System;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class NativeReferenceAdmissionTests
{
    private sealed class Lease : IDisposable
    {
        internal bool Closed;
        public void Dispose() => Closed = true;
    }
    [Fact] public void DrainedMemoryHoldReleasesFenceAndNextWorkMustReacquireIt()
    {
        var admission = new NativeReferenceAdmission(); var first = new Lease();
        admission.Enter(() => first);
        admission.Drain(false);
        Assert.True(admission.Held); Assert.False(first.Closed); Assert.False(admission.Drained);
        admission.Drain(true);
        Assert.False(admission.Held); Assert.True(first.Closed); Assert.True(admission.Drained);
        Assert.Throws<InvalidOperationException>(() => admission.Enter(() => throw new InvalidOperationException("Maintenance owns the fence; no dispatch.")));
        Assert.False(admission.Held); Assert.True(admission.Drained);
        var next = new Lease(); admission.Enter(() => next);
        Assert.True(admission.Held); Assert.False(admission.Drained);
        admission.Enter(() => throw new Exception("An active writer must be reused."));
        admission.Drain(false); Assert.False(next.Closed);
        admission.Drain(true); Assert.True(next.Closed);
    }
}
