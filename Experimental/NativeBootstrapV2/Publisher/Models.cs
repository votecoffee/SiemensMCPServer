using System;
using System.Text.Json.Serialization;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class FrozenAssetV2
    {
        [JsonRequired] public string Name { get; set; } = "";
        [JsonRequired] public NativeIndexWindows.Snapshot Metadata { get; set; } = new NativeIndexWindows.Snapshot();
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class TransitionPlanV2
    {
        [JsonRequired] public string Format { get; set; } = "siemens-bootstrap-v2-transition-plan-v1";
        [JsonRequired] public string Id { get; set; } = "";
        [JsonRequired] public string Root { get; set; } = "";
        [JsonRequired] public string Package { get; set; } = "";
        [JsonRequired] public string PackageSha256 { get; set; } = "";
        [JsonRequired] public string V1PointerSha256 { get; set; } = "";
        [JsonRequired] public string PolicySha256 { get; set; } = "";
        [JsonRequired] public string ExpectedV2Selector { get; set; } = "absent";
        [JsonRequired] public FrozenAssetV2[] FrozenV1Assets { get; set; } = Array.Empty<FrozenAssetV2>();
        [JsonRequired] public Snapshot Snapshot { get; set; } = new Snapshot();
        [JsonRequired] public SelectorV2 Selector { get; set; } = new SelectorV2();
        [JsonRequired] public string SelectorSha256 { get; set; } = "";
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class TransitionReviewV2
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public string Status { get; set; } = "";
        [JsonRequired] public string PlanSha256 { get; set; } = "";
        [JsonRequired] public string PackageSha256 { get; set; } = "";
        [JsonRequired] public string SelectorSha256 { get; set; } = "";
    }
}
