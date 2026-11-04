using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiemensMCPServer.Mcp
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class EngineeringDeletionTarget
    {
        [JsonRequired] public string Path { get; set; } = "";
        [JsonRequired] public string NativeType { get; set; } = "";
        [JsonRequired] public string ExpectedFingerprint { get; set; } = "";
        public int? ScreenNumber { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class EngineeringDeletionManifest
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public string ProjectPath { get; set; } = "";
        [JsonRequired] public string HmiId { get; set; } = "";
        [JsonRequired] public EngineeringDeletionTarget[] Objects { get; set; } = Array.Empty<EngineeringDeletionTarget>();
        internal static EngineeringDeletionManifest Read(string file)
        {
            if (!System.IO.Path.IsPathRooted(file) || new FileInfo(file).Length > 4 * 1024 * 1024 || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Supply an exact bounded deletion manifest file.");
            var value = JsonSerializer.Deserialize<EngineeringDeletionManifest>(File.ReadAllBytes(file), JsonDefaults.Options) ?? throw new ArgumentException("Missing deletion manifest.");
            value.Validate(); return value;
        }
        internal void Validate()
        {
            if (Format != "siemens-hmi-deletions-v1" || !System.IO.Path.IsPathRooted(ProjectPath) || string.IsNullOrWhiteSpace(HmiId) || Objects == null || Objects.Length < 1 || Objects.Length > 100) throw new ArgumentException("An explicit project, HMI and 1..100 deletion targets are required.");
            foreach (var target in Objects) {
                if (target == null || string.IsNullOrEmpty(target.Path) || target.Path.Length > 4096 || target.ExpectedFingerprint == null || target.ExpectedFingerprint.Length != 64 || target.ExpectedFingerprint.Any(c => !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f'))
                    || target.NativeType == null || !(target.NativeType.StartsWith("Siemens.Engineering.Hmi.", StringComparison.Ordinal) || target.NativeType.StartsWith("Siemens.Engineering.HmiUnified.", StringComparison.Ordinal))) throw new ArgumentException("Each deletion needs its exact HMI object path, native type and read fingerprint.");
                string decoded = Uri.UnescapeDataString(target.Path);
                if (decoded.IndexOfAny(new[] { '*', '?', '\\' }) >= 0 || target.Path.Split('/').Any(p => p.Length == 0 || p == "." || p == "..") || !target.Path.Split('/').Last().StartsWith("n:", StringComparison.Ordinal)
                    || target.NativeType.IndexOf("PermanentArea", StringComparison.OrdinalIgnoreCase) >= 0 || target.NativeType.IndexOf("ScreenOverview", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new ArgumentException("Deletion cannot select roots, singletons, permanent areas, wildcards or ambiguous paths.");
                if (target.NativeType == "Siemens.Engineering.Hmi.Screen.Screen" && (!target.ScreenNumber.HasValue || target.ScreenNumber < 0)) throw new ArgumentException("A classic screen deletion requires its exact screen number.");
            }
            if (Objects.Select(t => t.Path).Distinct(StringComparer.Ordinal).Count() != Objects.Length || Objects.Any(a => Objects.Any(b => !ReferenceEquals(a, b) && a.Path.StartsWith(b.Path + "/", StringComparison.Ordinal)))) throw new ArgumentException("Duplicate and overlapping parent/child deletions are not allowed.");
        }
        internal static void Match(EngineeringDeletionTarget target, EngineeringSnapshot actual)
        {
            if (!actual.CanDelete || actual.Errors.Length != 0 || actual.Path != target.Path || actual.NativeType != target.NativeType || actual.Fingerprint != target.ExpectedFingerprint) throw new InvalidOperationException("Deletion target is stale, unsupported or not an exact native match: " + target.Path);
            if (target.ScreenNumber.HasValue) {
                var number = actual.Attributes.SingleOrDefault(a => a.Name == "Number" || a.Name == "ScreenNumber");
                if (number == null || !int.TryParse(number.Value, out int observed) || observed != target.ScreenNumber.Value) throw new InvalidOperationException("Deletion screen number changed: " + target.Path);
            }
        }
    }
    internal sealed class EngineeringDeletionState
    {
        public EngineeringDeletionTarget Target { get; set; } = null!;
        public EngineeringSnapshot Before { get; set; } = null!;
        public string BaselineHash { get; set; } = "";
    }
}
