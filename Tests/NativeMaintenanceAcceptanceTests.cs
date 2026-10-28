using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SiemensMCPServer.Mcp;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public sealed class NativeMaintenanceAcceptanceTests
{
    // In-memory VERIFIED-INPUT models only. These sanitized booleans are test
    // data; no native project, production receipt, installer or package is run.
    static string H(string value) => Gate.Hash(Encoding.UTF8.GetBytes(value));
    static JsonElement J(object value) => Gate.Json(JsonSerializer.SerializeToUtf8Bytes(value));
    static JsonElement Change(JsonElement value, Action<JsonNode> edit) { var n = JsonNode.Parse(value.GetRawText())!; edit(n); return Gate.Json(Encoding.UTF8.GetBytes(n.ToJsonString())); }
    static object Reference(string hash) => new { path = @"C:\sanitized-fixture\not-executed.json", sha256 = hash };
    static object Terminal => new { signaled = true, actualExitCode = 0 };
    static object EmptyJob => new { members = Array.Empty<int>() };
    static Gate.Model Model()
    {
        var m = new Gate.Model { Selection = H("selection"), Snapshot = Gate.BaselineSnapshot, Policy = H("policy"), NativeReceiptHash = H("native-receipt"), AllowWrites = true, OverrideAbsent = true };
        m.Baseline.Hash = Gate.BaselinePackage; m.Baseline.Commit = "163dee0d80c61c8497794927c673a8ad9d726e1b"; m.Baseline.Api = "V15.1"; m.Baseline.SourceHash = H("baseline-sources");
        m.Candidate.Hash = H("candidate"); m.Candidate.Commit = new string('a', 40); m.Candidate.Api = "V15.1"; m.Candidate.SourceHash = H("candidate-sources");
        m.Baseline.Sources.Add("Mcp/HmiSession.cs", H("unchanged-native")); m.Candidate.Sources.Add("Mcp/HmiSession.cs", H("unchanged-native"));
        m.Candidate.Sources.Add("Mcp/NativeMaintenanceAcceptance.cs", H("sanitized-validator-source"));
        foreach (var e in Gate.Runtime) { m.Baseline.Sources.Add(e.Key, H("old:" + e.Key)); m.Candidate.Sources.Add(e.Key, e.Value); }
        string repo = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repo, "Shared", "ReleaseStamp.cs"))) repo = Directory.GetParent(repo)?.FullName ?? throw new Exception("Repository fixture sources missing");
        foreach (var e in Gate.VersionTemplates) {
            string text = File.ReadAllText(Path.Combine(repo, e.Key)); m.Candidate.VersionInputs.Add(e.Key, text);
            m.Candidate.Sources.Add(e.Key, H(text)); m.Baseline.Sources.Add(e.Key, H("old-version:" + e.Key));
        }
        m.Candidate.Version = Gate.Json(Encoding.UTF8.GetBytes(m.Candidate.VersionInputs["plugin/app-version.json"])).GetProperty("display_version").GetString()!;
        for (int i = 0; i < 12; i++) { string name = "fixture" + i + ".dll", hash = H(name); m.Baseline.Assets.Add(name, hash); m.Candidate.Assets.Add(name, hash); m.Assets.Add(name, Tuple.Create(hash, "134000000000000123")); }
        m.NativeReceipt = J(new { candidateZipSha256 = Gate.NativePackage, sourceCommit = "a78b8e394b80544e3da9e732c526018585f38159", metadataPassed = true, pureWorkersPassed = true, nativeEditReadback = true, compileSucceeded = true, restoreVerified = true, saveReopenVerified = true, disposableTargetsOnly = true, uncertaintyOutstanding = false, baselineFingerprint = H("synthetic-native-fingerprint"), scope = "SANITIZED TEST BASELINE ONLY - no native acceptance" });
        m.Bridge = J(new { accepted = true, package_sha256 = Gate.BaselinePackage, snapshot_sha256 = Gate.BaselineSnapshot, actual_native_attach_read_detach = true, one_native_screen_read_fingerprint = H("synthetic-native-fingerprint"), not_new_PLC_Unified_controller_or_all_native_operations_acceptance = true });
        m.Proofs.Add("metadata", J(new { state = "private-metadata-passed", version = "fixture-version", toolCount = 56, schemaSha256 = "c27272608f03dcc552f0ccca69b6dbfc7641d6c4a5dd5799c345f7c13e264623", guideHashVerified = true, executionActive = false, rootTerminal = Terminal, originalTerminalBeforeBoundClose = Terminal, outerJobBeforeBoundClose = EmptyJob, outerBoundClosedWithObservedMembers = false }));
        m.Proofs.Add("scope", J(new { state = "scope-provider-runtime-component-passed", mcpMainCalled = false, nativeApiCalled = false, observations = Enumerable.Range(0, 3).Select(i => new { covered = true, observed = new { Complete = true } }), controls = new[] { new { sameOriginalWrongSessionRefused = true, sameOriginalWrongSidRefused = true } } }));
        m.Proofs.Add("worker-lifetime", J(new { state = "local-worker-lifetime-passed", operation = "comfort.inspect_references", syntheticOnly = true, nativeApiCalled = false, tiaStartedOrAttached = false, executionReleased = true, referenceLeaseExcludedMaintenanceWhileActive = true, workerCount = 1, indirectHelperCount = 0, boundClosedWithMembers = false, rootTerminal = Terminal, originalTerminalBeforeBoundClose = Terminal, outerJobBeforeBoundClose = EmptyJob, workerTerminals = new[] { new { terminal = Terminal } } }));
        m.Proofs.Add("retention", J(new { state = "actual-fresh-synthetic-cli-passed", backendSha256 = H("tested-backend"), syntheticOnly = true, mcpStarted = false, nativeApiCalled = false, moved = 32, remainingActive = 96, originalRecords = 128, all128OriginalMetadataPreserved = true, secondPrepareSelected = 0, secondPrepareMovedNothing = true, originalExit = "UNKNOWN", nativeUncertaintyCleared = false, commands = new[] { "prepare", "apply", "prepare" }.Select(action => new { action, originalTerminalBeforeBoundClose = Terminal, originalJobBeforeBoundClose = EmptyJob, closedBoundWithMembers = false }) }));
        foreach (string role in Gate.Roles) { var p = new Gate.Package { Hash = role == "retention" ? Gate.RetentionPackage : Gate.LifetimePackage, Version = "fixture-version", BackendHash = H("tested-backend") }; foreach (var e in Gate.Runtime) p.Sources.Add(e.Key, e.Value); m.ProofPackages.Add(role, p); }
        var changes = m.Baseline.Sources.Keys.Union(m.Candidate.Sources.Keys).Where(n => !m.Baseline.Sources.TryGetValue(n, out var a) || !m.Candidate.Sources.TryGetValue(n, out var b) || a != b).OrderBy(n => n, StringComparer.Ordinal).Select(n => new { path = n, beforeSha256 = m.Baseline.Sources.TryGetValue(n, out var a) ? a : null, afterSha256 = m.Candidate.Sources.TryGetValue(n, out var b) ? b : null }).ToArray();
        m.Delta = J(new { format = "siemens-native-maintenance-delta-v1", baselineSourceManifestSha256 = m.Baseline.SourceHash, candidateSourceManifestSha256 = m.Candidate.SourceHash, changes }); m.DeltaHash = H(m.Delta.GetRawText());
        var proofs = Gate.Roles.Select(role => new { role, package = Reference(m.ProofPackages[role].Hash), receipt = Reference(H(role + "-receipt")) }).ToArray();
        m.Receipt = J(new { format = Gate.Format, candidateZipSha256 = m.Candidate.Hash, candidateSourceCommit = m.Candidate.Commit, baseline = new { package = Reference(m.Baseline.Hash), selectionSha256 = m.Selection, snapshotSha256 = m.Snapshot, policySha256 = m.Policy, allowWrites = true, assets = m.Assets.Select(e => new { name = e.Key, sha256 = e.Value.Item1, lastWriteFileTime = e.Value.Item2 }) }, nativeBaselineReceiptSha256 = m.NativeReceiptHash, baselineBridge = Reference(H("bridge")), delta = Reference(m.DeltaHash), proofs, review = Reference(H("review")), newNativeSemanticsTested = false });
        m.Review = J(new { format = "siemens-native-maintenance-review-v1", approved = true, candidateZipSha256 = m.Candidate.Hash, baselineSnapshotSha256 = m.Snapshot, nativeBaselineReceiptSha256 = m.NativeReceiptHash, baselineBridgeSha256 = H("bridge"), deltaSha256 = m.DeltaHash, proofs = Gate.Roles.Select(role => new { role, packageSha256 = m.ProofPackages[role].Hash, receiptSha256 = H(role + "-receipt") }) });
        return m;
    }
    [Fact] public void ScopedReportKeepsHistoricalNativeScopeAndNeverClaimsNewNativeEdits()
    {
        var result = Gate.Json(Encoding.UTF8.GetBytes(Gate.Check(Model())));
        Assert.False(result.GetProperty("newNativeSemanticsTested").GetBoolean());
        Assert.Contains("SANITIZED", result.GetProperty("inheritedNativeScope").GetString());
        Assert.False(result.TryGetProperty("nativeEditReadback", out _));
    }
    [Theory]
    [InlineData("candidate")][InlineData("baseline")][InlineData("selection")][InlineData("snapshot")][InlineData("policy")]
    [InlineData("permission")][InlineData("override")][InlineData("launcher-bytes")][InlineData("launcher-time")]
    [InlineData("native-change")][InlineData("maintenance-change")][InlineData("version-code")][InlineData("dependency")]
    [InlineData("missing-proof")][InlineData("wrong-package")][InlineData("failed-proof")][InlineData("worker-drain")]
    [InlineData("scope-negative")][InlineData("fabricated-exit")][InlineData("partial-retention")]
    [InlineData("review-pending")][InlineData("review-package")][InlineData("review-proof")][InlineData("delta-omission")]
    [InlineData("invented-native-boolean")][InlineData("native-baseline-uncertain")]
    public void IncompatibleOrUnprovenMaintenanceNeverAdoptsTheNativeBaseline(string mutation)
    {
        var m = Model();
        switch (mutation) {
            case "candidate": m.Candidate.Hash = H("other"); break;
            case "baseline": m.Baseline.Hash = H("other"); break;
            case "selection": m.Selection = H("other"); break;
            case "snapshot": m.Snapshot = H("other"); break;
            case "policy": m.Policy = H("other"); break;
            case "permission": m.AllowWrites = false; break;
            case "override": m.OverrideAbsent = false; break;
            case "launcher-bytes": m.Assets["fixture0.dll"] = Tuple.Create(H("other"), "134000000000000123"); break;
            case "launcher-time": m.Assets["fixture0.dll"] = Tuple.Create(m.Assets["fixture0.dll"].Item1, "134000000000000124"); break;
            case "native-change": m.Candidate.Sources["Mcp/HmiSession.cs"] = H("changed native object operation"); break;
            case "maintenance-change": m.Candidate.Sources["Mcp/NativeIndexMaintenance.cs"] = H("unreviewed new behavior"); break;
            case "version-code": m.Candidate.VersionInputs["Shared/ReleaseStamp.cs"] += "class Unexpected {}"; break;
            case "dependency": m.Candidate.Sources["Mcp/packages.lock.json"] = H("unreviewed dependency"); break;
            case "missing-proof": m.Proofs.Remove("scope"); break;
            case "wrong-package": m.ProofPackages["retention"].Hash = H("other"); break;
            case "failed-proof": m.Proofs["retention"] = Change(m.Proofs["retention"], n => n["state"] = "failed-or-uncertain-retained"); break;
            case "worker-drain": m.Proofs["worker-lifetime"] = Change(m.Proofs["worker-lifetime"], n => n["workerTerminals"] = new JsonArray()); break;
            case "scope-negative": m.Proofs["scope"] = Change(m.Proofs["scope"], n => n["controls"]![0]!["sameOriginalWrongSidRefused"] = false); break;
            case "fabricated-exit": m.Proofs["retention"] = Change(m.Proofs["retention"], n => n["originalExit"] = "0"); break;
            case "partial-retention": m.Proofs["retention"] = Change(m.Proofs["retention"], n => n["all128OriginalMetadataPreserved"] = false); break;
            case "review-pending": m.Review = Change(m.Review, n => n["approved"] = false); break;
            case "review-package": m.Review = Change(m.Review, n => n["candidateZipSha256"] = H("other")); break;
            case "review-proof": m.Review = Change(m.Review, n => n["proofs"]![0]!["receiptSha256"] = H("other")); break;
            case "delta-omission": m.Delta = Change(m.Delta, n => n["changes"]!.AsArray().RemoveAt(0)); break;
            case "invented-native-boolean": m.Receipt = Change(m.Receipt, n => n["nativeEditReadback"] = true); break;
            case "native-baseline-uncertain": m.NativeReceipt = Change(m.NativeReceipt, n => n["uncertaintyOutstanding"] = true); break;
        }
        Assert.ThrowsAny<Exception>(() => Gate.Check(m));
    }
    [Theory]
    [InlineData("{\"format\":1,\"format\":2}")]
    [InlineData("{\"format\":1,\"FORMAT\":2}")]
    [InlineData("{\"a\":NaN}")]
    public void AmbiguousOrNonJsonReceiptsAreRejected(string raw) => Assert.ThrowsAny<Exception>(() => Gate.Json(Encoding.UTF8.GetBytes(raw)));
    [Fact]
    public void EvidenceLeasePinsBytesAndPreservesIdentitySecurityAndAllFourTimes()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SiemensAcceptanceRead-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "sanitized-evidence.json"); byte[] bytes = Encoding.UTF8.GetBytes("{\"synthetic\":true}"); File.WriteAllBytes(file, bytes);
        using var beforeHandle = new NativeIndexWindows.FileLease(file); beforeHandle.Read(1024, out var before); beforeHandle.Dispose();
        using (var lease = new Gate.Lease()) {
            Assert.Equal(bytes, lease.Read(file, 1024));
            Assert.Throws<IOException>(() => File.WriteAllBytes(file, new byte[] { 1 }));
            Assert.Throws<IOException>(() => File.Move(file, file + ".moved"));
        }
        using var afterHandle = new NativeIndexWindows.FileLease(file); afterHandle.Read(1024, out var after);
        Assert.True(after.Same(before));
    }
}
