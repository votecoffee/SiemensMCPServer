using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIdleStageSchemaTests
{
    [Theory]
    [InlineData("{\"executionReleased\":true}", "", true)]
    [InlineData("{\"executionReleased\":false}", "", true)]
    [InlineData("{\"executionReleased\":\"true\"}", "", false)]
    [InlineData("{\"executionReleased\":1}", "", false)]
    [InlineData("{\"executionReleased\":true,\"native\":\"payload\"}", "", false)]
    [InlineData("{}", "", false)]
    [InlineData("{\"executionReleased\":true}", "unknown-stage", false)]
    [InlineData("{\"executionReleased\":true}", "identity", false)]
    [InlineData("{\"executionReleased\":true}", "invented-exit", false)]
    public void OnlyTheExactIdleStageWithBooleanDetailsAndUnknownOutcomeIsLifecycleMetadata(string details, string change, bool valid)
    {
        string root = @"C:\sanitized\native-stage";
        var row = JsonNode.Parse("{\"format\":\"siemens-native-stage-v1\",\"utc\":\"2026-11-04T00:40:02Z\",\"identity\":{\"pid\":123,\"creationFileTime\":\"134000000000000123\",\"image\":\"C:\\\\sanitized\\\\native-stage\\\\SiemensMCPServer.NativeLauncher.exe\"},\"stage\":\"local-idle-drained\",\"details\":null,\"observedTerminal\":\"UNKNOWN\",\"nativeOutcome\":\"Inspect native journals separately; this is lifecycle metadata.\"}")!;
        row["details"] = JsonNode.Parse(details);
        if (change == "unknown-stage") row["stage"] = "local-idle-drained-extra";
        if (change == "identity") row["identity"]!["pid"] = 124;
        if (change == "invented-exit") row["observedTerminal"] = "exit0";
        byte[] bytes = Encoding.UTF8.GetBytes(row.ToJsonString());
        bool Read() => NativeIndexMaintenance.LifecycleOnly(root, "state/launcher-stages/123-134000000000000123.jsonl", bytes);
        if (valid) Assert.True(Read()); else Assert.ThrowsAny<Exception>(() => Read());
    }
}
