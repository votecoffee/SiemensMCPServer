using System;
using System.IO;
using System.Text.Json;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexTraceTests
{
    [Fact]
    public void RefusalRecordsPhaseAndCategoryWithoutRetainingExceptionPayload()
    {
        object? evidence = null;
        var trace = new NativeIndexTrace("prepare", value => evidence = value);
        trace.Phase("enumerate");
        Assert.Null(evidence); // no reference-inventory mutation mid-attempt
        trace.Finish("refused", new IOException("Bounded index scan deadline exceeded; no commit."));
        using var record = JsonDocument.Parse(JsonSerializer.Serialize(evidence));
        Assert.True(NativeIndexTrace.Valid(record.RootElement));
        Assert.Equal("enumerate", record.RootElement.GetProperty("phase").GetString());
        Assert.Equal("scan-deadline", record.RootElement.GetProperty("error").GetString());
        Assert.Equal(unchecked((int)0x80131620), record.RootElement.GetProperty("hresult").GetInt32());
        object? secret = null;
        var second = new NativeIndexTrace("automatic", value => secret = value);
        second.Finish("refused", new IOException("private native project and customer arguments"));
        Assert.DoesNotContain("customer", JsonSerializer.Serialize(secret));
        Assert.Throws<ArgumentException>(() => trace.Phase("native-project-payload"));
    }

    [Theory]
    [InlineData("{\"mode\":\"prepare\",\"phase\":\"claims\",\"outcome\":\"refused\",\"error\":\"io\",\"hresult\":null,\"elapsedMilliseconds\":1,\"phases\":{\"claims\":0},\"nativePayload\":\"reference\"}")]
    [InlineData("{\"mode\":\"prepare\",\"phase\":\"claims\",\"outcome\":\"refused\",\"error\":\"io\",\"hresult\":null,\"elapsedMilliseconds\":1,\"phases\":{\"claims\":0,\"claims\":0}}")]
    [InlineData("{\"mode\":\"prepare\",\"phase\":\"claims\",\"outcome\":\"refused\",\"error\":\"io\",\"hresult\":null,\"elapsedMilliseconds\":1,\"phases\":{\"nativePayload\":0}}")]
    public void UnknownOrDuplicateDetailsRemainUnclassified(string json)
    {
        using var record = JsonDocument.Parse(json);
        Assert.False(NativeIndexTrace.Valid(record.RootElement));
    }
}
