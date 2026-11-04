using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceIndependentCleanupPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.IndependentCleanupPackage, Commit = Gate.IndependentCleanupCommit, BackendHash = Gate.IndependentCleanupBackend, Version = "26.1103.221022", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.StageSchemaPackage, Commit = Gate.StageSchemaCommit, BackendHash = Gate.StageSchemaBackend, Version = "26.1103.200629", Api = "V15.1" };
        Gate.FixedIndependentCleanupPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedIndependentCleanupPackages(next, prior));
        prior.Hash = Gate.StageSchemaPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedIndependentCleanupPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-independent-cleanup-source-review-v1", status = "INDEPENDENT_CLEANUP221022_SOURCE_AND_BOUNDED_CHECKS_ACCEPTED",
            candidateZipSha256 = Gate.IndependentCleanupPackage, candidateSourceCommit = Gate.IndependentCleanupCommit, sourceDeltaSha256 = Gate.IndependentCleanupDelta,
            proofSha256 = Gate.IndependentCleanupProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckIndependentCleanupReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckIndependentCleanupReview(parsed));
    }
}
