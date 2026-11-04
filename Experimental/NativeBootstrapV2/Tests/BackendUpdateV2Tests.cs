using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;
using Xunit;

public sealed class BackendUpdateV2Tests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ReplaceFileW(string destination, string replacement, string backup, uint flags, IntPtr exclude, IntPtr reserved);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);

    [Fact]
    public void NativeWindowsReplacementRetainsTheObservationAfterStrictWriteExclusionIsReleased() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "ReplaceSharingV2-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        string path = Path.Combine(root, "selector.json"), next = Path.Combine(root, "next.json"), backup = Path.Combine(root, "previous.json"); File.WriteAllText(path, "previous"); File.WriteAllText(next, "next");
        using var observation = new NativeIndexWindows.FileLease(path);
        NativeIndexWindows.Snapshot before;
        using (var strict = new NativeIndexWindows.FileLease(path, true)) {
            strict.Read(4096, out before); observation.Read(4096, out var observed); Assert.True(before.Same(observed));
            using var write = CreateFileW(path, 0x40000000, 7, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            int error = Marshal.GetLastWin32Error(); Assert.True(write.IsInvalid); Assert.Equal(32, error);
            Assert.Equal("previous", File.ReadAllText(path));
        }
        Assert.True(ReplaceFileW(path, next, backup, 0, IntPtr.Zero, IntPtr.Zero));
        Assert.Equal(backup, observation.PhysicalPath(), StringComparer.OrdinalIgnoreCase);
        using var retained = new NativeIndexWindows.FileLease(backup, true); retained.Read(4096, out var after);
        Assert.Equal(before.FileId, after.FileId); Assert.Equal(before.Sha256, after.Sha256); Assert.Equal("next", File.ReadAllText(path));
    }
    private sealed class Fixture
    {
        internal readonly TransitionV2Tests.Fixture Initial = new TransitionV2Tests.Fixture();
        internal readonly string Package, PlanPath, ReviewPath;
        internal readonly BackendUpdatePlanV2 Plan;
        internal string PlanHash = "", ReviewHash = "";
        internal Fixture() {
            Initial.Prepare(); Initial.Stage(); Initial.Publish();
            Package = Path.Combine(Initial.Outer, "backend-only-next.zip"); PlanPath = Path.Combine(Initial.Outer, "backend-plan.json"); ReviewPath = Path.Combine(Initial.Outer, "backend-review.json");
            var members = new Dictionary<string, byte[]>();
            using (var source = ZipFile.OpenRead(Initial.PackagePath)) foreach (var member in source.Entries) { using var stream = member.Open(); using var body = new MemoryStream(); stream.CopyTo(body); members.Add(member.FullName, body.ToArray()); }
            members["server/SiemensMCPServer.Mcp.exe"] = Encoding.UTF8.GetBytes("sanitized backend-only next version");
            members["build-info.json"] = TransitionV2.Encode(new { profile = "bootstrap-v2-review-only", sourceClean = true, version = "sanitized-v2-next", tiaPortalApi = "V15.1" });
            members["runtime-inventory.json"] = TransitionV2.Encode(members.Where(p => p.Key.StartsWith("server/", StringComparison.Ordinal)).Select(p => new Payload { Path = p.Key.Substring(7), Bytes = p.Value.Length, Sha256 = Selection.Hash(p.Value) }).ToArray());
            members.Remove("manifest.json"); members.Add("manifest.json", TransitionV2.Encode(new { format = "siemens-bootstrap-v2-review-package-v1", selfExcluded = true, installerIncluded = false, codexRouteIncluded = false, files = members.Select(p => new { path = p.Key, bytes = p.Value.Length, sha256 = Selection.Hash(p.Value) }).ToArray() }));
            using (var zip = ZipFile.Open(Package, ZipArchiveMode.Create)) foreach (var member in members) { using var stream = zip.CreateEntry(member.Key).Open(); stream.Write(member.Value, 0, member.Value.Length); }
            Plan = BackendUpdateV2.Prepare(Initial.Root, Package, TransitionV2.HashFile(Package, 67108864)); Review();
        }
        internal void Review() {
            byte[] raw = TransitionV2.Encode(Plan); PlanHash = Selection.Hash(raw); File.WriteAllBytes(PlanPath, raw);
            byte[] review = TransitionV2.Encode(new BackendUpdateReviewV2 { Format = "siemens-bootstrap-v2-backend-update-review-v1", Status = "backend-stage-and-selector-only-approved", PlanSha256 = PlanHash, PackageSha256 = Plan.PackageSha256, PreviousSelectorSha256 = Plan.PreviousSelectorSha256, SelectorSha256 = Plan.SelectorSha256 }); ReviewHash = Selection.Hash(review); File.WriteAllBytes(ReviewPath, review);
        }
        internal object Stage() => BackendUpdateV2.Stage(PlanPath, PlanHash, ReviewPath, ReviewHash);
        internal object Publish() => BackendUpdateV2.PublishSelector(PlanPath, PlanHash, ReviewPath, ReviewHash);
        internal void Preserved() { foreach (var row in Plan.FrozenAssets) { TransitionV2.Read(Path.Combine(Initial.Root, row.Name), 4194304, out var now); Assert.True(now.Same(row.Metadata), row.Name); } }
    }
    [Fact]
    public void BackendCasPreservesAllFifteenAssetsAndOldLeasesAndRetainsOriginalSelectorIdentity() {
        var f = new Fixture(); using var old = new SelectionV2(f.Initial.Root);
        string path = Selection.Safe(f.Initial.Root, BootstrapWireV2.SelectorRelative); byte[] before = TransitionV2.Read(path, 4096, out var original);
        string[] rootNames = Directory.GetFiles(f.Initial.Root).OrderBy(p => p).ToArray(); f.Stage(); f.Preserved(); Assert.Equal(before, TransitionV2.Read(path, 4096, out _));
        Assert.Equal(rootNames, Directory.GetFiles(f.Initial.Root).OrderBy(p => p)); Assert.Throws<IOException>(() => f.Stage());
        f.Publish(); f.Preserved(); using var next = new SelectionV2(f.Initial.Root);
        Assert.Equal(f.Plan.PreviousSelector.SnapshotSha256, old.SnapshotHash); Assert.Equal(f.Plan.Selector.SnapshotSha256, next.SnapshotHash); Assert.NotEqual(old.SnapshotHash, next.SnapshotHash);
        Assert.Equal(old.Selector.ContractSha256, next.Selector.ContractSha256); Assert.Equal(old.Selector.LauncherSha256, next.Selector.LauncherSha256);
        Assert.Throws<IOException>(() => File.WriteAllText(Path.Combine(old.Runtime, "one.dll"), "changed"));
        byte[] backup = TransitionV2.Read(Path.Combine(f.Initial.Root, "state", "bootstrap-v2-backend-updates", f.Plan.Id, "previous-selector.json"), 4096, out var retained);
        Assert.Equal(before, backup); Assert.Equal(original.FileId, retained.FileId); Assert.Equal(original.Volume, retained.Volume); Assert.Throws<IOException>(() => f.Publish());
    }
    [Fact]
    public void StaleSelectorRefusesWithoutOverwritingTheConcurrentBytesOrWritingPublishIntent() {
        var f = new Fixture(); f.Stage(); string path = Selection.Safe(f.Initial.Root, BootstrapWireV2.SelectorRelative); byte[] foreign = Encoding.UTF8.GetBytes("concurrent selector; retain"); File.WriteAllBytes(path, foreign);
        Assert.Throws<IOException>(() => f.Publish()); Assert.Equal(foreign, TransitionV2.Read(path, 4096, out _)); f.Preserved();
        Assert.False(File.Exists(Path.Combine(f.Initial.Root, "state", "bootstrap-v2-backend-updates", f.Plan.Id, "publish-intent.json")));
    }
    [Theory]
    [InlineData("contract-time")][InlineData("write-policy")]
    public void BackendUpdateRefusesImmutableIdentityDriftOrWritePolicyElevation(string mutation) {
        var f = new Fixture();
        if (mutation == "contract-time") { string path = Path.Combine(f.Initial.Root, BootstrapWireV2.ContractName); File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(1)); }
        else { f.Plan.Snapshot.AllowWrites = true; f.Plan.Selector.SnapshotSha256 = Selection.Hash(TransitionV2.Encode(f.Plan.Snapshot)); f.Plan.SelectorSha256 = Selection.Hash(TransitionV2.Encode(f.Plan.Selector)); f.Review(); }
        Assert.Throws<IOException>(() => f.Stage()); Assert.False(Directory.Exists(Path.Combine(f.Initial.Root, "state", "bootstrap-v2-backend-updates", f.Plan.Id)));
    }
}
