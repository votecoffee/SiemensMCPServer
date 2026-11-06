using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiemensMCPServer.Middleware
{
    internal sealed class NativeRequest
    {
        [JsonRequired] public string Version { get; set; } = "";
        public int? ProcessId { get; set; }
        public string? ExpectedProjectPath { get; set; }
        [JsonRequired] public NativeStep[] Steps { get; set; } = Array.Empty<NativeStep>();
    }

    internal sealed class NativeStep
    {
        [JsonRequired] public string Id { get; set; } = "";
        [JsonRequired] public string Operation { get; set; } = "";
        [JsonRequired] public JsonElement Arguments { get; set; }
        public string? PreviewStep { get; set; }
    }
}
