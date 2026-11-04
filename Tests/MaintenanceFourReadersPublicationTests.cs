using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceFourReadersPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.FourReadersPackage, Commit = Gate.FourReadersCommit, BackendHash = Gate.FourReadersBackend, Version = "26.1104.113050", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.StdioCleanupPackage, Commit = Gate.StdioCleanupCommit, BackendHash = Gate.StdioCleanupBackend, Version = "26.1104.010313", Api = "V15.1" };
        Gate.FixedFourReadersPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedFourReadersPackages(next, prior));
        prior.Hash = Gate.StdioCleanupPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedFourReadersPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-reference-concurrency-source-review-v1", status = "FOUR_READER113050_SOURCE_AND_BOUNDED_CONTROLS_ACCEPTED",
            candidateZipSha256 = Gate.FourReadersPackage, candidateSourceCommit = Gate.FourReadersCommit, sourceDeltaSha256 = Gate.FourReadersDelta,
            proofSha256 = Gate.FourReadersProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckFourReadersReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckFourReadersReview(parsed));
    }
}
