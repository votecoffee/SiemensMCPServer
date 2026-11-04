using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace SiemensMCPServer.Mcp
{
    internal interface IEngineeringDeletionAudit
    {
        object DeletionProjectIdentity(string targetId);
        object AuditDeletionReferences(string targetId, EngineeringSnapshot[] targets, string directory);
    }
    internal static class DeletionReferenceAudit
    {
        internal static object Scan(string directory, EngineeringSnapshot[] targets)
        {
            var inventory = TransferFiles.Inventory(directory, validateXml: false); var hits = new List<object>(); var failures = new List<object>(); bool truncated = false;
            foreach (var file in inventory.Where(f => f.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))) {
                try {
                    XDocument doc;
                    using (var input = File.OpenRead(Path.Combine(directory, file.Path)))
                    using (var reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = NativeXmlValidation.MaximumBytes })) doc = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
                    foreach (var node in doc.Descendants()) {
                        string field = node.Name.LocalName;
                        string parentField = (string?)node.Parent?.Attribute("Name") ?? node.Parent?.Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value ?? "";
                        if (!new[] { "Screen", "ScreenName", "ScreenNumber", "ScreenId" }.Contains(field) && !(field == "Value" && new[] { "ScreenName", "ScreenNumber", "ScreenId" }.Contains(parentField))) continue;
                        string value = node.HasElements ? node.Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value ?? "" : node.Value;
                        foreach (var target in targets) {
                            string? name = target.Attributes.FirstOrDefault(a => a.Name == "Name" || a.Name == "ObjectName")?.Value;
                            string? number = target.Attributes.FirstOrDefault(a => a.Name == "Number" || a.Name == "ScreenNumber")?.Value;
                            bool match = name != null && value.Equals(name, StringComparison.OrdinalIgnoreCase)
                                || number != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && int.TryParse(number, out int expected) && n == expected;
                            if (!match) continue;
                            if (hits.Count == 2000) { truncated = true; continue; }
                            hits.Add(new { target = target.Path, sourceXml = file.Path, field, value, xmlId = (string?)node.AncestorsAndSelf().FirstOrDefault(e => e.Attribute("ID") != null)?.Attribute("ID"), classification = "static-export-reference-candidate" });
                        }
                    }
                } catch (Exception error) when (error is XmlException || error is IOException) { failures.Add(new { file.Path, error = error.Message }); }
            }
            return new { inventorySha256 = TransferFiles.Hash(inventory), candidates = hits, failures, truncated,
                scope = "Observed screen-name/number/link and structured parameter candidates in current exported XML. Review candidate semantics; absence is not proof of no references.",
                limits = new[] { "Scripts and computed names are not resolved.", "PLC/tag-driven navigation and runtime values remain unresolved.", "Openness can omit browser/camera controls; export coverage is incomplete.", "Exports and static findings do not establish native/runtime acceptance." } };
        }
    }
}
