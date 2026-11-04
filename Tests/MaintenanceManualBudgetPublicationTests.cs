using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceManualBudgetPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.ManualBudgetPackage, Commit = Gate.ManualBudgetCommit, BackendHash = Gate.ManualBudgetBackend, Version = "26.1104.123832", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.ReferenceMatcherPackage, Commit = Gate.ReferenceMatcherCommit, BackendHash = Gate.ReferenceMatcherBackend, Version = "26.1104.120656", Api = "V15.1" };
        Gate.FixedManualBudgetPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedManualBudgetPackages(next, prior));
        prior.Hash = Gate.ReferenceMatcherPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedManualBudgetPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-manual-index-budget-source-review-v1", status = "MANUAL30_123832_SOURCE_AND_BOUNDED_CONTROL_ACCEPTED",
            candidateZipSha256 = Gate.ManualBudgetPackage, candidateSourceCommit = Gate.ManualBudgetCommit, sourceDeltaSha256 = Gate.ManualBudgetDelta,
            proofSha256 = Gate.ManualBudgetProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckManualBudgetReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckManualBudgetReview(parsed));
    }
}
