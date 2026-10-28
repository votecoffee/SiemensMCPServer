using System;
using System.IO;
using System.Linq;
using System.Threading;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeLegacyAdmissionTests
{
    [Fact]
    public void OnlyExactReviewedLegacyAndCfSourceSnapshotsAreCovered()
    {
        Assert.Equal(NativeLegacyWriterScope.BackendSha256, NativeLegacyWriterScope.BackendFor(NativeLegacyWriterScope.Version, NativeLegacyWriterScope.SnapshotSha256));
        Assert.Equal(NativeLegacyWriterScope.CfBackendSha256, NativeLegacyWriterScope.BackendFor(NativeLegacyWriterScope.CfVersion, NativeLegacyWriterScope.CfSnapshotSha256));
        Assert.Throws<IOException>(() => NativeLegacyWriterScope.BackendFor(NativeLegacyWriterScope.CfVersion, NativeLegacyWriterScope.SnapshotSha256));
        Assert.Throws<IOException>(() => NativeLegacyWriterScope.BackendFor("unknown", NativeLegacyWriterScope.CfSnapshotSha256));
    }
    [Theory]
    [InlineData(false, false, 0, "", false)]
    [InlineData(true, false, 0, "", true)]
    [InlineData(true, true, 1, "same", true)]
    [InlineData(true, true, 2, "same", false)]
    [InlineData(true, true, 1, "other", false)]
    public void UnverifiableLiveActorsRequireExactUserAndSessionScope(bool complete, bool present, int session, string sid, bool covered)
    {
        var owner = new IndexOwner { Pid = 123, CreationFileTime = "134000000000000123", Image = @"C:\fixture\SiemensMCPServer.NativeLauncher.exe" };
        var observation = new LegacyWriterObservation { Complete = complete, Present = present, CreationLowerBound = 134000000000000120, PrecisionTicks = 10, Session = session, Sid = sid };
        Assert.Equal(covered, NativeLegacyWriterScope.Covered(owner, observation, 1, "same"));
        Assert.Equal("134000000000000123", owner.CreationFileTime); // original identity/UNKNOWN outcome is never rewritten
    }
    [Fact]
    public void PositiveDifferentCreationOnlyExcludesWriterAndMicrosecondRoundingDoesNotInventReuse()
    {
        var owner = new IndexOwner { Pid = 123, CreationFileTime = "134000000000000123", Image = @"C:\fixture\SiemensMCPServer.NativeLauncher.exe" };
        var current = new LegacyWriterObservation { Complete = true, Present = true, CreationLowerBound = 134000000001000000, PrecisionTicks = 10, Session = 0, Sid = "other" };
        Assert.True(NativeLegacyWriterScope.Covered(owner, current, 1, "same"));
        current.CreationLowerBound = 134000000000000120;
        Assert.False(NativeLegacyWriterScope.Covered(owner, current, 1, "same"));
        current.PrecisionTicks = 0; Assert.False(NativeLegacyWriterScope.Covered(owner, current, 1, "same"));
    }
    [Fact]
    public void ExactHandlePrecisionRequiresMatchingScopeAndOnlyDistinctBirthExcludesWriter()
    {
        var owner = new IndexOwner { Pid = 123, CreationFileTime = "134000000000000123", Image = @"C:\fixture\SiemensMCPServer.NativeLauncher.exe" };
        var current = new LegacyWriterObservation { Complete = true, Present = true, CreationLowerBound = 134000000000000123, PrecisionTicks = 1, Session = 1, Sid = "same" };
        Assert.True(NativeLegacyWriterScope.Covered(owner, current, 1, "same"));
        Assert.False(NativeLegacyWriterScope.Covered(owner, current, 2, "same"));
        Assert.False(NativeLegacyWriterScope.Covered(owner, current, 1, "other"));
        current.CreationLowerBound++;
        Assert.True(NativeLegacyWriterScope.Covered(owner, current, 2, "other"));
        current.Complete = false;
        Assert.False(NativeLegacyWriterScope.Covered(owner, current, 1, "same"));
    }
    [Theory]
    [InlineData("attached", "released", false, null, false)]
    [InlineData("attached", "released", true, null, false)]
    [InlineData("private", "terminated", false, "terminated", false)]
    [InlineData("private", "terminated", false, "uncertain", true)]
    [InlineData("private", "active", false, null, true)]
    public void OrphansAndUncertainResourcesRemainWriterBarriers(string ownership, string state, bool barrier, string? receipt, bool expected)
        => Assert.Equal(expected, NativeIndexMaintenance.MemberCanWrite(ownership, state, barrier, receipt));
    [Fact]
    public void FullFenceExcludesConcurrentAcquisitionAndReleasesEveryLease()
    {
        string[] names = Enumerable.Range(0, 16).Select(i => "Local\\SiemensLegacyControl-" + Guid.NewGuid().ToString("N") + "-" + i).ToArray();
        using (var fence = new NativeLegacyAdmissionFence(names)) Assert.Equal(0, Contender(names));
        Assert.Equal(16, Contender(names));
    }
    [Fact]
    public void CfFourWorkspaceNamesAreAlreadyInsideTheSameSixteenLeaseFence()
    {
        string[] names = Enumerable.Range(0, 16).Select(i => "Local\\SiemensCfSubset-" + Guid.NewGuid().ToString("N") + "-" + i).ToArray();
        using (var fence = new NativeLegacyAdmissionFence(names)) Assert.Equal(0, Contender(names.Take(4).ToArray()));
        Assert.Equal(4, Contender(names.Take(4).ToArray()));
    }
    [Fact]
    public void HeldLeaseRefusesWithoutWaitingAndReleasesPartialAcquisitions()
    {
        string[] names = Enumerable.Range(0, 16).Select(i => "Local\\SiemensLegacyBusy-" + Guid.NewGuid().ToString("N") + "-" + i).ToArray();
        using var ready = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var owner = new Thread(() => { using var m = new Mutex(false, names[7]); m.WaitOne(); ready.Set(); release.Wait(); m.ReleaseMutex(); });
        owner.Start(); Assert.True(ready.Wait(3000));
        try {
            Assert.Throws<IOException>(() => new NativeLegacyAdmissionFence(names));
            Assert.Equal(15, Contender(names)); // all partial acquisitions were released; the original seventh is untouched
        } finally { release.Set(); Assert.True(owner.Join(3000)); }
        Assert.Equal(16, Contender(names));
    }
    [Fact]
    public void ReentrantOwnershipIsNotMistakenForExclusion()
    {
        string[] names = Enumerable.Range(0, 16).Select(i => "Local\\SiemensLegacyReentrant-" + Guid.NewGuid().ToString("N") + "-" + i).ToArray();
        using var own = new Mutex(false, names[3]); own.WaitOne();
        try { Assert.Throws<IOException>(() => new NativeLegacyAdmissionFence(names)); Assert.Equal(15, Contender(names)); }
        finally { own.ReleaseMutex(); }
        Assert.Equal(16, Contender(names));
    }
    internal static int Contender(string[] names)
    {
        int acquired = 0; Exception? error = null;
        var thread = new Thread(() => {
            try { foreach (string name in names) { using var m = new Mutex(false, name); bool owned; try { owned = m.WaitOne(0); } catch (AbandonedMutexException) { owned = true; } if (owned) { acquired++; m.ReleaseMutex(); } } }
            catch (Exception ex) { error = ex; }
        });
        thread.Start(); Assert.True(thread.Join(3000)); Assert.Null(error); return acquired;
    }
}
