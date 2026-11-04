using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexManualBudgetTests
{
    // Controlled elapsed values avoid a wall-clock sleep or a production retry.
    private static void OldDeadline(long elapsed)
    { if (elapsed > 10000) throw new IOException("Bounded index scan deadline exceeded; no commit."); }

    [Fact]
    public void ManualBudgetKeepsAutomaticBoundaryCancellationAndFreshStalePlanRefusal()
    {
        long[] elapsed = { 0, 10000, 10001, 15000, 30000, 30001 };
        foreach (long value in elapsed) {
            var old = Record.Exception(() => OldDeadline(value));
            var automatic = Record.Exception(() => NativeIndexScanBudget.Check(value, NativeIndexScanMode.Automatic));
            Assert.Equal(old?.GetType(), automatic?.GetType()); Assert.Equal(old?.Message, automatic?.Message);
        }
        NativeIndexScanBudget.Check(15000, NativeIndexScanMode.Manual);
        NativeIndexScanBudget.Check(30000, NativeIndexScanMode.Manual);
        Assert.Equal(NativeIndexScanBudget.ManualExceeded, Assert.Throws<IOException>(() => NativeIndexScanBudget.Check(30001, NativeIndexScanMode.Manual)).Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeIndexScanBudget.Check(15000, (NativeIndexScanMode)2));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => NativeIndexScanBudget.Check(15000, NativeIndexScanMode.Manual, cancelled.Token));

        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "ManualBudgetControl-" + Guid.NewGuid().ToString("N"));
        string active = Path.Combine(root, "state", "active"); Directory.CreateDirectory(active);
        var originals = new Dictionary<string, NativeIndexWindows.Snapshot>();
        for (int n = 1; n <= 97; n++) {
            var claim = new IndexClaim { SchemaVersion = 1, Generation = n.ToString("x32"), SnapshotSha256 = new string('a', 64), Version = "sanitized-manual-budget-control", State = "active", NativeOutcome = "UNKNOWN; synthetic fixture only",
                Owner = new IndexOwner { Pid = int.MaxValue - n, CreationFileTime = (134000000000000000L + n).ToString(), Image = Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe") } };
            string path = Path.Combine(active, claim.Generation + ".json"); NativeIndexMaintenance.WriteNew(path, claim);
            using var file = new NativeIndexWindows.FileLease(path); file.Read(32768, out var metadata); originals.Add(path, metadata);
        }
        string reference = Path.Combine(root, "reference.txt"); File.WriteAllText(reference, "complete original inventory", new UTF8Encoding(false));
        var fence = new NativeReferenceFence(root);
        var plan = NativeIndexMaintenance.PrepareManual(fence, 32, _ => false);
        Assert.Empty(plan.Blockers); Assert.Single(plan.Selected); Assert.Equal("UNKNOWN", plan.OriginalExit); Assert.False(plan.NativeUncertaintyCleared);
        File.WriteAllText(reference, "changed current inventory", new UTF8Encoding(false));
        string prefix = "Local\\SiemensManualBudgetControl-" + Guid.NewGuid().ToString("N") + "-";
        string[] names = Enumerable.Range(0, 16).Select(n => prefix + n).ToArray();
        var stale = Assert.Throws<IOException>(() => NativeIndexMaintenance.ApplyManual(fence, plan, legacyNames: names, legacyCoverage: _ => false));
        Assert.Equal("Reference snapshot changed; prepare a new reviewed plan.", stale.Message);
        Assert.Throws<OperationCanceledException>(() => NativeIndexMaintenance.PrepareManual(fence, 32, _ => false, stopping: cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => NativeIndexMaintenance.ApplyManual(fence, plan, legacyNames: names, legacyCoverage: _ => false, stopping: cancelled.Token));
        Assert.False(Directory.Exists(Path.Combine(root, "state", "retained-inactive")));
        Assert.Equal(97, Directory.GetFiles(active, "*.json").Length);
        foreach (var original in originals) { using var file = new NativeIndexWindows.FileLease(original.Key); file.Read(32768, out var after); Assert.True(after.Same(original.Value)); }
        using (fence.Writer()) { } // all original validation exclusions were released
        Console.WriteLine(JsonSerializer.Serialize(new { state = "manual-budget-boundary-cancellation-and-stale-plan-passed", automaticBoundaryOracleCases = elapsed.Length, automaticBudgetMilliseconds = NativeIndexScanBudget.AutomaticMilliseconds, manualBudgetMilliseconds = NativeIndexScanBudget.ManualMilliseconds, acceptedManualElapsedMilliseconds = 30000, refusedManualElapsedMilliseconds = 30001, invalidModeRefused = true, cancellationRefusedBeforeIntent = true, freshApplyStaleInventoryRefused = true, originalClaims = 97, allOriginalClaimsMetadataPreserved = true, moves = 0, nativeCalls = 0, productionScanTested = false }));
    }
}
