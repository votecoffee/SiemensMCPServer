using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceImageCasePublicationTests
{
    private static JsonElement J(object value) => Gate.Json(JsonSerializer.SerializeToUtf8Bytes(value));
    private static (JsonElement proof, byte[] trx) Fixture(string change = "") {
        var result = JsonNode.Parse(JsonSerializer.Serialize(new { root = @"C:\sanitized\fixture", state = "registered-mixed-case-resource-fixture-passed", resources = 5, terminatedModels = 4, releasedModels = 1, eligible = 2,
            refused = new[] { "birth", "pid", "path", "contract", "unregistered" }, liveUncertainMemberStillBlocked = true, all98ClaimPreimagesUnchanged = true, fixtureResourceBytesRestored = true, originalExit = "UNKNOWN", nativeUncertaintyCleared = false, applyCalls = 0, nativeCalls = 0, mcpStarted = false }))!;
        if (change == "unknown") result["originalExit"] = "exit0";
        if (change == "native") result["nativeCalls"] = 1;
        if (change == "apply") result["applyCalls"] = 1;
        if (change == "barrier") result["liveUncertainMemberStillBlocked"] = false;
        if (change == "preimage") result["all98ClaimPreimagesUnchanged"] = false;
        if (change == "negative") result["refused"] = new JsonArray("birth", "pid", "path");
        XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
        var tests = new XElement(ns + "Results", Enumerable.Range(0, 8).Select(n => new XElement(ns + "UnitTestResult", new XAttribute("outcome", change == "failed" && n == 0 ? "Failed" : "Passed"), new XAttribute("testName", n == 0 ? "NativeImageIdentityTests.OneRegisteredMixedCaseResourceFixtureKeepsBirthPathAndUncertaintyBarriers" : "NativeImageIdentityTests.CanonicalWindowsSpellingDoesNotEquateDifferentOrRelativeImages" + n))));
        byte[] trx = Encoding.UTF8.GetBytes(new XDocument(new XElement(ns + "TestRun", tests, new XElement(ns + "ResultSummary", new XAttribute("outcome", "Completed"), new XElement(ns + "Counters", new XAttribute("total", 8), new XAttribute("executed", 8), new XAttribute("passed", 8), new XAttribute("failed", 0)), new XElement(ns + "Output", new XElement(ns + "StdOut", result.ToJsonString()))))).ToString());
        var proof = J(new { format = "siemens-image-case-fixture-proof-v1", candidateZipSha256 = Gate.ImageCasePackage, candidateSourceCommit = Gate.ImageCaseCommit, testReceipt = new { path = @"C:\sanitized\tests.trx", sha256 = Gate.Hash(trx) }, retainedFailedTests = new object[] { new { path = @"C:\sanitized\failed1.trx", sha256 = new string('a', 64) }, new { path = @"C:\sanitized\failed2.trx", sha256 = new string('b', 64) } }, fixtureResult = Gate.Json(Encoding.UTF8.GetBytes(result.ToJsonString())), newNativeSemanticsTested = false });
        return (proof, trx);
    }
    [Fact]
    public void CompleteSanitizedFixtureSummaryAndTrxAreAccepted() { var f = Fixture(); Gate.CheckImageCaseFixture(f.proof, f.trx); }
    [Theory]
    [InlineData("unknown")][InlineData("native")][InlineData("apply")][InlineData("barrier")][InlineData("preimage")][InlineData("negative")][InlineData("failed")]
    public void MissingPreservationOrBroadenedAcceptanceRefuses(string change) { var f = Fixture(change); Assert.ThrowsAny<Exception>(() => Gate.CheckImageCaseFixture(f.proof, f.trx)); }
    [Fact]
    public void WrongTrxHashRefuses() { var f = Fixture(); Assert.Throws<InvalidDataException>(() => Gate.CheckImageCaseFixture(f.proof, f.trx.Concat(new byte[] { 32 }).ToArray())); }
    [Fact]
    public void OnlyExactCurrent142259ToCase160728PairIsAllowed() {
        var candidate = new Gate.Package { Hash = Gate.ImageCasePackage, Commit = Gate.ImageCaseCommit, BackendHash = Gate.ImageCaseBackend, Version = "26.1103.160728", Api = "V15.1" };
        var baseline = new Gate.Package { Hash = Gate.PublicationPackage, Commit = Gate.PublicationCommit, BackendHash = Gate.PublicationBackend, Version = "26.1103.142259", Api = "V15.1" };
        Gate.FixedImageCasePackages(candidate, baseline); candidate.Hash = Gate.PublicationPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedImageCasePackages(candidate, baseline));
        candidate.Hash = Gate.ImageCasePackage; baseline.Hash = Gate.PublicationBaseline; Assert.Throws<InvalidDataException>(() => Gate.FixedImageCasePackages(candidate, baseline));
    }
}
