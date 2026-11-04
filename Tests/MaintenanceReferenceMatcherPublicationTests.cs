using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceReferenceMatcherPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.ReferenceMatcherPackage, Commit = Gate.ReferenceMatcherCommit, BackendHash = Gate.ReferenceMatcherBackend, Version = "26.1104.120656", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.FourReadersPackage, Commit = Gate.FourReadersCommit, BackendHash = Gate.FourReadersBackend, Version = "26.1104.113050", Api = "V15.1" };
        Gate.FixedReferenceMatcherPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedReferenceMatcherPackages(next, prior));
        prior.Hash = Gate.FourReadersPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedReferenceMatcherPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-reference-matcher-source-review-v1", status = "REFERENCE_MATCHER120656_SOURCE_AND_COMPONENT_PARITY_ACCEPTED",
            candidateZipSha256 = Gate.ReferenceMatcherPackage, candidateSourceCommit = Gate.ReferenceMatcherCommit, sourceDeltaSha256 = Gate.ReferenceMatcherDelta,
            proofSha256 = Gate.ReferenceMatcherProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckReferenceMatcherReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckReferenceMatcherReview(parsed));
    }
}
