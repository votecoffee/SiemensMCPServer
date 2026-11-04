using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenancePathBufferPublicationTests
{
    [Fact] public void PriorParticipantRequiresExactOwnerContractAndBoundedReserve()
    {
        var owner = JsonNode.Parse(JsonSerializer.Serialize(new { pid = 123, creationFileTime = "134000000000000123", image = @"C:\fixture\SiemensMCPServer.NativeLauncher.exe" }))!;
        var participant = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-index-participant-v1", contract = "execution-reference-fence-v1", reserve = 32, owner }))!;
        bool Matches() => Gate.PathBufferPriorParticipantMatches(Gate.Json(System.Text.Encoding.UTF8.GetBytes(participant.ToJsonString())), Gate.Json(System.Text.Encoding.UTF8.GetBytes(owner.ToJsonString())));
        Assert.True(Matches()); participant["reserve"] = 0; Assert.False(Matches()); participant["reserve"] = 32;
        participant["owner"]!["creationFileTime"] = "134000000000000124"; Assert.False(Matches()); participant["owner"]!["creationFileTime"] = "134000000000000123";
        participant["contract"] = "unreviewed"; Assert.False(Matches());
    }
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.PathBufferPackage, Commit = Gate.PathBufferCommit, BackendHash = Gate.PathBufferBackend, Version = "26.1104.141801", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.ManualPreflightPackage, Commit = Gate.ManualPreflightCommit, BackendHash = Gate.ManualPreflightBackend, Version = "26.1104.133856", Api = "V15.1" };
        Gate.FixedPathBufferPackages(next, prior);
        prior.Hash = Gate.IdleWorkersPackage; Assert.Throws<InvalidDataException>(() => Gate.FixedPathBufferPackages(next, prior));
        prior.Hash = Gate.ManualPreflightPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedPathBufferPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-physical-path-buffer-source-review-v1", status = "PHYSICAL_PATH141801_SOURCE_AND_BUFFER_CONTROL_ACCEPTED",
            candidateZipSha256 = Gate.PathBufferPackage, candidateSourceCommit = Gate.PathBufferCommit, sourceDeltaSha256 = Gate.PathBufferDelta,
            proofSha256 = Gate.PathBufferProof, priorWriterAccountSha256 = "b2c40a5a947211c154661ac750fb0d4fccfe3bb3ab75df2d9745b8d81257fc2c", approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckPathBufferReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckPathBufferReview(parsed));
    }
}
