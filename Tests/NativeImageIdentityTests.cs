using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeImageIdentityTests
{
    [Theory]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", @"c:\apps\siemens\launcher.exe", true)]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", @"C:\Other\Launcher.exe", false)]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", @"C:\Apps\Siemens\Other.exe", false)]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", @"C:Apps\Siemens\Launcher.exe", false)]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", @"\Apps\Siemens\Launcher.exe", false)]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", @"relative\Launcher.exe", false)]
    [InlineData(@"C:\Apps\Siemens\Launcher.exe", "", false)]
    public void CanonicalWindowsSpellingDoesNotEquateDifferentOrRelativeImages(string a, string b, bool same)
        => Assert.Equal(same, NativeIndexWindows.SameImage(a, b));

    [Fact]
    public void OneRegisteredMixedCaseResourceFixtureKeepsBirthPathAndUncertaintyBarriers()
    {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "ImageCase-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "state", "active")); Directory.CreateDirectory(Path.Combine(root, "state", "registry", "resources"));
        var actual = IndexOwner.Current(); var lower = new IndexOwner { Pid = actual.Pid, CreationFileTime = actual.CreationFileTime, Image = actual.Image.ToLowerInvariant() };
        Assert.NotEqual(actual.Image, lower.Image); Assert.Equal("live", NativeIndexWindows.OwnerState(lower));
        var scope = NativeIndexWindows.QueryScope(lower); Assert.NotNull(scope); Assert.True(scope!.Complete); Assert.Equal(long.Parse(actual.CreationFileTime), scope.CreationLowerBound);
        var wrongPath = new IndexOwner { Pid = actual.Pid, CreationFileTime = actual.CreationFileTime, Image = Path.Combine(root, "other.exe") };
        Assert.Equal("unknown", NativeIndexWindows.OwnerState(wrongPath)); Assert.Null(NativeIndexWindows.QueryScope(wrongPath));
        var wrongBirth = new IndexOwner { Pid = actual.Pid, CreationFileTime = (long.Parse(actual.CreationFileTime) + 1).ToString(), Image = lower.Image };
        Assert.Equal("different", NativeIndexWindows.OwnerState(wrongBirth)); // existing positive PID-reuse rule, never invented exit0
        Assert.Equal(NativeLegacyCoverage.Key(actual), NativeLegacyCoverage.Key(lower)); Assert.NotEqual(NativeLegacyCoverage.Key(actual), NativeLegacyCoverage.Key(wrongBirth));
        var fence = new NativeReferenceFence(root);
        typeof(NativeReferenceFence).GetField("owner", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(fence, actual);
        typeof(NativeReferenceFence).GetField("reserve", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(fence, 32);
        fence.Register(); // production registration for this testhost, unique fixture namespace
        string marker = Path.Combine(root, "state", "index-participants", actual.Pid + "-" + actual.CreationFileTime + ".json"); byte[] markerBytes = File.ReadAllBytes(marker);
        var claims = new Dictionary<string, NativeIndexWindows.Snapshot>();
        for (int n = 1; n <= 98; n++) {
            var claim = new IndexClaim { SchemaVersion = 1, Generation = n.ToString("x32"), SnapshotSha256 = new string('a', 64), Version = "sanitized-image-case", State = "active", ExitCode = null, NativeOutcome = "UNKNOWN; synthetic metadata only",
                Owner = n == 98 ? actual : new IndexOwner { Pid = int.MaxValue - n, CreationFileTime = (134000000000000000L + n).ToString(), Image = Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe") } };
            string path = Path.Combine(root, "state", "active", claim.Generation + ".json"); NativeIndexMaintenance.WriteNew(path, claim);
            using var lease = new NativeIndexWindows.FileLease(path); lease.Read(32768, out var pre); claims.Add(path, pre);
        }
        var resources = new Dictionary<string, byte[]>();
        for (int n = 0; n < 5; n++) {
            // Models the four confirmed terminated private workers and one
            // released attachment. No worker/TIA/native executable is started.
            string path = Path.Combine(root, "state", "registry", "resources", (n + 1).ToString("x32") + ".json");
            var owner = new { host_id = new string('b', 64), pid = lower.Pid, created = lower.CreationFileTime, executable = lower.Image };
            var member = new { pid = 2147460000 - n, created = (134000000000100000L + n).ToString(), executable = Path.Combine(root, "sanitized-worker.exe") };
            object? receipt = n < 4 ? new { outcome = "terminated", message = "Sanitized verified-input model; no actual worker receipt claimed" } : null;
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { owner, members = new[] { member }, process = (object?)null, ownership = n < 4 ? "private" : "attached", state = n < 4 ? "terminated" : "released", recovery_barrier = (object?)null, receipt });
            File.WriteAllBytes(path, bytes); resources.Add(path, bytes);
        }
        var ready = NativeIndexMaintenance.Prepare(fence, 32); Assert.Empty(ready.Blockers); Assert.Equal(2, ready.Selected.Length); Assert.DoesNotContain(ready.Selected, e => e.Claim.Generation == 98.ToString("x32"));
        var refusals = new List<string>();
        string heldMarker = root + ".participant-held.json";
        foreach (string change in new[] { "birth", "pid", "path", "contract", "unregistered" }) {
            if (change == "unregistered") File.Move(marker, heldMarker);
            else {
                var changed = new IndexOwner { Pid = change == "pid" ? actual.Pid + 4 : actual.Pid, CreationFileTime = change == "birth" ? wrongBirth.CreationFileTime : actual.CreationFileTime, Image = change == "path" ? wrongPath.Image : actual.Image };
                File.WriteAllBytes(marker, JsonSerializer.SerializeToUtf8Bytes(new { format = "siemens-index-participant-v1", owner = changed, contract = change == "contract" ? "unreviewed" : "execution-reference-fence-v1", reserve = 32 }, NativeIndexMaintenance.Json));
            }
            if (change == "birth" || change == "pid" || change == "contract") Assert.Throws<InvalidDataException>(() => NativeIndexMaintenance.Prepare(fence, 32));
            else { var blocked = NativeIndexMaintenance.Prepare(fence, 32); Assert.Equal(5, blocked.Blockers.Count(b => b.StartsWith("resource-legacy-or-unverifiable-owner:", StringComparison.Ordinal))); }
            refusals.Add(change);
            if (change == "unregistered") File.Move(heldMarker, marker); else File.WriteAllBytes(marker, markerBytes);
        }
        string first = resources.Keys.First(); var liveMember = new { pid = lower.Pid, created = lower.CreationFileTime, executable = lower.Image };
        File.WriteAllBytes(first, JsonSerializer.SerializeToUtf8Bytes(new { owner = liveMember, members = new[] { liveMember }, ownership = "private", state = "uncertain", recovery_barrier = new { reason = "sanitized-unconfirmed-work" }, receipt = (object?)null }));
        Assert.Contains(NativeIndexMaintenance.Prepare(fence, 32).Blockers, b => b.StartsWith("resource-member-live-or-unverifiable:", StringComparison.Ordinal)); File.WriteAllBytes(first, resources[first]);
        foreach (var pair in claims) { using var lease = new NativeIndexWindows.FileLease(pair.Key); lease.Read(32768, out var after); Assert.True(after.Same(pair.Value)); }
        foreach (var pair in resources) Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));
        Assert.False(Directory.Exists(Path.Combine(root, "state", "retained-inactive")));
        Console.WriteLine(JsonSerializer.Serialize(new { root, state = "registered-mixed-case-resource-fixture-passed", resources = 5, terminatedModels = 4, releasedModels = 1, eligible = 2, refused = refusals, liveUncertainMemberStillBlocked = true, all98ClaimPreimagesUnchanged = true, fixtureResourceBytesRestored = true, originalExit = "UNKNOWN", nativeUncertaintyCleared = false, applyCalls = 0, nativeCalls = 0, mcpStarted = false }));
    }
}
