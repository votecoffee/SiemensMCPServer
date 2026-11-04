using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher
{
    internal sealed class PackageV2 : IDisposable
    {
        private readonly NativeIndexWindows.FileLease original;
        private readonly MemoryStream memory;
        private readonly ZipArchive zip;
        private readonly Dictionary<string, ZipArchiveEntry> entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        internal readonly string Sha256, Version, TiaVersion;
        internal readonly Payload[] Runtime, Assets;
        internal PackageV2(string path, string expected) {
            original = new NativeIndexWindows.FileLease(path, true);
            try {
                byte[] raw = original.Read(64 * 1024 * 1024, out var pin); Sha256 = pin.Sha256;
                if (!Selection.Digest(expected) || Sha256 != expected) throw new InvalidDataException("Exact reviewed package hash differs.");
                memory = new MemoryStream(raw, false); zip = new ZipArchive(memory, ZipArchiveMode.Read);
                if (zip.Entries.Count < 20 || zip.Entries.Count > 200) throw new InvalidDataException("Invalid package entry bound.");
                foreach (var entry in zip.Entries) {
                    Selection.Safe(Path.GetTempPath(), entry.FullName);
                    if (entry.Name.Length == 0 || (entry.ExternalAttributes & 1024) != 0 || ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 || entries.ContainsKey(entry.FullName)) throw new InvalidDataException("Linked, duplicate or directory package member.");
                    entries.Add(entry.FullName, entry);
                }
                var manifest = Selection.Decode<JsonElement>(Read("manifest.json", 1024 * 1024));
                if (manifest.GetProperty("format").GetString() != "siemens-bootstrap-v2-review-package-v1" || !manifest.GetProperty("selfExcluded").GetBoolean() || manifest.GetProperty("installerIncluded").GetBoolean() || manifest.GetProperty("codexRouteIncluded").GetBoolean()) throw new InvalidDataException("Unsupported review-only package.");
                var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
                foreach (var item in manifest.GetProperty("files").EnumerateArray()) {
                    string name = item.GetProperty("path").GetString()!; long bytes = item.GetProperty("bytes").GetInt64(); string hash = item.GetProperty("sha256").GetString()!;
                    if (!known.Add(name) || bytes < 0 || bytes > 64 * 1024 * 1024 || (total += bytes) > 256 * 1024 * 1024 || !Selection.Digest(hash)) throw new InvalidDataException("Invalid package inventory.");
                    byte[] body = Read(name, 64 * 1024 * 1024); if (body.Length != bytes || Selection.Hash(body) != hash) throw new InvalidDataException("Package member changed.");
                }
                if (known.Count + 1 != entries.Count || known.Contains("manifest.json")) throw new InvalidDataException("Unlisted package input.");
                var info = Selection.Decode<JsonElement>(Read("build-info.json", 1024 * 1024));
                if (info.GetProperty("profile").GetString() != "bootstrap-v2-review-only" || !info.GetProperty("sourceClean").GetBoolean()) throw new InvalidDataException("Clean V2 package required.");
                Version = info.GetProperty("version").GetString()!; TiaVersion = info.GetProperty("tiaPortalApi").GetString()!;
                if (Version.Length < 1 || Version.Length > 64 || !new[] { "V15.1", "V16", "V17", "V18", "V19", "V20", "V21" }.Contains(TiaVersion)) throw new InvalidDataException("Invalid package version/API.");
                Runtime = Selection.Decode<Payload[]>(Read("runtime-inventory.json", 262144)); Assets = Selection.Decode<Payload[]>(Read("launcher-v2-inventory.json", 262144));
                CheckSet("server/", Runtime, 250, 128 * 1024 * 1024); CheckSet("launcher-v2-assets/", Assets, 12, 16 * 1024 * 1024);
                var marker = Selection.Decode<BootstrapMarkerV2>(Read("server/bootstrap-v2.json", 4096));
                if (marker.Format != "siemens-bootstrap-v2" || marker.Abi != 2 || marker.Launcher != BootstrapWireV2.LauncherName || marker.BackendType != BootstrapWireV2.BackendType || marker.ClockContract != BootstrapWireV2.ClockContract || marker.SelectorRelative != BootstrapWireV2.SelectorRelative || !Selection.Digest(marker.ContractSha256)) throw new InvalidDataException("Pinned V2 marker differs.");
                if (Assets.Single(a => a.Path == BootstrapWireV2.ContractName).Sha256 != marker.ContractSha256 || Runtime.Single(a => a.Path == BootstrapWireV2.ContractName).Sha256 != marker.ContractSha256) throw new InvalidDataException("Launcher/runtime ABI contract differs.");
                if (!Assets.Select(a => a.Path).OrderBy(p => p).SequenceEqual(TransitionV2.SharedNames.Concat(TransitionV2.NewNames).OrderBy(p => p))) throw new InvalidDataException("Only the three V2 assets and nine shared dependencies are supported.");
                if (!Runtime.Any(f => f.Path == "SiemensMCPServer.Mcp.exe") || !Runtime.Any(f => f.Path == "SiemensMCPServer.Mcp.exe.config")) throw new InvalidDataException("Full MCP entry/config missing.");
            } catch { Dispose(); throw; }
        }
        private void CheckSet(string prefix, Payload[] rows, int maximum, long byteLimit) {
            if (rows == null || rows.Length < 4 || rows.Length > maximum) throw new InvalidDataException("Invalid payload count.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
            foreach (var row in rows) {
                Selection.Safe(Path.GetTempPath(), row.Path);
                if (!names.Add(row.Path) || row.Bytes < 0 || (total += row.Bytes) > byteLimit || !Selection.Digest(row.Sha256)) throw new InvalidDataException("Invalid payload inventory.");
                byte[] raw = Read(prefix + row.Path, 64 * 1024 * 1024); if (raw.Length != row.Bytes || Selection.Hash(raw) != row.Sha256) throw new InvalidDataException("Payload inventory differs.");
                if (Path.GetFileName(row.Path).StartsWith("Siemens.Engineering", StringComparison.OrdinalIgnoreCase) || row.Path.EndsWith(".whl", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Vendor/framework redistribution refused.");
            }
            if (!entries.Keys.Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p.Substring(prefix.Length)).OrderBy(p => p).SequenceEqual(names.OrderBy(p => p))) throw new InvalidDataException("Unlisted payload member.");
        }
        internal byte[] Read(string name, int maximum) {
            if (!entries.TryGetValue(name, out var entry) || entry.FullName != name || entry.Length < 0 || entry.Length > maximum) throw new InvalidDataException("Missing or oversized exact package member.");
            using var input = entry.Open(); using var output = new MemoryStream(); byte[] buffer = new byte[8192]; int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) != 0) { if (output.Length + count > maximum) throw new InvalidDataException("Decoded package member exceeds bound."); output.Write(buffer, 0, count); }
            if (output.Length != entry.Length) throw new InvalidDataException("Truncated package member."); return output.ToArray();
        }
        public void Dispose() { zip?.Dispose(); memory?.Dispose(); original?.Dispose(); }
    }
}
