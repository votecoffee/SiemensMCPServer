using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.NativeLauncher
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class SelectorV2
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public int Abi { get; set; }
        [JsonRequired] public string SnapshotSha256 { get; set; } = "";
        [JsonRequired] public string LauncherSha256 { get; set; } = "";
        [JsonRequired] public string ContractSha256 { get; set; } = "";
        [JsonRequired] public string ClockContract { get; set; } = "";
        internal void Validate() {
            if (Format != "siemens-bootstrap-v2-selector-v1" || Abi != 2 || !Selection.Digest(SnapshotSha256) || !Selection.Digest(LauncherSha256) || !Selection.Digest(ContractSha256) || ClockContract != BootstrapWireV2.ClockContract) throw new InvalidDataException("Invalid pinned V2 selector.");
        }
    }
    // Only the selector differs. Reuse the frozen v1 strict decoding/path
    // helpers and snapshot model. State, snapshots and ledger stay in Root.
    internal sealed class SelectionV2 : IDisposable
    {
        internal readonly string Root, SnapshotHash, SelectorHash, Runtime;
        internal readonly Snapshot Data;
        internal readonly SelectorV2 Selector;
        private readonly List<IDisposable> leases = new List<IDisposable>();
        internal SelectionV2(string root) {
            Root = Path.GetFullPath(root); Selection.NoLinks(Root);
            try {
                byte[] selectorRaw = Selection.Read(Selection.Safe(Root, BootstrapWireV2.SelectorRelative), 4096);
                SelectorHash = Selection.Hash(selectorRaw); Selector = Selection.Decode<SelectorV2>(selectorRaw); Selector.Validate();
                PinAsset(BootstrapWireV2.LauncherName, Selector.LauncherSha256);
                PinAsset(BootstrapWireV2.ContractName, Selector.ContractSha256);
                SnapshotHash = Selector.SnapshotSha256;
                byte[] raw = Selection.Read(Selection.Safe(Root, "launcher/snapshots/" + SnapshotHash + ".json"), 262144);
                if (Selection.Hash(raw) != SnapshotHash) throw new InvalidDataException("V2 snapshot hash differs.");
                Data = Selection.Decode<Snapshot>(raw);
                if (Data.SchemaVersion != 1 || Data.Profile != "direct-native" || !Selection.Digest(Data.PackageSha256) || Data.Version.Length < 1 || Data.Version.Length > 64 ||
                    Data.Runtime != "r/" + Data.PackageSha256.Substring(0, 16) || !new[] { "V15.1", "V16", "V17", "V18", "V19", "V20", "V21" }.Contains(Data.TiaVersion) ||
                    Data.Files == null || Data.Files.Length < 4 || Data.Files.Length > 250) throw new InvalidDataException("Unsupported V2 native selection.");
                Runtime = Selection.Safe(Root, Data.Runtime);
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
                foreach (var file in Data.Files) {
                    if (file.Bytes < 0 || file.Bytes > 67108864 || (total += file.Bytes) > 134217728 || !Selection.Digest(file.Sha256) || !names.Add(file.Path)) throw new InvalidDataException("Invalid V2 runtime inventory.");
                    var stream = new FileStream(Selection.Safe(Runtime, file.Path), FileMode.Open, FileAccess.Read, FileShare.Read); leases.Add(stream);
                    using var sha = SHA256.Create();
                    if (stream.Length != file.Bytes || BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != file.Sha256) throw new InvalidDataException("V2 payload hash differs.");
                }
                int count = 0;
                void CheckDirectory(string directory) {
                    foreach (string path in Directory.EnumerateFileSystemEntries(directory)) {
                        Selection.NoLinks(path); if (Directory.Exists(path)) CheckDirectory(path);
                        else if (++count > 250 || !names.Contains(path.Substring(Runtime.Length + 1).Replace('\\', '/'))) throw new InvalidDataException("V2 runtime inventory differs.");
                    }
                }
                CheckDirectory(Runtime);
                if (count != names.Count || !names.Contains("SiemensMCPServer.Mcp.exe") || !names.Contains("SiemensMCPServer.Mcp.exe.config") || !names.Contains("bootstrap-v2.json")) throw new InvalidDataException("V2 entry/config/marker missing.");
                var contract = Data.Files.SingleOrDefault(f => f.Path == BootstrapWireV2.ContractName);
                if (contract == null || contract.Sha256 != Selector.ContractSha256) throw new InvalidDataException("V2 contract differs between selector and runtime.");
            } catch { Dispose(); throw; }
        }
        private void PinAsset(string name, string digest) {
            string path = Selection.Safe(Root, name); var file = new NativeIndexWindows.FileLease(path, true); leases.Add(file); file.Read(4 * 1024 * 1024, out var pin);
            if (pin.Sha256 != digest || !file.PhysicalPath().Equals(path, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("V2 approved identity differs from selector.");
        }
        public void Dispose() { for (int i = leases.Count - 1; i >= 0; i--) leases[i].Dispose(); leases.Clear(); }
    }
}
