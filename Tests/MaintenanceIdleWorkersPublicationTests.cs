using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceIdleWorkersPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.IdleWorkersPackage, Commit = Gate.IdleWorkersCommit, BackendHash = Gate.IdleWorkersBackend, Version = "26.1103.192012", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.IdleLifecyclePackage, Commit = Gate.IdleLifecycleCommit, BackendHash = Gate.IdleLifecycleBackend, Version = "26.1103.181203", Api = "V15.1" };
        Gate.FixedIdleWorkersPackages(next, prior);
        prior.Hash = Gate.ReferenceReadPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedIdleWorkersPackages(next, prior));
        prior.Hash = Gate.IdleLifecyclePackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedIdleWorkersPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-idle-workers-source-review-v1", status = "IDLE_WORKERS192012_SOURCE_PACKAGE_AND_FOCUSED_LIFECYCLE_ACCEPTED",
            candidateZipSha256 = Gate.IdleWorkersPackage, candidateSourceCommit = Gate.IdleWorkersCommit, sourceDeltaSha256 = Gate.IdleWorkersDelta,
            proofSha256 = Gate.IdleWorkersProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckIdleWorkersReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckIdleWorkersReview(parsed));
    }
}
