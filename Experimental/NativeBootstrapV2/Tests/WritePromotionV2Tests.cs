using System;
using System.IO;
using System.Linq;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher;
using SiemensMCPServer.NativeLauncher;
using Xunit;

public sealed class WritePromotionV2Tests
{
    private static TransitionV2Tests.Fixture SelectBoth(bool v1AllowWrites) {
        var fixture = new TransitionV2Tests.Fixture(v1AllowWrites);
        fixture.Prepare(); fixture.Stage(); fixture.Publish();
        return fixture;
    }

    private sealed class Fixture
    {
        internal readonly TransitionV2Tests.Fixture Initial = SelectBoth(true);
        internal readonly WritePromotionPlanV2 Plan;
        internal readonly string PlanPath, ReviewPath, Journal, SelectorPath;
        internal Fixture() {
            Plan = WritePromotionV2.Prepare(Initial.Root);
            PlanPath = Path.Combine(Initial.Outer, "write-plan.json");
            ReviewPath = Path.Combine(Initial.Outer, "write-review.json");
            Journal = Selection.Safe(Initial.Root, "state/bootstrap-v2-backend-updates/" + Plan.Id);
            SelectorPath = Selection.Safe(Initial.Root, BootstrapWireV2.SelectorRelative);
        }
        internal void Publish(string reviewStatus = WritePromotionV2.ReviewStatus) {
            byte[] raw = TransitionV2.Encode(Plan);
            string planHash = Selection.Hash(raw);
            File.WriteAllBytes(PlanPath, raw);
            byte[] review = TransitionV2.Encode(new WritePromotionReviewV2 {
                Format = WritePromotionV2.ReviewFormat, Status = reviewStatus, PlanSha256 = planHash,
                PreviousSelectorSha256 = Plan.PreviousSelector.Sha256, SelectorSha256 = Plan.SelectorSha256
            });
            File.WriteAllBytes(ReviewPath, review);
            WritePromotionV2.Publish(PlanPath, planHash, ReviewPath, Selection.Hash(review));
        }
    }

    [Fact]
    public void ReviewedPromotionChangesOnlyV2WriteFlagAndRetainsTheOriginalSelector() {
        var f = new Fixture();
        string root = f.Initial.Root;
        using var previous = new SelectionV2(root);
        using var v1 = new Selection(root);
        Assert.True(v1.Data.AllowWrites);
        Assert.False(previous.Data.AllowWrites);
        var before = TransitionV2.Read(f.SelectorPath, 4096, out var original);
        string[] runtimes = Directory.GetDirectories(Path.Combine(root, "r")).OrderBy(p => p).ToArray();
        Assert.False(Directory.Exists(f.Journal));

        f.Publish();

        using var next = new SelectionV2(root);
        Assert.Equal(f.Plan.SelectorSha256, next.SelectorHash);
        Assert.True(next.Data.AllowWrites);
        Assert.Equal(previous.Runtime, next.Runtime);
        var expected = Selection.Decode<Snapshot>(TransitionV2.Encode(previous.Data));
        expected.AllowWrites = true;
        Assert.Equal(TransitionV2.Encode(expected), TransitionV2.Encode(next.Data));
        Assert.Equal(runtimes, Directory.GetDirectories(Path.Combine(root, "r")).OrderBy(p => p));
        byte[] retained = TransitionV2.Read(Path.Combine(f.Journal, "previous-selector.json"), 4096, out var backup);
        Assert.Equal(before, retained);
        Assert.Equal(original.FileId, backup.FileId);
        Assert.Equal(original.Volume, backup.Volume);
        Assert.True(File.Exists(Path.Combine(f.Journal, "published.json")));
        using var v1Readback = new Selection(root);
        Assert.Equal(v1.SnapshotHash, v1Readback.SnapshotHash);
        Assert.True(v1Readback.Data.AllowWrites);
        Assert.Equal(f.Plan.Policy.Sha256, TransitionV2.HashFile(Selection.Safe(root, "settings/safeguards.json"), 1048576));
        BackendUpdateV2.CheckAssets(root, f.Plan.FrozenAssets);
        Assert.Throws<IOException>(() => f.Publish());
    }

    [Theory]
    [InlineData("v1-pointer")]
    [InlineData("policy")]
    [InlineData("selector-identity")]
    [InlineData("launcher-time")]
    [InlineData("other-review")]
    [InlineData("extra-snapshot-change")]
    public void StalePreimagesOrDifferentReviewCannotPublish(string change) {
        var f = new Fixture();
        string root = f.Initial.Root;
        if (change == "v1-pointer") File.AppendAllText(Selection.Safe(root, "launcher/current.json"), " ");
        if (change == "policy") File.AppendAllText(Selection.Safe(root, "settings/safeguards.json"), " ");
        if (change == "selector-identity") {
            byte[] same = File.ReadAllBytes(f.SelectorPath);
            File.Move(f.SelectorPath, Path.Combine(f.Initial.Outer, "retained-test-selector.json"));
            File.WriteAllBytes(f.SelectorPath, same);
        }
        if (change == "launcher-time") {
            string launcher = Selection.Safe(root, BootstrapWireV2.LauncherName);
            File.SetLastWriteTimeUtc(launcher, File.GetLastWriteTimeUtc(launcher).AddSeconds(1));
        }
        if (change == "extra-snapshot-change") {
            f.Plan.Snapshot.Version = "other-version";
            f.Plan.Selector.SnapshotSha256 = Selection.Hash(TransitionV2.Encode(f.Plan.Snapshot));
            f.Plan.SelectorSha256 = Selection.Hash(TransitionV2.Encode(f.Plan.Selector));
        }
        string status = change == "other-review" ? "backend-stage-and-selector-only-approved" : WritePromotionV2.ReviewStatus;
        if (change == "other-review" || change == "extra-snapshot-change")
            Assert.Throws<InvalidDataException>(() => f.Publish(status));
        else
            Assert.Throws<IOException>(() => f.Publish(status));
        Assert.False(Directory.Exists(f.Journal));
        using var selection = new SelectionV2(root);
        Assert.False(selection.Data.AllowWrites);
    }

    [Fact]
    public void ReadOnlyV1ProvidesNoWriteCapabilityToPromote() {
        var f = SelectBoth(false);
        Assert.Throws<InvalidDataException>(() => WritePromotionV2.Prepare(f.Root));
    }

    [Fact]
    public void InterruptedPromotionRetainsSelectorAndBlocksTheSharedPublisherHistory() {
        var f = new Fixture();
        string path = Selection.Safe(f.Initial.Root, "launcher/snapshots/" + f.Plan.Selector.SnapshotSha256 + ".json");
        File.WriteAllText(path, "foreign snapshot; retain");
        Assert.Throws<IOException>(() => f.Publish());
        Assert.Equal("foreign snapshot; retain", File.ReadAllText(path));
        Assert.Equal(f.Plan.PreviousSelector.Sha256, TransitionV2.HashFile(f.SelectorPath, 4096));
        Assert.True(File.Exists(Path.Combine(f.Journal, "publish-intent.json")));
        Assert.False(File.Exists(Path.Combine(f.Journal, "published.json")));
        Assert.Throws<IOException>(() => TransitionV2.NoIncompleteAttempt(f.Initial.Root));
    }
}
