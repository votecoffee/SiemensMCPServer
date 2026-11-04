using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using Gate = SiemensMCPServer.Mcp.NativeMaintenanceAcceptance;

public class MaintenanceStageSchemaPublicationTests
{
    [Fact] public void OnlyTheExactReviewedCandidateAndSettledBaselineAreAccepted()
    {
        var next = new Gate.Package { Hash = Gate.StageSchemaPackage, Commit = Gate.StageSchemaCommit, BackendHash = Gate.StageSchemaBackend, Version = "26.1103.200629", Api = "V15.1" };
        var prior = new Gate.Package { Hash = Gate.IdleWorkersPackage, Commit = Gate.IdleWorkersCommit, BackendHash = Gate.IdleWorkersBackend, Version = "26.1103.192012", Api = "V15.1" };
        Gate.FixedStageSchemaPackages(next, prior);
        prior.Hash = Gate.IdleLifecyclePackage; Assert.Throws<InvalidDataException>(() => Gate.FixedStageSchemaPackages(next, prior));
        prior.Hash = Gate.IdleWorkersPackage; next.BackendHash = new string('0', 64); Assert.Throws<InvalidDataException>(() => Gate.FixedStageSchemaPackages(next, prior));
    }
    [Theory]
    [InlineData("")][InlineData("pending")][InlineData("proof")][InlineData("native")][InlineData("assets")]
    public void IndependentReviewCannotApproveAnotherProofOrExpandNativeScope(string change)
    {
        var review = JsonNode.Parse(JsonSerializer.Serialize(new { format = "siemens-idle-stage-schema-source-review-v1", status = "IDLE_STAGE_SCHEMA200629_SOURCE_AND_FOCUSED_MAINTENANCE_ACCEPTED",
            candidateZipSha256 = Gate.StageSchemaPackage, candidateSourceCommit = Gate.StageSchemaCommit, sourceDeltaSha256 = Gate.StageSchemaDelta,
            proofSha256 = Gate.StageSchemaProof, approvedLauncherAssetsPreserved = 12, newNativeSemanticsTested = false, reviewer = "Independent reviewer annotation" }))!;
        if (change == "pending") review["status"] = "pending";
        if (change == "proof") review["proofSha256"] = new string('0', 64);
        if (change == "native") review["newNativeSemanticsTested"] = true;
        if (change == "assets") review["approvedLauncherAssetsPreserved"] = 11;
        var parsed = Gate.Json(System.Text.Encoding.UTF8.GetBytes(review.ToJsonString()));
        if (change == "") Gate.CheckStageSchemaReview(parsed); else Assert.ThrowsAny<Exception>(() => Gate.CheckStageSchemaReview(parsed));
    }
}
