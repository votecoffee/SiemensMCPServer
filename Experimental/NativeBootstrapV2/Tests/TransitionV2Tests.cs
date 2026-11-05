using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;
using Xunit;

public sealed class TransitionV2Tests
{
    internal sealed class Fixture
    {
        internal readonly string Outer = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "TransitionV2-" + Guid.NewGuid().ToString("N"));
        internal readonly string Root, PackagePath, PlanPath, ReviewPath;
        internal readonly Dictionary<string, NativeIndexWindows.Snapshot> Before = new Dictionary<string, NativeIndexWindows.Snapshot>();
        internal string PlanHash = "", ReviewHash = "";
        internal TransitionPlanV2 Plan = null!;
        internal Fixture(bool v1AllowWrites = false) {
            Root = Path.Combine(Outer, "installed"); Directory.CreateDirectory(Root); Directory.CreateDirectory(Path.Combine(Root, "launcher", "snapshots")); Directory.CreateDirectory(Path.Combine(Root, "settings"));
            foreach (string name in TransitionV2.FrozenNames) { string path = Path.Combine(Root, name); File.WriteAllBytes(path, Encoding.UTF8.GetBytes("sanitized frozen " + name)); TransitionV2.Read(path, 4096, out var meta); Before.Add(name, meta); }
            File.WriteAllBytes(Path.Combine(Root, "settings", "safeguards.json"), Encoding.UTF8.GetBytes("{\"schemaVersion\":1}"));
            string oldRuntime = "r/" + new string('a', 16), directory = Selection.Safe(Root, oldRuntime); Directory.CreateDirectory(directory);
            var oldFiles = new[] { "SiemensMCPServer.Mcp.exe", "SiemensMCPServer.Mcp.exe.config", "one.dll", "two.json" }.Select(name => { byte[] raw = Encoding.UTF8.GetBytes(name); File.WriteAllBytes(Path.Combine(directory, name), raw); return new Payload { Path = name, Bytes = raw.Length, Sha256 = Selection.Hash(raw) }; }).ToArray();
            byte[] oldSnapshot = TransitionV2.Encode(new Snapshot { SchemaVersion = 1, Profile = "direct-native", Version = "sanitized-old", PackageSha256 = new string('a', 64), Runtime = oldRuntime, TiaVersion = "V15.1", AllowWrites = v1AllowWrites, Files = oldFiles });
            string oldHash = Selection.Hash(oldSnapshot); File.WriteAllBytes(Path.Combine(Root, "launcher", "snapshots", oldHash + ".json"), oldSnapshot); File.WriteAllBytes(Path.Combine(Root, "launcher", "current.json"), TransitionV2.Encode(new Pointer { SchemaVersion = 1, SnapshotSha256 = oldHash }));
            PackagePath = Path.Combine(Outer, "review-only.zip"); PlanPath = Path.Combine(Outer, "plan.json"); ReviewPath = Path.Combine(Outer, "review.json");
            var members = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string name in TransitionV2.SharedNames) members.Add("launcher-v2-assets/" + name, File.ReadAllBytes(Path.Combine(Root, name)));
            foreach (string name in TransitionV2.NewNames) members.Add("launcher-v2-assets/" + name, Encoding.UTF8.GetBytes("sanitized new " + name));
            foreach (string name in new[] { "SiemensMCPServer.Mcp.exe", "SiemensMCPServer.Mcp.exe.config", "one.dll", "guide.json" }) members.Add("server/" + name, Encoding.UTF8.GetBytes("sanitized " + name));
            members.Add("server/" + BootstrapWireV2.ContractName, members["launcher-v2-assets/" + BootstrapWireV2.ContractName]);
            members.Add("server/bootstrap-v2.json", TransitionV2.Encode(new BootstrapMarkerV2 { Format = "siemens-bootstrap-v2", Abi = 2, Launcher = BootstrapWireV2.LauncherName, BackendType = BootstrapWireV2.BackendType, ContractSha256 = Selection.Hash(members["server/" + BootstrapWireV2.ContractName]), ClockContract = BootstrapWireV2.ClockContract, SelectorRelative = BootstrapWireV2.SelectorRelative }));
            Payload[] Inventory(string prefix) => members.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal)).Select(p => new Payload { Path = p.Key.Substring(prefix.Length), Bytes = p.Value.Length, Sha256 = Selection.Hash(p.Value) }).ToArray();
            members.Add("runtime-inventory.json", TransitionV2.Encode(Inventory("server/"))); members.Add("launcher-v2-inventory.json", TransitionV2.Encode(Inventory("launcher-v2-assets/")));
            members.Add("build-info.json", TransitionV2.Encode(new { profile = "bootstrap-v2-review-only", sourceClean = true, version = "sanitized-v2", tiaPortalApi = "V15.1" }));
            members.Add("manifest.json", TransitionV2.Encode(new { format = "siemens-bootstrap-v2-review-package-v1", selfExcluded = true, installerIncluded = false, codexRouteIncluded = false, files = members.Select(p => new { path = p.Key, bytes = p.Value.Length, sha256 = Selection.Hash(p.Value) }).ToArray() }));
            using var zip = ZipFile.Open(PackagePath, ZipArchiveMode.Create);
            foreach (var member in members) { using var stream = zip.CreateEntry(member.Key).Open(); stream.Write(member.Value, 0, member.Value.Length); }
        }
        internal void Prepare() {
            Plan = TransitionV2.Prepare(Root, PackagePath, TransitionV2.HashFile(PackagePath, 64 * 1024 * 1024)); byte[] raw = TransitionV2.Encode(Plan); PlanHash = Selection.Hash(raw); File.WriteAllBytes(PlanPath, raw);
            // Building the synthetic package reads shared files before prepare;
            // the actual protected preimage begins at the prepared plan.
            Before.Clear(); foreach (var row in Plan.FrozenV1Assets) Before.Add(row.Name, row.Metadata);
            byte[] approval = TransitionV2.Encode(new TransitionReviewV2 { Format = "siemens-bootstrap-v2-transition-review-v1", Status = "stage-and-v2-selector-only-approved", PlanSha256 = PlanHash, PackageSha256 = Plan.PackageSha256, SelectorSha256 = Plan.SelectorSha256 }); ReviewHash = Selection.Hash(approval); File.WriteAllBytes(ReviewPath, approval);
        }
        internal object Stage() => TransitionV2.Stage(PlanPath, PlanHash, ReviewPath, ReviewHash);
        internal object Publish() => TransitionV2.PublishSelector(PlanPath, PlanHash, ReviewPath, ReviewHash);
        internal void Preserved() { foreach (var row in Before) { TransitionV2.Read(Path.Combine(Root, row.Key), 4096, out var now); Assert.True(now.Same(row.Value)); } }
    }
    [Fact]
    public void ConcreteStageAddsOnlyThreeAssetsAndIndependentSelectorCasPreservesAllV1Metadata() {
        var f = new Fixture(); f.Prepare(); byte[] original = File.ReadAllBytes(Path.Combine(f.Root, "launcher", "current.json"));
        string[] before = Directory.GetFiles(f.Root).Select(Path.GetFileName).ToArray()!; f.Stage();
        Assert.False(File.Exists(Selection.Safe(f.Root, BootstrapWireV2.SelectorRelative))); f.Preserved();
        string[] added = Directory.GetFiles(f.Root).Select(Path.GetFileName).Except(before).Where(n => n != "publication.lock").OrderBy(n => n).ToArray()!;
        Assert.Equal(TransitionV2.NewNames.OrderBy(n => n), added); Assert.Throws<IOException>(() => f.Stage());
        f.Publish(); f.Preserved(); using var v1 = new Selection(f.Root); using var v2 = new SelectionV2(f.Root);
        Assert.Equal(f.Plan.Selector.SnapshotSha256, v2.SnapshotHash); Assert.NotEqual(v1.SnapshotHash, v2.SnapshotHash); Assert.Equal(v1.Root, v2.Root);
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(f.Root, "launcher", "current.json"))); Assert.Throws<IOException>(() => f.Publish());
        Assert.Equal(f.Plan.SelectorSha256, TransitionV2.HashFile(Selection.Safe(f.Root, BootstrapWireV2.SelectorRelative), 4096));
        Console.WriteLine(JsonSerializer.Serialize(new { state = "v1-frozen-v2-three-create-new-nine-skipped-selector-cas-control", root = f.Root, v1Assets = 12, newAssets = 3, sharedSkipped = 9, nativeCalls = 0, processesCreated = 0 }));
    }
    [Theory]
    [InlineData("v1-pointer")][InlineData("policy")][InlineData("approval-time")][InlineData("review")][InlineData("unsettled")]
    public void StaleOrUnreviewedStageRefusesBeforeCreatingAnyV2Asset(string mutation) {
        var f = new Fixture(); f.Prepare();
        if (mutation == "v1-pointer") File.WriteAllText(Path.Combine(f.Root, "launcher", "current.json"), "changed");
        if (mutation == "policy") File.WriteAllText(Path.Combine(f.Root, "settings", "safeguards.json"), "changed");
        if (mutation == "approval-time") { string path = Path.Combine(f.Root, TransitionV2.SharedNames[0]); File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(1)); }
        if (mutation == "review") File.WriteAllText(f.ReviewPath, "changed");
        if (mutation == "unsettled") { string dir = Path.Combine(f.Root, "state", "bootstrap-v2-staging", new string('f', 32)); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "stage-intent.json"), "retained unknown"); }
        Assert.NotNull(Record.Exception(() => f.Stage()));
        foreach (string name in TransitionV2.NewNames) Assert.False(File.Exists(Path.Combine(f.Root, name)));
        Assert.False(File.Exists(Selection.Safe(f.Root, BootstrapWireV2.SelectorRelative)));
    }
    [Fact]
    public void ExistingV1ReferenceWriterCoexistsAndMaintenanceExclusionBlocksV2Publication() {
        var f = new Fixture(); f.Prepare(); var fence = new NativeReferenceFence(f.Root);
        using (fence.Writer()) {
            f.Stage();
            Assert.Throws<IOException>(() => fence.Exclusive());
            Assert.Equal(2, fence.Epoch()); // one old writer, one V2 stage
        }
        using (fence.Exclusive()) {
            Assert.Throws<IOException>(() => f.Publish());
            Assert.False(File.Exists(Path.Combine(f.Root, "state", "bootstrap-v2-staging", f.Plan.Id, "publish-intent.json")));
        }
        f.Publish(); Assert.Equal(3, fence.Epoch()); f.Preserved();
    }
    [Fact]
    public void AConcurrentV2SelectorPreventsPublicationWithoutOverwritingItsBytes() {
        var f = new Fixture(); f.Prepare(); f.Stage(); string path = Selection.Safe(f.Root, BootstrapWireV2.SelectorRelative); byte[] bytes = Encoding.UTF8.GetBytes("foreign selector; retain"); File.WriteAllBytes(path, bytes);
        Assert.Throws<IOException>(() => f.Publish()); Assert.Equal(bytes, File.ReadAllBytes(path)); f.Preserved();
        Assert.False(File.Exists(Path.Combine(f.Root, "state", "bootstrap-v2-staging", f.Plan.Id, "publish-intent.json")));
    }
}
