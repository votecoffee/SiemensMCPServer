using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexSnapshotRaceTests
{
    // These controls retain only synthetic files for diagnosis. They never
    // invoke an MCP executable or use production roots/admission names.
    private sealed class Fixture
    {
        internal readonly string Root;
        internal readonly NativeReferenceFence Fence;
        internal readonly Dictionary<string, byte[]> Originals = new();
        internal Fixture()
        {
            string parent = Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath();
            Root = Path.Combine(parent, "SnapshotRace-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "state", "active"));
            Directory.CreateDirectory(Path.Combine(Root, "state", "launcher-stages"));
            Fence = new NativeReferenceFence(Root);
            for (int i = 1; i <= 97; i++) Add(i);
        }
        internal IndexClaim Add(int index, IndexOwner? owner = null)
        {
            var claim = new IndexClaim {
                SchemaVersion = 1, Generation = index.ToString("x32"), SnapshotSha256 = new string('a', 64),
                Version = "sanitized-snapshot-control", State = "active", ExitCode = null,
                NativeOutcome = "Original native outcome remains UNKNOWN",
                Owner = owner ?? new IndexOwner { Pid = int.MaxValue - index,
                    CreationFileTime = (134000000000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Image = Path.Combine(Root, "SiemensMCPServer.NativeLauncher.exe") }
            };
            byte[] raw = JsonSerializer.SerializeToUtf8Bytes(claim, NativeIndexMaintenance.Json);
            string path = Path.Combine(Root, "state", "active", claim.Generation + ".json");
            File.WriteAllBytes(path, raw); Originals.Add(path, raw); return claim;
        }
        internal object Apply(IndexPlan plan)
        {
            string prefix = "Local\\SiemensSnapshotControl-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(Root)) + "-";
            return NativeIndexMaintenance.Apply(Fence, plan,
                legacyNames: Enumerable.Range(0, 16).Select(i => prefix + i).ToArray());
        }
        internal void AssertNoWrites(IndexPlan plan)
        {
            Assert.False(Directory.Exists(Path.Combine(Root, "state", "retained-inactive", plan.Batch)));
            foreach (var item in Originals) Assert.Equal(item.Value, File.ReadAllBytes(item.Key));
        }
    }

    private static byte[] Lifecycle(Fixture fixture, int elapsed)
        => JsonSerializer.SerializeToUtf8Bytes(new {
            format = "siemens-native-stage-v1", utc = "2026-11-03T12:00:00Z",
            identity = new { pid = 123, creationFileTime = "134000000000000123",
                image = Path.Combine(fixture.Root, "SiemensMCPServer.NativeLauncher.exe") },
            stage = "index-maintenance",
            details = new { mode = "automatic", phase = "coalesce", outcome = "coalesced", error = "none",
                hresult = (int?)null, elapsedMilliseconds = elapsed, phases = new { coalesce = elapsed } },
            observedTerminal = "UNKNOWN", nativeOutcome = "Inspect native journals separately; this is lifecycle metadata."
        });

    [Fact]
    public void TypedLifecycleAppendAloneInvalidatesTheCompleteReviewedFingerprint()
    {
        var f = new Fixture();
        string relative = "state/launcher-stages/123-134000000000000123.jsonl";
        string path = Path.Combine(f.Root, relative);
        byte[] first = Lifecycle(f, 1), second = Lifecycle(f, 2);
        File.WriteAllBytes(path, first);
        Assert.True(NativeIndexMaintenance.LifecycleOnly(f.Root, relative, first));
        var plan = NativeIndexMaintenance.Prepare(f.Fence, 32);
        File.AppendAllText(path, "\n" + Encoding.UTF8.GetString(second), new UTF8Encoding(false));
        Assert.True(NativeIndexMaintenance.LifecycleOnly(f.Root, relative, File.ReadAllBytes(path)));
        var fresh = NativeIndexMaintenance.Prepare(f.Fence, 32);
        Assert.Equal(plan.Epoch, fresh.Epoch);
        Assert.Equal(plan.ActiveIds, fresh.ActiveIds);
        Assert.Equal(plan.Selected.Select(x => x.Claim.Generation), fresh.Selected.Select(x => x.Claim.Generation));
        Assert.Empty(fresh.Blockers);
        Assert.NotEqual(plan.ReferenceInventorySha256, fresh.ReferenceInventorySha256);
        var error = Assert.Throws<IOException>(() => f.Apply(plan));
        Assert.Equal("Reference snapshot changed; prepare a new reviewed plan.", error.Message);
        f.AssertNoWrites(plan);
    }

    [Fact]
    public void ArrivingUnregisteredMetadataClaimProducesTheSameStaleErrorWithoutMoves()
    {
        var f = new Fixture();
        var plan = NativeIndexMaintenance.Prepare(f.Fence, 32);
        var peer = f.Add(98, IndexOwner.Current());
        var fresh = NativeIndexMaintenance.Prepare(f.Fence, 32);
        Assert.Contains("legacy-or-unverifiable-writer:" + peer.Generation, fresh.Blockers);
        var error = Assert.Throws<IOException>(() => f.Apply(plan));
        Assert.Equal("Reference snapshot changed; prepare a new reviewed plan.", error.Message);
        f.AssertNoWrites(plan);
    }
}
