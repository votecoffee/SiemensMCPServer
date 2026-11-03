using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceIdleLifecyclePublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.IdleLifecyclePackage, Commit = Gate.IdleLifecycleCommit, BackendHash = Gate.IdleLifecycleBackend, Version = "26.1103.181203", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.ReferenceReadPackage, Commit = Gate.ReferenceReadCommit, BackendHash = Gate.ReferenceReadBackend, Version = "26.1103.164025", Api = "V15.1" };
        Gate.FixedIdleLifecyclePackages(next, prior);
        prior.Hash = Gate.ImageCasePackage; Assert.Throws<InvalidDataException>(() => Gate.FixedIdleLifecyclePackages(next, prior));
        prior.Hash = Gate.ReferenceReadPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedIdleLifecyclePackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-idle-lifecycle-source-review-v1", status = "IDLE181203_SOURCE_PACKAGE_AND_FOCUSED_LIFECYCLE_ACCEPTED",
            candidateZipSha256 = Gate.IdleLifecyclePackage, candidateSourceCommit = Gate.IdleLifecycleCommit, sourceDeltaSha256 = Gate.IdleLifecycleDelta,
            proofSha256 = Gate.IdleLifecycleProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckIdleLifecycleReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckIdleLifecycleReview(parsed));
    }
}
