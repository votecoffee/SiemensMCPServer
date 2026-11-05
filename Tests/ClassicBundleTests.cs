using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SiemensMCPServer;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class ClassicBundleTests
{
    [Fact] public void ConvertsAllLegacyCategoriesInDependencyOrderAndKeepsSourceBytes()
    {
        using var fixture = new Fixture();
        var categories = new[] { "ProjectGraphics", "Connections", "Cycles", "VBScripts", "TagTables", "TextLists", "GraphicLists", "ScreenTemplates", "PopupScreens", "SlideInScreens", "PermanentArea", "Screens" };
        fixture.Resource("ProjectGraphics/Graphic/Image.xml", "Hmi.Globalization.MultiLingualGraphic", "Image");
        fixture.Resource("Connections/Conn.xml", "Hmi.Communication.Connection", "Conn");
        fixture.Resource("Cycles/Cycle.xml", "Hmi.Cycle.Cycle", "Cycle");
        fixture.Resource("VBScripts/Script.xml", "Hmi.RuntimeScripting.VBScript", "Script");
        fixture.Resource("TagTables/Table.xml", "Hmi.Tag.TagTable", "Table");
        fixture.Resource("TextLists/List.xml", "Hmi.TextGraphicList.TextList", "List");
        fixture.Resource("GraphicLists/List.xml", "Hmi.TextGraphicList.GraphicList", "List");
        fixture.Resource("ScreenTemplates/Template.xml", "Hmi.Screen.ScreenTemplate", "Template");
        fixture.Resource("PopupScreens/Popup.xml", "Hmi.Screen.ScreenPopup", "Popup");
        fixture.Resource("SlideInScreens/Left.xml", "Hmi.Screen.ScreenSlidein", null, "<SlideinType>Left</SlideinType>");
        fixture.Resource("PermanentArea/PermanentArea.xml", "Hmi.Screen.ScreenOverview", null);
        fixture.Resource("Screens/Screen.xml", "Hmi.Screen.Screen", "Screen");
        fixture.Summary(categories); string before = TransferFiles.Hash(TransferFiles.Inventory(fixture.Source));
        fixture.Prepare(categories);
        var entries = TransferBundle.Read(fixture.Destination); Assert.Equal(12, entries.Length);
        Assert.Equal("$projectGraphics", entries.First().ImportPath); Assert.Equal("p:ScreenFolder/p:Screens", entries.Last().ImportPath);
        Assert.Contains(entries, e => e.Path == "p:ScreenSlideinFolder/p:ScreenSlideins/s:Left");
        Assert.Contains(entries, e => e.ImportPath == "p:ScreenOverview" && e.Path == e.ImportPath);
        Assert.Equal(before, TransferFiles.Hash(TransferFiles.Inventory(fixture.Source)));
        Assert.All(entries, e => Assert.Single(Directory.GetFiles(TransferBundle.SafePath(fixture.Destination, e.SourceDirectory), "*.xml")));
        Assert.True(TransferManifest.Verify(fixture.Destination, TransferFiles.Inventory(fixture.Destination)));
    }
    [Fact] public void XmlValidScreensWithoutRootMarkerAreNotACompleteImportPackage()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/052/Example.xml", "Hmi.Screen.Screen", "Example");
        byte[] original = File.ReadAllBytes(Path.Combine(fixture.Source, "Screens/052/Example.xml"));
        Assert.True(NativeXmlValidation.Analyze(original, "V15.1", screenConstraints: true).CanPublish);
        Assert.Contains("ExportSummary.txt", Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens" })).Message);
        Assert.False(Directory.Exists(fixture.Destination)); Assert.Equal(original, File.ReadAllBytes(Path.Combine(fixture.Source, "Screens/052/Example.xml")));
    }
    [Fact] public void AuthoredSummaryAndVerifiedManifestPrepareAnIndexedBundleWithoutClaimingNativeExport()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/052/Example.xml", "Hmi.Screen.Screen", "Example");
        fixture.SummaryText("Prepared classic import package\nProvenance: authored; no native export/import performed\nOK     Screens\n");
        TransferManifest.Write(fixture.Source); string before = TransferFiles.Hash(TransferFiles.Inventory(fixture.Source));
        fixture.Prepare(new[] { "Screens" });
        using var report = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixture.Destination, "conversion.json")));
        Assert.True(report.RootElement.GetProperty("sourceManifestVerified").GetBoolean());
        Assert.False(report.RootElement.GetProperty("guiCompleteImportCandidate").GetBoolean());
        Assert.Equal("hmi_preview_import_bundle", report.RootElement.GetProperty("receivingOperation").GetString());
        Assert.Contains("not evidence", report.RootElement.GetProperty("summaryScope").GetString());
        Assert.Equal(before, TransferFiles.Hash(TransferFiles.Inventory(fixture.Source)));
        Assert.True(TransferManifest.Verify(fixture.Destination, TransferFiles.Inventory(fixture.Destination)));
        File.AppendAllText(Path.Combine(fixture.Destination, "conversion.json"), " ");
        Assert.Throws<InvalidDataException>(() => TransferBundle.Read(fixture.Destination));
    }
    [Fact] public void StaleSourceManifestBlocksPreparationBeforePublishing()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/Example.xml", "Hmi.Screen.Screen", "Example"); fixture.Summary("Screens"); TransferManifest.Write(fixture.Source);
        fixture.SummaryText("OK     Screens\nUpdated authored package summary\n");
        Assert.Throws<InvalidDataException>(() => fixture.Prepare(new[] { "Screens" })); Assert.False(Directory.Exists(fixture.Destination));
    }
    [Fact] public void UnknownManifestCannotBeMistakenForVerifiedPackageEvidence()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/Example.xml", "Hmi.Screen.Screen", "Example"); fixture.Summary("Screens");
        fixture.Bytes("manifest.json", System.Text.Encoding.UTF8.GetBytes("{}"));
        Assert.Throws<NotSupportedException>(() => fixture.Prepare(new[] { "Screens" })); Assert.False(Directory.Exists(fixture.Destination));
    }
    [Theory][InlineData(false)][InlineData(true)]
    public void SelectedMissingOrEmptyCategoryCannotBeHiddenByAnotherValidCategory(bool createEmptyCategory)
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/Example.xml", "Hmi.Screen.Screen", "Example"); fixture.Summary("Screens", "TagTables");
        if (createEmptyCategory) Directory.CreateDirectory(Path.Combine(fixture.Source, "TagTables"));
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens", "TagTables" })); Assert.False(Directory.Exists(fixture.Destination));
    }
    [Fact] public void NestedFoldersUseNativeNamesAndSnapshotsWithoutRelocatingSidecars()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/A_B/Inner/S.xml", "Hmi.Screen.Screen", "S Ü"); fixture.Summary("Screens");
        fixture.Bytes("Screens/A_B/Inner/assets/image.png", new byte[] { 0, 255, 13, 10 });
        fixture.Prepare(new[] { "Screens" }, new[] { new ClassicFolderName { ExportedPath = "Screens/A_B", Name = "A/B" } });
        var entry = Assert.Single(TransferBundle.Read(fixture.Destination));
        Assert.Equal("p:ScreenFolder/p:Folders/n:A%2FB/p:Folders/n:Inner/p:Screens/n:S%20%C3%9C", entry.Path);
        var snapshots = TransferBundle.Snapshots(fixture.Destination); Assert.Equal(2, snapshots.Count);
        Assert.All(snapshots.Values, s => Assert.Equal("Siemens.Engineering.Hmi.Screen.ScreenUserFolder", s.NativeType));
        Assert.Equal(new byte[] { 0, 255, 13, 10 }, File.ReadAllBytes(Path.Combine(TransferBundle.SafePath(fixture.Destination, entry.SourceDirectory), "assets/image.png")));
    }
    [Fact] public void SiblingResourcesAndChildFoldersDoNotGetCopiedAsXmlCompanions()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/A.xml", "Hmi.Screen.Screen", "A"); fixture.Resource("Screens/B.xml", "Hmi.Screen.Screen", "B");
        fixture.Resource("Screens/Child/C.xml", "Hmi.Screen.Screen", "C"); fixture.Bytes("Screens/Child/C.png", new byte[] { 1 }); fixture.Bytes("Screens/root.png", new byte[] { 2 }); fixture.Summary("Screens");
        fixture.Prepare(new[] { "Screens" });
        var entries = TransferBundle.Read(fixture.Destination);
        foreach (var entry in entries.Where(e => e.ImportPath == "p:ScreenFolder/p:Screens"))
        {
            string native = TransferBundle.SafePath(fixture.Destination, entry.SourceDirectory);
            Assert.Single(Directory.GetFiles(native, "*.xml", SearchOption.AllDirectories)); Assert.True(File.Exists(Path.Combine(native, "root.png"))); Assert.False(Directory.Exists(Path.Combine(native, "Child")));
        }
    }
    [Theory]
    [InlineData("FAILED Screens - device failed")][InlineData("OK     Screens\nFAILED Screens - ambiguous")][InlineData("OK     Screens\nSKIP Screens - ambiguous")][InlineData("OK\nScreens")][InlineData("OK     TextLists")]
    public void RejectsFailedMissingOrAmbiguousSelectedCategory(string summary)
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/A.xml", "Hmi.Screen.Screen", "A"); fixture.SummaryText(summary);
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens" })); Assert.False(Directory.Exists(fixture.Destination));
    }
    [Fact] public void CanSelectSuccessfulCategoryFromPartiallyFailedExport()
    {
        using var fixture = new Fixture(); fixture.Resource("TextLists/A.xml", "Hmi.TextGraphicList.TextList", "A"); fixture.SummaryText("OK     TextLists\nFAILED Screens - unsupported");
        fixture.Prepare(new[] { "TextLists" }); Assert.Single(TransferBundle.Read(fixture.Destination));
    }
    [Fact] public void RejectsWrongTypeUnknownCategoryDuplicateNamesAndUnusedMappings()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/A.xml", "Hmi.Tag.TagTable", "A"); fixture.Summary("Screens");
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Unknown" }));
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens", "Screens" }));
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens" }));
        fixture.Resource("Screens/A.xml", "Hmi.Screen.Screen", "A");
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens" }, new[] { new ClassicFolderName { ExportedPath = "Screens/Missing", Name = "A" } }));
        fixture.Resource("Screens/B.xml", "Hmi.Screen.Screen", "A"); Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens" }));
        Assert.False(Directory.Exists(fixture.Destination));
    }
    [Fact] public void RejectsInPlaceOutputAndUnsafeOverrideBeforeCreatingArtifacts()
    {
        using var fixture = new Fixture(); fixture.Resource("Screens/A.xml", "Hmi.Screen.Screen", "A"); fixture.Summary("Screens");
        Assert.Throws<ArgumentException>(() => ClassicExportBundle.Prepare(fixture.Source, Path.Combine(fixture.Source, "nested"), new[] { "Screens" }, Array.Empty<ClassicFolderName>()));
        Assert.Throws<ArgumentException>(() => fixture.Prepare(new[] { "Screens" }, new[] { new ClassicFolderName { ExportedPath = "Screens/../other", Name = "A" } }));
        Assert.False(Directory.Exists(fixture.Destination));
    }
    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "classic-bundle-" + Guid.NewGuid().ToString("N"));
        public string Source => Path.Combine(root, "source"); public string Destination => Path.Combine(root, "converted");
        public Fixture() { Directory.CreateDirectory(Source); }
        public void Resource(string path, string type, string? name, string extra = "") => Bytes(path, System.Text.Encoding.UTF8.GetBytes("<Document><Engineering version='V15.1'/><" + type + " ID='0'><AttributeList>" + (name == null ? "" : "<Name>" + name + "</Name>") + extra + "</AttributeList></" + type + "></Document>"));
        public void Bytes(string path, byte[] bytes) { string full = Path.Combine(Source, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full, bytes); }
        public void Summary(params string[] categories) => SummaryText(string.Join("\n", categories.Select(c => "OK     " + c)));
        public void SummaryText(string summary) => File.WriteAllText(Path.Combine(Source, "ExportSummary.txt"), summary);
        public void Prepare(string[] categories, ClassicFolderName[]? mappings = null) => ClassicExportBundle.Prepare(Source, Destination, categories, mappings ?? Array.Empty<ClassicFolderName>());
        public void Dispose() { Directory.Delete(root, true); }
    }
}
