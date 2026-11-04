using System;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace SiemensMCPServer.Mcp
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class ClassicScreenValidationInput
    {
        [JsonRequired] public string SourceDirectory { get; set; } = "";
        [JsonRequired] public string ExpectedXmlSha256 { get; set; } = "";
        public string TargetVersion { get; set; } = "V15.1";
        public string? BaselineDirectory { get; set; }
        public string? ExpectedBaselineXmlSha256 { get; set; }
        public bool AllowUnchangedBaselineWidgets { get; set; }
    }
    internal static class ClassicScreenValidation
    {
        internal static object Schema() => new { type = "object", additionalProperties = false, required = new[] { "sourceDirectory", "expectedXmlSha256" }, properties = new {
            sourceDirectory = new { type = "string" }, expectedXmlSha256 = new { type = "string" }, targetVersion = new { type = "string" },
            baselineDirectory = new { type = "string" }, expectedBaselineXmlSha256 = new { type = "string" }, allowUnchangedBaselineWidgets = new { type = "boolean" } } };
        private sealed class Source
        {
            internal string Root = "", XmlPath = "", InventoryHash = "", XmlHash = "";
            internal XDocument Document = null!;
            internal HmiValidationReport Report = null!;
            internal TransferFile[] Files = Array.Empty<TransferFile>();
        }
        private static bool Digest(string? value) => value != null && value.Length == 64 && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        private static Source Read(string root, string expected, string version)
        {
            if (!Path.IsPathRooted(root) || !Digest(expected)) throw new ArgumentException("Supply an absolute resource directory and exact lowercase XML SHA-256.");
            var files = TransferFiles.Inventory(root, validateXml: false);
            var xml = files.Where(f => !f.Path.Contains('/') && f.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (xml.Length != 1) throw new ArgumentException("Select one native screen resource XML and its original companions.");
            string path = Path.Combine(root, xml[0].Path); byte[] bytes = File.ReadAllBytes(path);
            var report = NativeXmlValidation.Analyze(bytes, version, screenConstraints: true); report.Profile = "siemens.classic-screen.import-preflight";
            report.Add("source.hash", report.SourceSha256 == expected ? "passed" : "failed", "Original source XML bytes must match the reviewed hash.");
            XDocument document;
            using (var input = new MemoryStream(bytes))
            using (var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = NativeXmlValidation.MaximumBytes }))
                document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
            if (document.Root?.Elements().Count(e => e.Name.LocalName.StartsWith("Hmi.Screen.", StringComparison.Ordinal)) != 1)
                report.Add("screen.resource", "failed", "Expected one top-level native classic screen resource.");
            if (version != "V15.1") report.Add("screen.profile", "unsupported", "This screen preflight profile currently targets classic V15.1.");
            // Companion validation reads the actual staged files; a caller's
            // list of filenames is not proof that graphics exist.
            try { TransferFiles.ValidateXmlCompanions(root); report.Add("screen.companions", "passed", "Native external-path companions exist inside this resource; filenames were not changed."); }
            catch (Exception error) when (error is ArgumentException || error is IOException || error is InvalidDataException || error is InvalidOperationException)
            { report.Add("screen.companions", "failed", error.Message); }
            string inventoryHash = TransferFiles.Hash(files);
            if (inventoryHash != TransferFiles.Hash(TransferFiles.Inventory(root, validateXml: false))) throw new IOException("Resource changed while validating; no result is reusable.");
            return new Source { Root = root, XmlPath = xml[0].Path, XmlHash = report.SourceSha256, InventoryHash = inventoryHash, Files = files, Document = document, Report = report };
        }
        private static string? Scalar(XElement node, string name) => node.Elements().Where(e => e.Name.LocalName == "AttributeList").SelectMany(e => e.Elements()).FirstOrDefault(e => e.Name.LocalName == name)?.Value;
        private static string WidgetKey(XElement node) => string.Join("/", node.AncestorsAndSelf().Reverse().Where(e => e.Name.LocalName.StartsWith("Hmi.Screen.", StringComparison.Ordinal)).Select(e => e.Name.LocalName + ":" + Scalar(e, "ObjectName") + ":" + Scalar(e, "Name")));
        private static bool MissingList(XElement node) => !node.Elements().Where(e => e.Name.LocalName == "LinkList").SelectMany(e => e.Elements()).Any(e => e.Name.LocalName == "TextList" && e.Elements().Any(n => n.Name.LocalName == "Name" && !string.IsNullOrWhiteSpace(n.Value)));
        internal static object Analyze(ClassicScreenValidationInput input)
        {
            var source = Read(input.SourceDirectory, input.ExpectedXmlSha256, input.TargetVersion); Source? baseline = null;
            if (input.BaselineDirectory != null) {
                if (!Digest(input.ExpectedBaselineXmlSha256)) throw new ArgumentException("Baseline reuse requires its exact source XML SHA-256.");
                baseline = Read(input.BaselineDirectory, input.ExpectedBaselineXmlSha256!, input.TargetVersion);
                if (!baseline.Report.Checks.Single(c => c.Id == "source.hash").Status.Equals("passed", StringComparison.Ordinal)) throw new InvalidOperationException("Baseline XML hash differs.");
            }
            if (input.AllowUnchangedBaselineWidgets && baseline == null) throw new ArgumentException("Unchanged-widget qualification requires a hash-bound baseline.");
            foreach (var widget in source.Document.Descendants().Where(e => e.Name.LocalName == "Hmi.Screen.SymbolicIOField")) {
                if (Scalar(widget, "Mode") == "TwoState" || !MissingList(widget)) continue;
                string key = WidgetKey(widget); bool unchanged = false;
                if (baseline != null && input.AllowUnchangedBaselineWidgets) {
                    var matches = baseline.Document.Descendants().Where(e => e.Name.LocalName == widget.Name.LocalName && WidgetKey(e) == key).ToArray();
                    unchanged = matches.Length == 1 && TextListDocument.Hash(matches[0].ToString(SaveOptions.DisableFormatting)) == TextListDocument.Hash(widget.ToString(SaveOptions.DisableFormatting));
                }
                source.Report.Add("screen.symbolic-text-list", unchanged ? "passed" : "failed", unchanged
                    ? "Explicitly reused unchanged widget from the hash-bound baseline; native whitespace and IDs match. This is authored-baseline qualification, not native acceptance."
                    : "A symbolic list selector requires a named TextList. TwoState inline-text mode does not require a list; new/unassigned selectors are not exempt.", key);
            }
            if (!source.Report.Checks.Any(c => c.Id == "screen.symbolic-text-list")) source.Report.Add("screen.symbolic-text-list", "passed", "No unassigned symbolic list selectors; TwoState inline-text controls do not require a TextList.");
            if (source.InventoryHash != TransferFiles.Hash(TransferFiles.Inventory(source.Root, validateXml: false)) || baseline != null && baseline.InventoryHash != TransferFiles.Hash(TransferFiles.Inventory(baseline.Root, validateXml: false))) throw new IOException("Source or baseline changed during validation.");
            return new { report = source.Report, sourceXml = source.XmlPath, sourceInventorySha256 = source.InventoryHash, sourceFiles = source.Files,
                baselineXmlSha256 = baseline?.XmlHash, baselineInventorySha256 = baseline?.InventoryHash,
                baselineScope = "Whole-file XML bytes and companion inventory are hash-bound. Widget comparison preserves parsed native whitespace and IDs; it is not an original-byte slice or native acceptance.",
                sourceModified = false, acceptance = source.Report.Acceptance };
        }
    }
}
