using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceManualPreflightPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.ManualPreflightPackage, Commit = Gate.ManualPreflightCommit, BackendHash = Gate.ManualPreflightBackend, Version = "26.1104.133856", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.SuccessorCoveragePackage, Commit = Gate.SuccessorCoverageCommit, BackendHash = Gate.SuccessorCoverageBackend, Version = "26.1104.131330", Api = "V15.1" };
        Gate.FixedManualPreflightPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedManualPreflightPackages(next, prior));
        prior.Hash = Gate.SuccessorCoveragePackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedManualPreflightPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-manual-preflight-source-review-v1", status = "MANUAL_PREFLIGHT133856_SOURCE_AND_BOUNDARY_CONTROL_ACCEPTED",
            candidateZipSha256 = Gate.ManualPreflightPackage, candidateSourceCommit = Gate.ManualPreflightCommit, sourceDeltaSha256 = Gate.ManualPreflightDelta,
            proofSha256 = Gate.ManualPreflightProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckManualPreflightReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckManualPreflightReview(parsed));
    }
}
