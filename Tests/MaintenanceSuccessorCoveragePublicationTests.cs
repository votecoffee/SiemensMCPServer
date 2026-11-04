using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceSuccessorCoveragePublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.SuccessorCoveragePackage, Commit = Gate.SuccessorCoverageCommit, BackendHash = Gate.SuccessorCoverageBackend, Version = "26.1104.131330", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.ManualBudgetPackage, Commit = Gate.ManualBudgetCommit, BackendHash = Gate.ManualBudgetBackend, Version = "26.1104.123832", Api = "V15.1" };
        Gate.FixedSuccessorCoveragePackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedSuccessorCoveragePackages(next, prior));
        prior.Hash = Gate.ManualBudgetPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedSuccessorCoveragePackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-exact-successor-coverage-source-review-v1", status = "EXACT010313_131330_SOURCE_AND_EXCLUSION_CONTROL_ACCEPTED",
            candidateZipSha256 = Gate.SuccessorCoveragePackage, candidateSourceCommit = Gate.SuccessorCoverageCommit, sourceDeltaSha256 = Gate.SuccessorCoverageDelta,
            proofSha256 = Gate.SuccessorCoverageProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckSuccessorCoverageReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckSuccessorCoverageReview(parsed));
    }
}
