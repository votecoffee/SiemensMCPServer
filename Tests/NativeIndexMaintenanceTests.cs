using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexMaintenanceTests
{
    private static string[] FixtureNames(NativeReferenceFence fence) => Enumerable.Range(0, 16).Select(i => "Local\\SiemensIndexFixture-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(fence.Root)) + "-" + i).ToArray();
    private static object ApplyFixture(NativeReferenceFence fence, IndexPlan plan, bool restore = false, Func<IndexClaim, bool>? legacyCoverage = null)
        => NativeIndexMaintenance.Apply(fence, plan, restore, FixtureNames(fence), legacyCoverage);
    [Theory]
    [InlineData(0, 32, 0)]
    [InlineData(96, 32, 0)]
    [InlineData(97, 32, 1)]
    [InlineData(128, 32, 32)]
    [InlineData(128, 64, 64)]
    public void ReserveDependsOnMetadataCapacityOnly(int active, int reserve, int expected) => Assert.Equal(expected, NativeIndexMaintenance.Needed(active, reserve));

    [Theory]
    [InlineData(129, 32)]
    [InlineData(128, 0)]
    [InlineData(128, 65)]
    public void OriginalIndexAndConfigurationBoundsAreNotRaised(int active, int reserve) => Assert.Throws<ArgumentOutOfRangeException>(() => NativeIndexMaintenance.Needed(active, reserve));

    [Fact]
    public void MutexIncludesTheExactLauncherTrailingSeparatorAndPriorAlias()
    {
        string root = @"C:\fixture\Native";
        string[] names = NativeIndexMaintenance.MutexNames(root);
        Assert.Equal(2, names.Length);
        foreach (string path in new[] { root, root + "\\" }) Assert.Contains("Local\\SiemensNativeLauncherLedger-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())), names);
    }

    [Fact]
    public void DuplicatePropertiesAndInventedExitOutcomesRefuse()
    {
        Assert.Throws<InvalidDataException>(() => NativeIndexMaintenance.Decode<IndexPlan>(Encoding.UTF8.GetBytes("{\"root\":\"a\",\"root\":\"b\"}")));
        var fence = new NativeReferenceFence(Path.Combine(Path.GetTempPath(), "never-created-index"));
        Assert.Throws<InvalidDataException>(() => ApplyFixture(fence, new IndexPlan { Root = fence.Root, Batch = new string('a', 32), Reserve = 32, OriginalExit = "0" }));
    }

    [Fact]
    public void LifecycleClassificationRejectsUnknownPayloadInsteadOfHidingReferences()
    {
        string root = Path.GetTempPath().TrimEnd('\\');
        var owner = new IndexOwner { Pid = 123, CreationFileTime = "134000000000000123", Image = @"C:\fixture\SiemensMCPServer.NativeLauncher.exe" };
        string relative = "state/launcher-stages/123-134000000000000123.jsonl";
        var identity = new { pid = owner.Pid, creationFileTime = owner.CreationFileTime, image = owner.Image };
        var valid = new { format = "siemens-native-stage-v1", utc = "2026-10-28T12:00:00Z", identity, stage = "main-return-intent", details = new { code = 125 }, observedTerminal = "UNKNOWN", nativeOutcome = "Inspect native journals separately; this is lifecycle metadata." };
        Assert.True(NativeIndexMaintenance.LifecycleOnly(root, relative, JsonSerializer.SerializeToUtf8Bytes(valid)));
        var unknown = new { format = valid.format, utc = valid.utc, identity, stage = valid.stage, details = new { code = 125, nativePayload = "must remain a reference" }, observedTerminal = "UNKNOWN", nativeOutcome = valid.nativeOutcome };
        Assert.Throws<InvalidDataException>(() => NativeIndexMaintenance.LifecycleOnly(root, relative, JsonSerializer.SerializeToUtf8Bytes(unknown)));
        Assert.False(NativeIndexMaintenance.LifecycleOnly(root, "state/sessions/native.json", JsonSerializer.SerializeToUtf8Bytes(valid)));
    }

    // Exactly one filesystem control. It only creates retained, harmless files;
    // it never invokes an MCP executable, worker, TIA, or a production root.
    [Fact]
    public void OneHarmlessFilesystemControlPreservesClaimsAndExercisesFencesAndRestore()
    {
        string root = Path.Combine(Path.GetTempPath(), "SiemensIndexControl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "state", "active"));
        Directory.CreateDirectory(Path.Combine(root, "state", "sessions"));
        Directory.CreateDirectory(Path.Combine(root, "state", "registry", "resources"));
        Directory.CreateDirectory(Path.Combine(root, "r"));
        File.WriteAllText(Path.Combine(root, "state", "registry", "resources", "ledger.lock"), "0");
        IndexClaim Claim(int index) => new IndexClaim { SchemaVersion = 1, Generation = index.ToString("x32"), SnapshotSha256 = new string('a', 64), Version = "sanitized-fixture", State = "active", NativeOutcome = "Inspect native journals separately", Owner = new IndexOwner { Pid = int.MaxValue - index, CreationFileTime = (134000000000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture), Image = Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe") } };
        for (int i = 1; i <= 128; i++) NativeIndexMaintenance.WriteNew(Path.Combine(root, "state", "active", i.ToString("x32") + ".json"), Claim(i));
        string protectedId = 1.ToString("x32");
        byte[] nativeReference = Encoding.UTF8.GetBytes("{\"retainedNativePlan\":\"" + protectedId + "\"}");
        string reference = Path.Combine(root, "state", "sessions", "native-reference.json"); File.WriteAllBytes(reference, nativeReference);
        var fence = new NativeReferenceFence(root);
        string livePath = Path.Combine(root, "state", "active", 128.ToString("x32") + ".json");
        File.Copy(livePath, Path.Combine(root, "r", "original-claim.json"));
        var live = Claim(128); live.Owner = IndexOwner.Current(); File.WriteAllBytes(livePath, JsonSerializer.SerializeToUtf8Bytes(live, NativeIndexMaintenance.Json));
        var blocked = NativeIndexMaintenance.Prepare(fence, 32);
        Assert.Contains(blocked.Blockers, b => b.StartsWith("legacy-or-unverifiable-writer:", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => ApplyFixture(fence, blocked));
        // Model the separately audited source/scope proof. No production names,
        // WMI query, legacy executable or native process is used by this control.
        bool applying = false, excludedDuringScan = false, delayedOwnerAudit = false;
        int ownerChecks = 0;
        Func<IndexClaim, bool> coverage = claim => {
            if (applying) {
                Assert.Equal(0, NativeLegacyAdmissionTests.Contender(FixtureNames(fence))); excludedDuringScan = true;
                if (++ownerChecks == 2) {
                    // A slow full-owner audit must remain fenced but must not
                    // consume the short launcher commit's 500ms allowance.
                    System.Threading.Thread.Sleep(650); delayedOwnerAudit = true;
                    Assert.Equal(0, NativeLegacyAdmissionTests.Contender(FixtureNames(fence)));
                }
            }
            return claim.Generation == live.Generation;
        };
        var bridged = NativeIndexMaintenance.Prepare(fence, 32, coverage);
        Assert.Empty(bridged.Blockers); Assert.Contains(live.Generation, bridged.ProtectedLegacyIds);
        Assert.DoesNotContain(bridged.Selected, e => e.Claim.Generation == live.Generation);
        byte[] liveBefore = File.ReadAllBytes(livePath);
        applying = true;
        ApplyFixture(fence, bridged, legacyCoverage: coverage);
        Assert.True(excludedDuringScan); Assert.True(delayedOwnerAudit);
        Assert.Equal(liveBefore, File.ReadAllBytes(livePath));
        ApplyFixture(fence, bridged, restore: true, legacyCoverage: coverage);
        File.Copy(Path.Combine(root, "r", "original-claim.json"), livePath, true); // fixture setup, never a production claim

        var stale = NativeIndexMaintenance.Prepare(fence, 32);
        using (var first = fence.Writer()) {
            using var second = fence.Writer(); // parallel writers coexist, maintenance does not
            Assert.Throws<IOException>(() => ApplyFixture(fence, stale));
        }
        Assert.Throws<IOException>(() => ApplyFixture(fence, stale)); // changed epoch after writers drained
        var plan = NativeIndexMaintenance.Prepare(fence, 32);
        Assert.Empty(plan.Blockers); Assert.Equal(32, plan.Selected.Length);
        Assert.DoesNotContain(plan.Selected, e => e.Claim.Generation == protectedId);
        plan.Selected[0].Preimage.Sha256 = new string('0', 64);
        Assert.Throws<IOException>(() => ApplyFixture(fence, plan));
        Assert.False(Directory.Exists(Path.Combine(root, "state", "retained-inactive", plan.Batch)));

        plan = NativeIndexMaintenance.Prepare(fence, 32);
        string[] originalIds = plan.ActiveIds;
        ApplyFixture(fence, plan);
        Assert.Equal(96, Directory.GetFiles(Path.Combine(root, "state", "active"), "*.json").Length);
        foreach (var entry in plan.Selected) {
            string path = Path.Combine(root, "state", "retained-inactive", plan.Batch, entry.Claim.Generation + ".json");
            using var file = new NativeIndexWindows.FileLease(path); file.Read(32768, out var after);
            Assert.True(after.Same(entry.Preimage), "Bytes, file ID, volume, ACL and all four timestamps must match.");
        }
        Assert.Equal(nativeReference, File.ReadAllBytes(reference));
        ApplyFixture(fence, plan, restore: true);
        Assert.Equal(originalIds, Directory.GetFiles(Path.Combine(root, "state", "active"), "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(p => p, StringComparer.Ordinal).ToArray());
        Assert.Throws<IOException>(() => ApplyFixture(fence, plan, restore: true));
        Assert.Throws<IOException>(() => ApplyFixture(fence, plan));
        string evidence = File.ReadAllText(Path.Combine(root, "state", "retained-inactive", plan.Batch, "retained.json"));
        Assert.Contains("UNKNOWN", evidence); Assert.Contains("\"nativeUncertaintyCleared\": false", evidence);
        Console.WriteLine("Retained harmless index control: " + root);
    }
}
