using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceStdioCleanupPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.StdioCleanupPackage, Commit = Gate.StdioCleanupCommit, BackendHash = Gate.StdioCleanupBackend, Version = "26.1104.010313", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.IndependentCleanupPackage, Commit = Gate.IndependentCleanupCommit, BackendHash = Gate.IndependentCleanupBackend, Version = "26.1103.221022", Api = "V15.1" };
        Gate.FixedStdioCleanupPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedStdioCleanupPackages(next, prior));
        prior.Hash = Gate.IndependentCleanupPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedStdioCleanupPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-worker-stdio-source-review-v1", status = "WORKER_STDIO010313_SOURCE_AND_FOCUSED_CLEANUP_ACCEPTED",
            candidateZipSha256 = Gate.StdioCleanupPackage, candidateSourceCommit = Gate.StdioCleanupCommit, sourceDeltaSha256 = Gate.StdioCleanupDelta,
            proofSha256 = Gate.StdioCleanupProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckStdioCleanupReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckStdioCleanupReview(parsed));
    }
}
