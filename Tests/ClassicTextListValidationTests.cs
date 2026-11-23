using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using SiemensMCPServer;
using SiemensMCPServer.Extensions;
using SiemensMCPServer.Mcp;
using Xunit;

namespace SiemensMCPServer.Tests;

public sealed class ClassicTextListValidationTests
{
    private static ClassicDeltaValidation Request()
    {
        var before = new TextListDocument(NativeXmlValidationTests.NativeFixture());
        var changes = new[] { new ClassicTextListChange { Action = "addEntry", Entry = "8", TemplateEntry = "7", Translations = new[] {
            new ClassicTranslation { Culture = "en-US", Text = "New entry" }, new ClassicTranslation { Culture = "es-ES", Text = "" } } } };
        var edits = new[] { new TextEdit { Entry = "7", Culture = "en-US", ExpectedText = "Old & ready", NewText = "Reviewed label" } };
        var after = before.ChangeStructure(changes, new[] { "en-US", "es-ES" }).Edit(edits);
        return new ClassicDeltaValidation { BeforeXml = before.Serialize(), CandidateXml = after.Serialize(), ExpectedBeforeFingerprint = before.Fingerprint,
            ExpectedCandidateSha256 = TextListDocument.Hash(after.Serialize()), Changes = changes, Edits = edits, ActiveCultures = new[] { "en-US", "es-ES" },
            BlankOtherNewTranslations = true, AuthoredCulture = "en-US" };
    }
    private static JsonElement Check(ClassicDeltaValidation request) => FeatureOperations.Execute("comfort", "validate_text_list_delta", ExtensionWire.Json(request));

    [Fact]
    public void AdvertisesCallableNamedValidationProfiles()
    {
        Assert.Contains(FeatureOperations.Describe("comfort"), d => d.Name == "validate_text_list_delta" && d.Route == "local" && !d.Preview);
        var schema = FeatureOperations.Describe("comfort").Single(d => d.Name == "validate_text_list_delta").InputSchema;
        Assert.Equal("newText", schema.GetProperty("properties").GetProperty("edits").GetProperty("items").GetProperty("required")[3].GetString());
        Assert.Contains("no added BOM", schema.GetProperty("properties").GetProperty("expectedCandidateSha256").GetProperty("description").GetString());
        var request = Request(); var result = Check(request);
        Assert.Equal("passed", result.GetProperty("validation").GetProperty("status").GetString());
        Assert.Equal("not-run", result.GetProperty("validation").GetProperty("acceptance").GetProperty("nativeImport").GetString());
        Assert.False(result.GetProperty("projectChanged").GetBoolean());
        Assert.False(result.GetProperty("downloadPerformed").GetBoolean());
        Assert.Equal(request.ExpectedCandidateSha256, result.GetProperty("candidateSha256").GetString());
    }

    [Theory]
    [InlineData("Español intacto", "Unrequested translation")]
    [InlineData("Fallback", "Unexpected default")]
    [InlineData("<From>8</From>", "<From>9</From>")]
    public void CompleteSemanticComparisonRejectsUnselectedLanguageDefaultAndKeyChanges(string old, string replacement)
    {
        var request = Request(); request.CandidateXml = request.CandidateXml.Replace(old, replacement); request.ExpectedCandidateSha256 = "";
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
    }

    [Fact]
    public void RejectsStaleBaselineAndReviewedCandidateHash()
    {
        var request = Request(); request.ExpectedBeforeFingerprint = new string('0', 64);
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
        request = Request(); request.ExpectedCandidateSha256 = new string('0', 64);
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
    }

    [Fact]
    public void ExplicitBlankPolicyDoesNotInventTranslations()
    {
        var request = Request(); request.Changes[0].Translations[1].Text = "Invented";
        var before = new TextListDocument(request.BeforeXml);
        request.CandidateXml = before.ChangeStructure(request.Changes, request.ActiveCultures).Edit(request.Edits).Serialize();
        request.ExpectedCandidateSha256 = "";
        Assert.Contains(Check(request).GetProperty("validation").GetProperty("checks").EnumerateArray(), c => c.GetProperty("id").GetString() == "delta.new-translations" && c.GetProperty("status").GetString() == "failed");
    }

