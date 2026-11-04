using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeStdioCoverageTests
{
    [Fact]
    public void Exact010313OwnerStillRequiresMatchingScopeAndBothWriterExclusions()
    {
        Assert.Equal(NativeLegacyWriterScope.StdioBackendSha256, NativeLegacyWriterScope.BackendFor(NativeLegacyWriterScope.StdioVersion, NativeLegacyWriterScope.StdioSnapshotSha256));
        Assert.Throws<IOException>(() => NativeLegacyWriterScope.BackendFor(NativeLegacyWriterScope.StdioVersion, NativeLegacyWriterScope.CfSnapshotSha256));
        Assert.Throws<IOException>(() => NativeLegacyWriterScope.BackendFor("26.1104.010314", NativeLegacyWriterScope.StdioSnapshotSha256));
        var owner = new IndexOwner { Pid = 123, CreationFileTime = "134000000000000123", Image = @"C:\fixture\SiemensMCPServer.NativeLauncher.exe" };
        var observed = new LegacyWriterObservation { Complete = true, Present = true, CreationLowerBound = 134000000000000123, PrecisionTicks = 1, Session = 1, Sid = "fixture-sid" };
        Assert.True(NativeLegacyWriterScope.Covered(owner, observed, 1, "fixture-sid"));
        Assert.False(NativeLegacyWriterScope.Covered(owner, observed, 2, "fixture-sid"));
        Assert.False(NativeLegacyWriterScope.Covered(owner, observed, 1, "another-sid"));
        observed.Complete = false; Assert.False(NativeLegacyWriterScope.Covered(owner, observed, 1, "fixture-sid"));

        string prefix = "Local\\Siemens010313CoverageControl-" + Guid.NewGuid().ToString("N") + "-";
        string[] names = Enumerable.Range(0, 16).Select(n => prefix + n).ToArray();
        using var ready = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        Exception? producerFailure = null;
        var producer = new Thread(() => {
            try { using var lease = new Mutex(false, names[3]); Assert.True(lease.WaitOne(0)); try { ready.Set(); Assert.True(release.Wait(5000)); } finally { lease.ReleaseMutex(); } }
            catch (Exception error) { producerFailure = error; ready.Set(); }
        });
        producer.Start(); Assert.True(ready.Wait(3000));
        try {
            Assert.Null(producerFailure);
            Assert.Throws<IOException>(() => new NativeLegacyAdmissionFence(names));
            Assert.Equal(15, NativeLegacyAdmissionTests.Contender(names));
        } finally { release.Set(); Assert.True(producer.Join(3000)); }
        Assert.Null(producerFailure);
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "010313CoverageControl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); var references = new NativeReferenceFence(root);
        using (references.Exclusive())
        using (var maintenance = new NativeLegacyAdmissionFence(names)) {
            Assert.Equal(0, NativeLegacyAdmissionTests.Contender(names.Take(4).ToArray()));
            Assert.Throws<IOException>(() => references.Writer());
        }
        Assert.Equal(16, NativeLegacyAdmissionTests.Contender(names));
        using (references.Writer()) { }
        Console.WriteLine(JsonSerializer.Serialize(new { state = "010313-compatible-lease-contract-control-passed", acceptedVersion = NativeLegacyWriterScope.StdioVersion, snapshotSha256 = NativeLegacyWriterScope.StdioSnapshotSha256, backendSha256 = NativeLegacyWriterScope.StdioBackendSha256, sameScopeCovered = true, foreignScopeAndIncompleteObservationRefused = true, mismatchedVersionSnapshotRefused = true, heldExecutionLeaseRefused = true, futureFourSlotDispatchBlocked = true, referenceWriterBlocked = true, allSixteenFixtureLeasesReleased = true, realOldRuntimeBinaryExecuted = false, productionLocksAcquired = false, nativeCalls = 0 }));
    }
}
