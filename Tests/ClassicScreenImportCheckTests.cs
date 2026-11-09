using System;
using System.IO;
using System.Text;
using SiemensMCPServer;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class ClassicScreenImportCheckTests
{
    private const string Root = ClassicScreenImportCheck.Root + ClassicScreenImportCheck.Screens;
    private static readonly string OtherFolder = ClassicScreenImportCheck.ChildFolder(ClassicScreenImportCheck.Root, "Helpers") + ClassicScreenImportCheck.Screens;

    private static byte[] Xml(string name, int? number) => Encoding.UTF8.GetBytes(
        $"<Document><Engineering version='V15.1'/><Hmi.Screen.Screen ID='0'><AttributeList><Name>{name}</Name>" +
        (number.HasValue ? $"<Number>{number.Value}</Number>" : "") + "</AttributeList></Hmi.Screen.Screen></Document>");

    private static ClassicScreenIdentity Candidate(string name, int? number, string destination = Root)
    {
        using var file = new MemoryStream(Xml(name, number));
        return ClassicScreenImportCheck.Read(file, destination, "candidate.xml");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidV151XmlWithOccupiedNumberIsBlockedAcrossFolders(bool overwrite)
    {
        Assert.True(NativeXmlValidation.Analyze(Xml("106 - New Name", 106), "V15.1", screenConstraints: true).CanPublish);
        var owner = new ClassicScreenIdentity(OtherFolder, "106 - Old Name", 106, "");
        var error = Assert.Throws<InvalidOperationException>(() => ClassicScreenImportCheck.RequireAvailable(
            new[] { Candidate("106 - New Name", 106) }, new[] { owner }, overwrite));
        Assert.Contains("before native dispatch", error.Message);
        Assert.Contains("Number 106", error.Message);
        Assert.Contains("106 - New Name", error.Message);
        Assert.Contains("106 - Old Name", error.Message);
        Assert.Contains(owner.ObjectPath, error.Message);
        Assert.Contains("separate deletion", error.Message);
    }

    [Fact]
    public void ExactOverwriteAllowedButCreateOnlyAndMovingTheIdentityAreBlocked()
    {
        var existing = new[] { new ClassicScreenIdentity(Root, "Existing", 106, "") };
        ClassicScreenImportCheck.RequireAvailable(new[] { Candidate("Existing", 106) }, existing, true);
        ClassicScreenImportCheck.RequireAvailable(new[] { Candidate("New", 107, OtherFolder) }, existing, false);
        Assert.Throws<InvalidOperationException>(() => ClassicScreenImportCheck.RequireAvailable(new[] { Candidate("Existing", 107) }, existing, false));
        Assert.Throws<InvalidOperationException>(() => ClassicScreenImportCheck.RequireAvailable(new[] { Candidate("Existing", 106, OtherFolder) }, existing, true));
    }

    [Fact]
    public void EntireBatchIsCheckedEvenWhenADestinationFolderDoesNotExistYet()
    {
        var none = Array.Empty<ClassicScreenIdentity>();
        Assert.Throws<InvalidOperationException>(() => ClassicScreenImportCheck.RequireAvailable(
            new[] { Candidate("First", 106), Candidate("Second", 106, OtherFolder) }, none, true));
        Assert.Throws<InvalidOperationException>(() => ClassicScreenImportCheck.RequireAvailable(
            new[] { Candidate("Repeated", 106), Candidate("Repeated", 107) }, none, true));
        Assert.Throws<InvalidOperationException>(() => ClassicScreenImportCheck.RequireAvailable(
            new[] { Candidate("Automatic", null), Candidate("Explicit", 107) }, none, true));
        ClassicScreenImportCheck.RequireAvailable(new[] { Candidate("Automatic", null) }, none, false);
    }
}