    [Fact]
    public void SuppliedNativeExportComparisonDoesNotAssertImportCompileOrSave()
    {
        var request = Request(); request.ReadbackXml = request.CandidateXml;
        var result = Check(request);
        Assert.Equal("passed", result.GetProperty("validation").GetProperty("status").GetString());
        Assert.Equal(result.GetProperty("candidateFingerprint").GetString(), result.GetProperty("readbackFingerprint").GetString());
        Assert.Equal("not-run", result.GetProperty("validation").GetProperty("acceptance").GetProperty("compile").GetString());
        request.ReadbackXml = request.BeforeXml;
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
    }

    [Fact]
    public void ByteProfileMarksInheritedAliasAsBlockingWithoutExemption()
    {
        string xml = Encoding.UTF8.GetString(NativeXmlValidationTests.Utf8(NativeXmlValidationTests.NativeFixture(), "<?xml version='1.0' encoding='utf8'?>"));
        var bytes = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml));
        var result = FeatureOperations.Execute("comfort", "validate_native_text_list", ExtensionWire.Json(new ClassicByteValidation { XmlBytesBase64 = bytes, BaselineBytesBase64 = bytes }));
        Assert.Equal("failed", result.GetProperty("status").GetString());
        Assert.False(result.GetProperty("canPublish").GetBoolean());
        Assert.Contains(result.GetProperty("checks").EnumerateArray(), c => c.GetProperty("classification").GetString() == "inherited-still-blocking");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeBreakAddAndEditPlansComparePlainNewlinesWithoutLosingOtherContent(bool nativeTemplate)
    {
        var xml = XDocument.Parse(NativeXmlValidationTests.NativeFixture());
        xml.Descendants("Text").First().ReplaceNodes(nativeTemplate
            ? XElement.Parse("<body><p>CAMERA FAULT<br/>PRESS FAULT RESET</p></body>")
            : new XText("CAMERA FAULT\nPRESS FAULT RESET"));
        var before = new TextListDocument(xml.ToString(SaveOptions.DisableFormatting));
        var changes = new[] { new ClassicTextListChange { Action = "addEntry", Entry = "8", TemplateEntry = "7", Translations = new[] {
            new ClassicTranslation { Culture = "en-US", Text = "NEW & <FAULT>\n\nRESET\n" }, new ClassicTranslation { Culture = "es-ES", Text = "" } } } };
        var edits = new[] { new TextEdit { Entry = "7", Culture = "en-US", ExpectedText = "CAMERA FAULT\nPRESS FAULT RESET", NewText = "CAMERA READY\nPRESS START" } };
        // Construct the candidate independently using the native paragraph representation.
        var candidate = XDocument.Parse(before.Serialize());
        var entry = candidate.Descendants("Hmi.TextGraphicList.TextListEntry").First();
        var added = new XElement(entry);
        added.Element("AttributeList")!.Element("From")!.Value = "8";
        added.Element("AttributeList")!.Element("To")!.Value = "8";
        added.Descendants("Text").First().ReplaceNodes(XElement.Parse("<body><p>NEW &amp; &lt;FAULT&gt;<br/><br/>RESET<br/></p></body>"));
        added.Descendants("Text").Last().ReplaceNodes(new XElement("body", new XElement("p", "")));
        entry.Parent!.Add(added);
        entry.Descendants("Text").First().ReplaceNodes(XElement.Parse("<body><p>CAMERA READY<br/>PRESS START</p></body>"));
        var request = new ClassicDeltaValidation { BeforeXml = before.Serialize(), CandidateXml = candidate.ToString(SaveOptions.DisableFormatting),
            ExpectedBeforeFingerprint = before.Fingerprint, Changes = changes, Edits = edits, ActiveCultures = new[] { "en-US", "es-ES" } };
        request.ReadbackXml = request.CandidateXml.Replace("<br />", "\n").Replace("<br/>", "\n");
        var result = Check(request);
        Assert.Equal("passed", result.GetProperty("validation").GetProperty("status").GetString());
        Assert.All(result.GetProperty("differences").EnumerateArray(), r => Assert.True(r.GetProperty("matchesPlan").GetBoolean()));
        Assert.Equal("NEW & <FAULT>\n\nRESET\n", result.GetProperty("differences").EnumerateArray().Single(r => r.GetProperty("entry").GetString() == "8" && r.GetProperty("culture").GetString() == "en-US").GetProperty("candidate").GetString());
        request.CandidateXml = request.CandidateXml.Replace("Español intacto", "Unrequested");
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
    }

    [Fact]
    public void PlainBreakComparisonDoesNotRedefineExistingFingerprintsOrHideMetadataAndCrDrift()
    {
        var plain = new TextListDocument(TextListTests.Fixture("First\nSecond"));
        var xml = XDocument.Parse(plain.Serialize());
        xml.Descendants("Text").First().ReplaceNodes(XElement.Parse("<body><p>First<br/>Second</p></body>"));
        var native = new TextListDocument(xml.ToString(SaveOptions.DisableFormatting));
        Assert.NotEqual(plain.Fingerprint, native.Fingerprint);
        Assert.Equal(plain.PreservationFingerprint, native.PreservationFingerprint);
        var cr = plain.Edit(new[] { new TextEdit { Entry = "7", Culture = "en-US", ExpectedText = "First\nSecond", NewText = "First\r\nSecond" } });
        Assert.NotEqual(native.PreservationFingerprint, cr.PreservationFingerprint);
        xml.Descendants("p").First().SetAttributeValue("style", "color:red");
        Assert.NotEqual(plain.PreservationFingerprint, new TextListDocument(xml.ToString()).PreservationFingerprint);
        var request = Request();
        request.CandidateXml = request.CandidateXml.Replace("<ListRange>Decimal</ListRange>", "<ListRange>Binary</ListRange>");
        request.ExpectedCandidateSha256 = "";
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("<body><p style='color:red'>Old &amp; ready<br/>RESET</p></body>")]
    [InlineData("<body><p>Old &amp; ready<span>RESET</span></p></body>")]
    [InlineData("<body><p>Old &amp; ready<br ref='tag'/></p></body>")]
    [InlineData("<body><p>Old &amp; ready<br>RESET</br></p></body>")]
    [InlineData("<body><p>Old &amp; ready<field>RESET</field></p></body>")]
    [InlineData("<body><p>Old &amp; ready</p><p>RESET</p></body>")]
    [InlineData("<body xmlns='urn:unknown'><p>Old &amp; ready<br/>RESET</p></body>")]
    [InlineData("<body><p>Old &amp; ready<!-- comment --><br/>RESET</p></body>")]
    public void StyledDynamicAndUnknownMarkupCannotBecomeTemplatesOrEditableText(string markup)
    {
        var request = Request();
        var xml = XDocument.Parse(request.BeforeXml); xml.Descendants("Text").First().ReplaceNodes(XElement.Parse(markup));
        var before = new TextListDocument(xml.ToString());
        request.BeforeXml = before.Serialize(); request.CandidateXml = before.Serialize(); request.ExpectedBeforeFingerprint = before.Fingerprint; request.ExpectedCandidateSha256 = "";
        Assert.False(before.Read().First().Editable);
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
        request.Changes = Array.Empty<ClassicTextListChange>();
        Assert.Equal("failed", Check(request).GetProperty("validation").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OriginalByteHashesRemainDistinctFromSuppliedStringUtf8Hashes(bool utf16)
    {
        var request = Request();
        var encoding = utf16 ? (Encoding)new UnicodeEncoding(false, true, true) : new UTF8Encoding(true, true);
        var xml = "<?xml version='1.0' encoding='" + (utf16 ? "utf-16" : "utf-8") + "'?>\r\n" + request.BeforeXml;
        var bytes = encoding.GetPreamble().Concat(encoding.GetBytes(xml)).ToArray();
        var byteResult = FeatureOperations.Execute("comfort", "validate_native_text_list", ExtensionWire.Json(new ClassicByteValidation {
            XmlBytesBase64 = Convert.ToBase64String(bytes), ExpectedSha256 = TextListDocument.Hash(bytes) }));
        Assert.Equal("passed", byteResult.GetProperty("status").GetString());
        Assert.Equal(TextListDocument.Hash(bytes), byteResult.GetProperty("sourceSha256").GetString());
        request.BeforeXml = xml;
        request.ExpectedCandidateSha256 = TextListDocument.Hash(request.CandidateXml);
        var result = Check(request);
        Assert.Equal("passed", result.GetProperty("validation").GetProperty("status").GetString());
        Assert.Equal(TextListDocument.Hash(xml), result.GetProperty("validation").GetProperty("sourceSha256").GetString());
        Assert.NotEqual(TextListDocument.Hash(bytes), TextListDocument.Hash(xml));
        Assert.False(result.GetProperty("originalBytesVerified").GetBoolean());
        Assert.Contains("no added BOM", result.GetProperty("hashScope").GetString());
    }
}
