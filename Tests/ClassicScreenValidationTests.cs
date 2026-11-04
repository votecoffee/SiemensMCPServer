using System;
using System.IO;
using System.Text;
using System.Text.Json;
using SiemensMCPServer;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.Extensions;
using Xunit;

public sealed class ClassicScreenValidationTests
{
    private static string Xml(string mode) => "<Document><Engineering version='V15.1'/><Hmi.Screen.Screen ID='0'><AttributeList><Name>Example</Name></AttributeList><ObjectList><Hmi.Screen.SymbolicIOField ID='1' CompositionName='ScreenItems'><AttributeList><ObjectName>Status</ObjectName><Mode>" + mode + "</Mode></AttributeList></Hmi.Screen.SymbolicIOField></ObjectList></Hmi.Screen.Screen></Document>";
    private static string Write(string xml) {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "ScreenValidation-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); File.WriteAllBytes(Path.Combine(root, "screen.xml"), Encoding.UTF8.GetBytes(xml)); return root;
    }
    private static ClassicScreenValidationInput Input(string root) => new ClassicScreenValidationInput { SourceDirectory = root, ExpectedXmlSha256 = TextListDocument.Hash(File.ReadAllBytes(Path.Combine(root, "screen.xml"))) };
    private static JsonElement Analyze(ClassicScreenValidationInput input) => JsonSerializer.SerializeToElement(ClassicScreenValidation.Analyze(input), JsonDefaults.Options);
    [Theory][InlineData("TwoState", true)][InlineData("TextList", false)][InlineData("", false)]
    public void TwoStateIsModeAwareAndNewUnassignedSelectorsStayBlocked(string mode, bool expected) {
        string root = Write(Xml(mode)); byte[] before = File.ReadAllBytes(Path.Combine(root, "screen.xml"));
        Assert.Equal(expected, Analyze(Input(root)).GetProperty("report").GetProperty("canPublish").GetBoolean()); Assert.Equal(before, File.ReadAllBytes(Path.Combine(root, "screen.xml")));
    }
    [Fact] public void BaselineQualificationRequiresItsHashAndExactWidgetWhitespaceAndDoesNotExemptKnownNativeRejection() {
        string xml = Xml("TextList"), source = Write(xml), baseline = Write(xml); var input = Input(source); input.BaselineDirectory = baseline; input.ExpectedBaselineXmlSha256 = Input(baseline).ExpectedXmlSha256; input.AllowUnchangedBaselineWidgets = true;
        Assert.True(Analyze(input).GetProperty("report").GetProperty("canPublish").GetBoolean());
        input.ExpectedBaselineXmlSha256 = new string('a', 64); Assert.Throws<InvalidOperationException>(() => Analyze(input)); input.ExpectedBaselineXmlSha256 = Input(baseline).ExpectedXmlSha256;
        File.WriteAllText(Path.Combine(source, "screen.xml"), xml.Replace("<Mode>", "\n <Mode>"), new UTF8Encoding(false)); input.ExpectedXmlSha256 = Input(source).ExpectedXmlSha256;
        Assert.False(Analyze(input).GetProperty("report").GetProperty("canPublish").GetBoolean());
        string invalid = "<Document><Engineering version='V15.1'/><Hmi.Screen.Screen ID='0'><ObjectList><Hmi.Screen.Group ID='1'><ObjectList><Hmi.Dynamic.VisibilityAnimation ID='2'/></ObjectList></Hmi.Screen.Group></ObjectList></Hmi.Screen.Screen></Document>";
        source = Write(invalid); baseline = Write(invalid); input = Input(source); input.BaselineDirectory = baseline; input.ExpectedBaselineXmlSha256 = Input(baseline).ExpectedXmlSha256; input.AllowUnchangedBaselineWidgets = true;
        Assert.False(Analyze(input).GetProperty("report").GetProperty("canPublish").GetBoolean());
    }
    [Fact] public void CompanionChecksUseActualFilesAndPreserveNamesAndSourceBytes() {
        string xml = Xml("TwoState").Replace("</Document>", "<Binary external='path'>Example.png</Binary></Document>"), root = Write(xml); var input = Input(root);
        Assert.False(Analyze(input).GetProperty("report").GetProperty("canPublish").GetBoolean());
        File.WriteAllBytes(Path.Combine(root, "Example.png"), new byte[] { 1, 2, 3 });
        var report = Analyze(input); Assert.True(report.GetProperty("report").GetProperty("canPublish").GetBoolean()); Assert.Equal(2, report.GetProperty("sourceFiles").GetArrayLength()); Assert.Equal(xml, File.ReadAllText(Path.Combine(root, "screen.xml")));
    }
    [Fact] public void ComfortWorkerAdvertisesAndDispatchesTheReadOnlyScreenOperation() {
        var descriptor = System.Linq.Enumerable.Single(FeatureOperations.Describe("comfort"), op => op.Name == "validate_native_screen");
        Assert.Equal("local", descriptor.Route); Assert.False(descriptor.Preview);
        string root = Write(Xml("TwoState")); var result = FeatureOperations.Execute("comfort", "validate_native_screen", JsonSerializer.SerializeToElement(Input(root), JsonDefaults.Options));
        Assert.True(result.GetProperty("report").GetProperty("canPublish").GetBoolean()); Assert.False(result.GetProperty("sourceModified").GetBoolean());
    }
}
