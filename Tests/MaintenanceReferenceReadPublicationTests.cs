using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceReferenceReadPublicationTests
{
    private static JsonElement J(object value) => Gate.Json(JsonSerializer.SerializeToUtf8Bytes(value));
    private static (JsonElement proof, byte[] trx) Fixture(string change = "") {
        var result = JsonNode.Parse(JsonSerializer.Serialize(new { root = @"C:\sanitized\reference-fixture", state = "reference-heavy-full-scan-parity-passed", referenceFiles = 2624, referenceBytes = 355003, originalClaims = 128, all2752OriginalMetadataAndBytesPreserved = true,
            completeReferenceInventorySha256 = new string('a', 64), protectedGenerations = Enumerable.Range(1, 3).Select(n => n.ToString("x32")), selected = Enumerable.Range(4, 32).Select(n => n.ToString("x32")), serialReferenceReadAndDecisionsMilliseconds = 4800, newFullScanMilliseconds = 6200,
            diagnostics = new { outcome = "prepared", error = "none", elapsedMilliseconds = 6200, phases = new { references = 3300 } }, readers = 2, maximumBufferedRawBytes = 24 * 1024 * 1024, processPeakCommitBytes = 55L * 1024 * 1024, originalExit = "UNKNOWN", nativeUncertaintyCleared = false, applyCalls = 0, mcpCalls = 0, nativeTiaCalls = 0 }))!;
        if (change == "unknown") result["originalExit"] = "exit0";
        if (change == "native") result["nativeTiaCalls"] = 1;
        if (change == "preimage") result["all2752OriginalMetadataAndBytesPreserved"] = false;
        if (change == "clock") result["newFullScanMilliseconds"] = 10001;
        if (change == "queue") result["readers"] = 3;
        if (change == "selection") result["selected"]![0] = 1.ToString("x32");
        if (change == "no-improvement") result["diagnostics"]!["phases"]!["references"] = 5000;
        XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
        byte[] trx = Encoding.UTF8.GetBytes(new XDocument(new XElement(ns + "TestRun", new XElement(ns + "Results", new XElement(ns + "UnitTestResult", new XAttribute("outcome", "Passed"), new XAttribute("testName", "NativeReferenceReadTests.OneReferenceHeavyFixturePreservesCompleteInventoryDecisionsAndOriginals"))),
            new XElement(ns + "ResultSummary", new XAttribute("outcome", "Completed"), new XElement(ns + "Counters", new XAttribute("total", 1), new XAttribute("executed", 1), new XAttribute("passed", 1), new XAttribute("failed", 0)), new XElement(ns + "Output", new XElement(ns + "StdOut", result.ToJsonString()))))).ToString());
        var empty = new { path = @"C:\sanitized\retained.trx", sha256 = new string('b', 64) };
        var proof = J(new { format = "siemens-reference-read-fixture-proof-v1", candidateZipSha256 = Gate.ReferenceReadPackage, candidateSourceCommit = Gate.ReferenceReadCommit, testReceipt = new { path = @"C:\sanitized\focused.trx", sha256 = Gate.Hash(trx) }, retainedFailedTests = new[] { empty, empty }, priorPassedRefinement = empty, fixtureResult = Gate.Json(Encoding.UTF8.GetBytes(result.ToJsonString())), newNativeSemanticsTested = false, measurementBoundary = "Pure component, not an installed net48/MCP/native runtime timing or hard Job acceptance" });
        return (proof, trx);
    }
    [Theory]
    [InlineData("")][InlineData("unknown")][InlineData("native")][InlineData("preimage")][InlineData("clock")][InlineData("queue")][InlineData("selection")][InlineData("no-improvement")]
    public void CompleteFixtureAndOriginalBoundariesAreRequired(string change) { var f = Fixture(change); if (change == "") Gate.CheckReferenceReadFixture(f.proof, f.trx); else Assert.ThrowsAny<Exception>(() => Gate.CheckReferenceReadFixture(f.proof, f.trx)); }
    [Fact]
    public void FixedUpgradeCannotAcceptOlderBaselineOrDifferentCode() {
        var candidate = new Gate.Package { Hash = Gate.ReferenceReadPackage, Commit = Gate.ReferenceReadCommit, BackendHash = Gate.ReferenceReadBackend, Version = "26.1103.164025", Api = "V15.1" };
        var baseline = new Gate.Package { Hash = Gate.ImageCasePackage, Commit = Gate.ImageCaseCommit, BackendHash = Gate.ImageCaseBackend, Version = "26.1103.160728", Api = "V15.1" };
        Gate.FixedReferenceReadPackages(candidate, baseline); baseline.Hash = Gate.PublicationPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedReferenceReadPackages(candidate, baseline));
        baseline.Hash = Gate.ImageCasePackage; candidate.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedReferenceReadPackages(candidate, baseline));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("trx")]
    public void IndependentExactReviewAndTrxMustMatch(string change) {
        var f = Fixture(); var review = JsonNode.Parse(JsonSerializer.Serialize(new { status = "REFERENCE_READ164025_EXACT_SOURCE_PACKAGE_AND_FOCUSED_PARITY_ACCEPTED", source = Gate.ReferenceReadCommit, zip_sha256 = Gate.ReferenceReadPackage, focused_TRX_sha256 = Gate.Hash(f.trx), full_reference_inventory_and_selection_match = true, all2752_original_file_preimages_preserved = true, existing_scan_commit_and_shutdown_deadlines_unchanged = true, approved_launcher_assets_bytes_mtime_preserved = 12, new_actual_MCP_or_native_runs = 0 }))!;
        if (change == "pending") review["status"] = "pending"; if (change == "trx") review["focused_TRX_sha256"] = new string('0', 64);
        var parsed = Gate.Json(Encoding.UTF8.GetBytes(review.ToJsonString())); if (change == "") Gate.CheckReferenceReadReview(parsed, f.proof); else Assert.Throws<InvalidDataException>(() => Gate.CheckReferenceReadReview(parsed, f.proof));
    }
}
