using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenancePublication142259Tests
{
    // Sanitized verified-input data models only; not native or install receipts.
    private static JsonElement J(object value) => Gate.Json(JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions { WriteIndented = true }));
    private static string H(JsonElement e) => Gate.Hash(Encoding.UTF8.GetBytes(e.GetRawText()));
    private static JsonElement Raw()
    {
        var root = new { pid = 123, creationFileTime = "134000000000000123", image = @"C:\sanitized\SiemensMCPServer.NativeLauncher.exe" };
        var parent = new { pid = 124, creationFileTime = "134000000000000124", image = @"C:\sanitized\owner.exe" };
        var terminal = new { signaled = true, actualExitCode = 0, waitResult = 0, observed = new { monotonicNs = 100078000000L } };
        return J(new { state = "PASSED-ONE-PRIVATE142259-METADATA-PROGRESS-EOF", version = "26.1103.142259", packageSha256 = Gate.PublicationPackage, sourceCommit = Gate.PublicationCommit,
            mcpProcessCreations = 1, nativeCalls = 0, workerCalls = 0, installs = 0, normalPublication = false, failureLatch = new { latched = false }, observationGaps = Array.Empty<string>(), samples = 100,
            startupSeconds = 2.5, requestCountAtFixtureRelease = 6, requestCountAfterRetention = 6, sentToolNames = new[] { "siemens_list_workflows", "siemens_read_workflow", "siemens_doctor" }, root, parent,
            diagnostics = new object[] {
                new { identity = root, utc = "2026-11-03T12:00:00Z", details = new { mode = "automatic", outcome = "refused", hresult = unchecked((int)0x80070020) } },
                new { identity = root, utc = "2026-11-03T12:01:00.993Z", details = new { mode = "automatic", outcome = "applied", error = "none", elapsedMilliseconds = 993, phases = new { } } }
            }, observedCooldownMilliseconds = 60000, peakObservedCommit = 48L * 1024 * 1024,
            rootTerminalBeforeClose = terminal, terminalWithin15sDrain = terminal, jobBeforeClose = new { members = Array.Empty<int>(), processLimit = 1, memoryBytes = 128L * 1024 * 1024, flags = "0x2208" }, boundClosedWithMembers = false,
            accountingBeforeClose = new { total = 1, active = 0, terminated = 0 }, parentBeforeClose = new { identity = parent, terminal = new { signaled = false, actualExitCode = 259, waitResult = 258 } }, eof = new { monotonic = 100.0 } });
    }
    private static JsonElement WithExclusion(JsonElement value)
    {
        var n = JsonNode.Parse(value.GetRawText())!; n["diagnostics"]![1]!["details"]!["phases"]!["execution-exclusion"] = 969; return Gate.Json(Encoding.UTF8.GetBytes(n.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
    }
    private static JsonElement Review(JsonElement raw) => J(new { status = "EXACT142259_SAME_ROOT_METADATA_PREINTENT_REFUSAL_WAKEUP_RETENTION_AND_EOF_ACCEPTED", actual_receipt_sha256 = H(raw), package_sha256 = Gate.PublicationPackage, source = Gate.PublicationCommit,
        preserved_synthetic_originals_all_fields = 97, retained_originals = 2, committed_headroom = 32, requests_after_fixture_release = 0, original_root_signal0_exit0_job_empty_before_close = true,
        preservationVerified = true, native_worker_TIA_install_calls = 0 });

    [Fact]
    public void DifferentIndentationAndReorderedActorKeysRetainExactOriginalIdentity()
    {
        var raw = WithExclusion(Raw());
        Assert.NotEqual(raw.GetProperty("root").GetRawText(), raw.GetProperty("diagnostics")[0].GetProperty("identity").GetRawText());
        Gate.CheckPublicationMechanism(raw, Review(raw), H(raw));
        var n = JsonNode.Parse(raw.GetRawText())!;
        n["diagnostics"]![0]!["identity"] = new JsonObject { ["image"] = n["root"]!["image"]!.GetValue<string>(), ["creationFileTime"] = n["root"]!["creationFileTime"]!.GetValue<string>(), ["pid"] = 123 };
        raw = Gate.Json(Encoding.UTF8.GetBytes(n.ToJsonString())); Gate.CheckPublicationMechanism(raw, Review(raw), H(raw));
    }
    [Theory]
    [InlineData("pid")][InlineData("creation")][InlineData("image")][InlineData("extra-key")][InlineData("parent")]
    [InlineData("code")][InlineData("signal")][InlineData("live-job")][InlineData("limit")][InlineData("memory")]
    [InlineData("retry")][InlineData("gap")][InlineData("old-outcome")][InlineData("early-wakeup")][InlineData("pending-review")]
    public void OriginalIdentityContainmentTimingAndReviewChangesRefuse(string change)
    {
        var n = JsonNode.Parse(WithExclusion(Raw()).GetRawText())!;
        switch (change) {
            case "pid": n["diagnostics"]![0]!["identity"]!["pid"] = 999; break;
            case "creation": n["diagnostics"]![0]!["identity"]!["creationFileTime"] = "134000000000000125"; break;
            case "image": n["diagnostics"]![0]!["identity"]!["image"] = @"C:\other\owner.exe"; break;
            case "extra-key": n["diagnostics"]![0]!["identity"]!["replacement"] = true; break;
            case "parent": n["parentBeforeClose"]!["identity"]!["pid"] = 999; break;
            case "code": n["rootTerminalBeforeClose"]!["actualExitCode"] = 124; break;
            case "signal": n["rootTerminalBeforeClose"]!["waitResult"] = 258; break;
            case "live-job": n["jobBeforeClose"]!["members"] = new JsonArray(123); break;
            case "limit": n["jobBeforeClose"]!["processLimit"] = 2; break;
            case "memory": n["peakObservedCommit"] = 256L * 1024 * 1024; break;
            case "retry": n["requestCountAfterRetention"] = 7; break;
            case "gap": n["observationGaps"] = new JsonArray("essential"); break;
            case "old-outcome": n["diagnostics"]![0]!["details"]!["outcome"] = "applied"; break;
            case "early-wakeup": n["diagnostics"]![1]!["utc"] = "2026-11-03T12:00:10Z"; break;
        }
        var raw = Gate.Json(Encoding.UTF8.GetBytes(n.ToJsonString())); var review = Review(raw);
        if (change == "pending-review") { var r = JsonNode.Parse(review.GetRawText())!; r["status"] = "pending"; review = Gate.Json(Encoding.UTF8.GetBytes(r.ToJsonString())); }
        Assert.ThrowsAny<Exception>(() => Gate.CheckPublicationMechanism(raw, review, H(raw)));
    }
    [Fact]
    public void TheFixedPackagePairIsNotAnArbitraryMaintenanceEscape()
    {
        var candidate = new Gate.Package { Hash = Gate.PublicationPackage, Commit = Gate.PublicationCommit, BackendHash = Gate.PublicationBackend, Version = "26.1103.142259", Api = "V15.1" };
        var baseline = new Gate.Package { Hash = Gate.PublicationBaseline, Commit = Gate.PublicationBaselineCommit, Version = "26.1102.113912", Api = "V15.1" };
        Gate.FixedPublicationPackages(candidate, baseline); candidate.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedPublicationPackages(candidate, baseline));
        candidate.BackendHash = Gate.PublicationBackend; baseline.Version = "26.1028.140421"; Assert.Throws<InvalidDataException>(() => Gate.FixedPublicationPackages(candidate, baseline));
    }
}
