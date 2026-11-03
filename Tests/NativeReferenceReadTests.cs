using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeReferenceReadTests
{
    // One retained reference-heavy fixture. The serial comparator is the old
    // full-file read/metadata/text decision loop, not another production retry.
    [Fact]
    public void OneReferenceHeavyFixturePreservesCompleteInventoryDecisionsAndOriginals()
    {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "ReferenceFixture-" + Guid.NewGuid().ToString("N"), "retained-source-bound-disposable-native-history");
        Directory.CreateDirectory(Path.Combine(root, "state", "active"));
        var claims = new List<IndexClaim>(); var originals = new Dictionary<string, NativeIndexWindows.Snapshot>();
        for (int n = 1; n <= 128; n++) {
            var claim = new IndexClaim { SchemaVersion = 1, Generation = n.ToString("x32"), SnapshotSha256 = new string('a', 64), Version = "sanitized-reference-control", State = "active", NativeOutcome = "UNKNOWN; synthetic metadata only",
                Owner = new IndexOwner { Pid = int.MaxValue - n, CreationFileTime = (134000000000000000L + n).ToString(), Image = Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe") } };
            string path = Path.Combine(root, "state", "active", claim.Generation + ".json"); NativeIndexMaintenance.WriteNew(path, claim); claims.Add(claim);
            using var file = new NativeIndexWindows.FileLease(path); file.Read(32768, out var before); originals.Add(path, before);
        }
        var payloads = new Dictionary<string, byte[]>();
        for (int n = 0; n < 2624; n++) {
            string dir = Path.Combine(root, "state", "sessions", "history-" + (n / 32).ToString("D4")); Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, n.ToString("D6") + ".txt");
            string text = "Sanitized retained native journal: original outcome UNKNOWN. No real project or process. Record " + n + " multilingual \u00e9\u03bb\u4e2d.\n";
            if (n == 0) text += "generation=" + claims[0].Generation;
            if (n == 1312) text += "owner pid=" + claims[1].Owner.Pid;
            if (n == 2623) text += "owner birth=" + claims[2].Owner.CreationFileTime;
            Encoding encoding = n % 17 == 0 ? new UnicodeEncoding(false, true, true) : n % 19 == 0 ? new UnicodeEncoding(true, true, true) : new UTF8Encoding(false, true);
            byte[] raw = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray(); File.WriteAllBytes(path, raw); payloads.Add(path, raw);
        }
        string[] paths = payloads.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var baselineInventory = new List<object>(); var baselineHits = claims.ToDictionary(c => c.Generation, _ => new List<string>()); long baselineBytes = 0;
        var serial = Stopwatch.StartNew();
        using (var directories = new NativeIndexWindows.DirectoryScope(root)) foreach (string path in paths) {
            using var file = new NativeIndexWindows.FileLease(path, directories: directories); byte[] raw = file.Read(8 * 1024 * 1024, out var metadata); originals.Add(path, metadata); Assert.Equal(payloads[path], raw); baselineBytes += raw.Length;
            string relative = path.Substring(root.Length + 1).Replace('\\', '/'); bool lifecycle = NativeIndexMaintenance.LifecycleOnly(root, relative, raw); baselineInventory.Add(new { relative, metadata.Sha256, metadata.Bytes, lifecycle });
            Assert.False(lifecycle);
            string text = raw.Length >= 2 && (raw[0] == 255 && raw[1] == 254 || raw[0] == 254 && raw[1] == 255) ? new UnicodeEncoding(raw[0] == 254, true, true).GetString(raw, 2, raw.Length - 2) : new UTF8Encoding(false, true).GetString(raw);
            var numeric = new HashSet<string>(Regex.Matches(text, "(?<![0-9])[0-9]{1,10}(?![0-9])").Cast<Match>().Select(m => m.Value));
            foreach (var claim in claims) if (text.Contains(claim.Generation) || text.Contains(claim.Owner.CreationFileTime) || numeric.Contains(claim.Owner.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture))) baselineHits[claim.Generation].Add(relative);
        }
        serial.Stop(); Assert.Equal(new[] { claims[0].Generation, claims[1].Generation, claims[2].Generation }, baselineHits.Where(x => x.Value.Count > 0).Select(x => x.Key).ToArray());
        string inventory = NativeIndexWindows.Hash(JsonSerializer.SerializeToUtf8Bytes(baselineInventory, NativeIndexMaintenance.Json));
        object? diagnostics = null; var trace = new NativeIndexTrace("prepare", value => diagnostics = value); var parallel = Stopwatch.StartNew();
        IndexPlan plan;
        try { plan = NativeIndexMaintenance.Prepare(new NativeReferenceFence(root), 32, _ => false, trace); }
        catch (Exception error) { trace.Finish("refused", error); Console.WriteLine(JsonSerializer.Serialize(new { root, state = "reference-heavy-scan-failed-retained", serialReferenceReadAndDecisionsMilliseconds = serial.ElapsedMilliseconds, diagnostics, applyCalls = 0, mcpCalls = 0, nativeTiaCalls = 0 })); throw; }
        parallel.Stop(); trace.Finish("prepared");
        Assert.Empty(plan.Blockers); Assert.Equal(2624, plan.ReferenceFiles); Assert.Equal(baselineBytes, plan.ReferenceBytes); Assert.Equal(inventory, plan.ReferenceInventorySha256);
        Assert.Equal(claims.Skip(3).Take(32).Select(c => c.Generation), plan.Selected.Select(e => e.Claim.Generation));
        Assert.InRange(parallel.ElapsedMilliseconds, 1, 10000); Assert.Equal("UNKNOWN", plan.OriginalExit); Assert.False(plan.NativeUncertaintyCleared);
        // Bounded file count, reader failures and the unchanged scan-deadline
        // exception all refuse before any plan is applied; original tasks join.
        Assert.Throws<IOException>(() => NativeReferenceReader.Read(root, Enumerable.Repeat(paths[0], 4097).ToArray(), () => { }).ToArray());
        Assert.Throws<IOException>(() => NativeReferenceReader.Read(root, paths.Take(2).ToArray(), () => throw new IOException("fixture scan deadline")).ToArray());
        Assert.ThrowsAny<Exception>(() => NativeReferenceReader.Read(root, new[] { paths[0], Path.Combine(root, "missing.txt") }, () => { }).ToArray());
        foreach (var original in originals) { using var file = new NativeIndexWindows.FileLease(original.Key); file.Read(8 * 1024 * 1024, out var after); Assert.True(after.Same(original.Value)); }
        Assert.False(Directory.Exists(Path.Combine(root, "state", "retained-inactive")));
        using var process = Process.GetCurrentProcess();
        Console.WriteLine(JsonSerializer.Serialize(new { root, state = "reference-heavy-full-scan-parity-passed", referenceFiles = plan.ReferenceFiles, referenceBytes = plan.ReferenceBytes, originalClaims = 128, all2752OriginalMetadataAndBytesPreserved = true, completeReferenceInventorySha256 = inventory, protectedGenerations = baselineHits.Where(x => x.Value.Count > 0).Select(x => x.Key), selected = plan.Selected.Select(e => e.Claim.Generation), serialReferenceReadAndDecisionsMilliseconds = serial.ElapsedMilliseconds, newFullScanMilliseconds = parallel.ElapsedMilliseconds, diagnostics, readers = NativeReferenceReader.Readers, maximumBufferedRawBytes = NativeReferenceReader.MaximumBufferedBytes, processPeakCommitBytes = process.PeakPagedMemorySize64, originalExit = plan.OriginalExit, nativeUncertaintyCleared = plan.NativeUncertaintyCleared, applyCalls = 0, mcpCalls = 0, nativeTiaCalls = 0 }));
    }
}
