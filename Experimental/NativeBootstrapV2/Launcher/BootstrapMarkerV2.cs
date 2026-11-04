using System.Text.Json.Serialization;

namespace SiemensMCPServer.NativeLauncher
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class BootstrapMarkerV2
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public int Abi { get; set; }
        [JsonRequired] public string Launcher { get; set; } = "";
        [JsonRequired] public string BackendType { get; set; } = "";
        [JsonRequired] public string ContractSha256 { get; set; } = "";
        [JsonRequired] public string ClockContract { get; set; } = "";
        [JsonRequired] public string SelectorRelative { get; set; } = "";
    }
}
