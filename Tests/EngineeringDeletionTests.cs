using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SiemensMCPServer;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class EngineeringDeletionTests
{
    private sealed class Backend : IEngineeringBackend
    {
        internal readonly Dictionary<string, EngineeringSnapshot> States = new Dictionary<string, EngineeringSnapshot>();
        internal int Attempts; internal bool Partial;
        internal Backend() {
            States.Add("", new EngineeringSnapshot { TargetId = "hmi", Path = "", NativeType = "Siemens.Engineering.Hmi.HmiTarget" });
            for (int n = 0; n < 2; n++) {
                string name = "Helper" + n, path = "p:ScreenFolder/p:Screens/n:" + name;
                States.Add(path, new EngineeringSnapshot { TargetId = "hmi", Path = path, NativeType = "Siemens.Engineering.Hmi.Screen.Screen", CanDelete = true, CanExport = true,
                    Attributes = new[] { new EngineeringValue { Name = "Name", Type = typeof(string).AssemblyQualifiedName!, Value = name }, new EngineeringValue { Name = "Number", Type = typeof(int).AssemblyQualifiedName!, Value = (100 + n).ToString() } } });
            }
        }
        public EngineeringSnapshot ReadEngineering(string targetId, string path) => States[path];
        public void ValidateCreation(EngineeringSnapshot state, string type, CreationArgument[] args) => throw new NotSupportedException();
        public object ExportEngineering(string targetId, string path, string directory, bool requireComplete) { Directory.CreateDirectory(directory); File.WriteAllText(Path.Combine(directory, "baseline.xml"), "<Document><Name>" + path + "</Name></Document>"); return new { }; }
        public object ValidateImport(EngineeringPlan plan) => throw new NotSupportedException();
        public object ApplyEngineering(EngineeringPlan plan) { Attempts++; plan.NativeDispatchEntered = true; States.Remove(plan.Deletions[0].Target.Path); if (Partial) throw new IOException("synthetic uncertain native result"); return new { deleted = plan.Deletions.Select(d => d.Target.Path).ToArray() }; }
    }
    private static string Root() { string path = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "DeletePlan-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
    private static EngineeringDeletionManifest Manifest(Backend backend, string root) => new EngineeringDeletionManifest { Format = "siemens-hmi-deletions-v1", ProjectPath = Path.Combine(root, "Example.ap15_1"), HmiId = "hmi", Objects = backend.States.Values.Where(s => s.Path != "").Select(s => new EngineeringDeletionTarget { Path = s.Path, NativeType = s.NativeType, ExpectedFingerprint = s.Fingerprint, ScreenNumber = int.Parse(s.Attributes.Single(a => a.Name == "Number").Value) }).ToArray() };
    private static string Write(EngineeringDeletionManifest value, string root) { string file = Path.Combine(root, "deletion-manifest.json"); File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(value, JsonDefaults.Options)); return file; }
    private static JsonElement J(object value) => JsonSerializer.SerializeToElement(value, JsonDefaults.Options);
    [Fact] public void ExplicitListBindsTwoExactScreensAndOneAttemptRetainsUncertainOutcome() {
        string root = Root(); var backend = new Backend { Partial = true }; var manifest = Manifest(backend, root); string file = Write(manifest, root);
        var settings = new SafeguardSettings { AllowApply = true, AllowDelete = true, AllowArchive = true }; var workflow = new EngineeringWorkflow(backend, Path.Combine(root, "plans"), () => settings);
        var preview = J(workflow.Preview("delete", "hmi", "", backend.States[""].Fingerprint, sourceDirectory: file)); Assert.Equal(2, preview.GetProperty("deletions").GetArrayLength()); Assert.Contains("native project archive", preview.GetProperty("restoration").GetString());
        string id = preview.GetProperty("planId").GetString()!, hash = preview.GetProperty("candidateSha256").GetString()!;
        Assert.Throws<IOException>(() => workflow.Apply(id, hash)); Assert.Throws<InvalidOperationException>(() => workflow.Apply(id, hash)); Assert.Equal(1, backend.Attempts);
        using var outcome = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(preview.GetProperty("artifactDirectory").GetString()!, "apply.json")));
        Assert.Equal("native-outcome-needs-inspection", outcome.RootElement.GetProperty("state").GetString()); Assert.False(outcome.RootElement.GetProperty("retryAllowed").GetBoolean());
    }
    [Theory][InlineData("wildcard")][InlineData("number")][InlineData("root")][InlineData("permanent")][InlineData("duplicate")][InlineData("overlap")]
    public void AmbiguousProtectedOrStaleManifestTargetsAreRejected(string change) {
        string root = Root(); var backend = new Backend(); var value = Manifest(backend, root);
        if (change == "wildcard") value.Objects[0].Path += "%2A";
        if (change == "number") value.Objects[0].ScreenNumber = null;
        if (change == "root") value.Objects[0].Path = "";
        if (change == "permanent") value.Objects[0].NativeType = "Siemens.Engineering.Hmi.Screen.PermanentArea";
        if (change == "duplicate") value.Objects[1].Path = value.Objects[0].Path;
        if (change == "overlap") value.Objects[1].Path = value.Objects[0].Path + "/p:ScreenItems/n:Child";
        Assert.ThrowsAny<ArgumentException>(() => value.Validate()); Assert.Equal(0, backend.Attempts);
    }
    [Fact] public void ScreenNumberTypeFingerprintArchivePolicyAndEvidenceTamperingBlockApply() {
        string root = Root(); var backend = new Backend(); var value = Manifest(backend, root); var actual = backend.States[value.Objects[0].Path];
        value.Objects[0].ScreenNumber++; Assert.Throws<InvalidOperationException>(() => EngineeringDeletionManifest.Match(value.Objects[0], actual)); value.Objects[0].ScreenNumber--;
        string file = Write(value, root); var settings = new SafeguardSettings { AllowApply = true, AllowDelete = true, AllowArchive = false }; var workflow = new EngineeringWorkflow(backend, Path.Combine(root, "plans"), () => settings);
        var preview = J(workflow.Preview("delete", "hmi", "", backend.States[""].Fingerprint, sourceDirectory: file)); string id = preview.GetProperty("planId").GetString()!, hash = preview.GetProperty("candidateSha256").GetString()!;
        Assert.Throws<InvalidOperationException>(() => workflow.Apply(id, hash)); settings.AllowArchive = true;
        File.AppendAllText(Path.Combine(preview.GetProperty("artifactDirectory").GetString()!, "deletion-references.json"), " "); Assert.Throws<InvalidOperationException>(() => workflow.Apply(id, hash)); Assert.Equal(0, backend.Attempts);
    }
    [Fact] public void StaticExportCandidatesExposeDynamicNavigationLimits() {
        string root = Root(); var backend = new Backend(); File.WriteAllText(Path.Combine(root, "source.xml"), "<Document><ScreenName>Helper0</ScreenName><Parameter Name='ScreenNumber'><Value>101</Value></Parameter></Document>");
        var report = J(DeletionReferenceAudit.Scan(root, backend.States.Values.Where(s => s.Path != "").ToArray())); Assert.Equal(2, report.GetProperty("candidates").GetArrayLength()); Assert.Contains("PLC", report.GetProperty("limits")[1].GetString());
    }
}
