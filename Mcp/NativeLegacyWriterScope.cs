using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
#if NETFRAMEWORK
using System.Management;
#endif

namespace SiemensMCPServer.Mcp
{
    internal sealed class LegacyWriterObservation
    {
        internal bool Complete;
        internal bool Present;
        internal long CreationLowerBound;
        internal int PrecisionTicks;
        internal int Session;
        internal string Sid = "";
    }
    internal static class NativeLegacyWriterScope
    {
        private static readonly SemaphoreSlim query = new SemaphoreSlim(1, 1);
        internal const string SourceCommit = "a78b8e394b80544e3da9e732c526018585f38159";
        internal const string Version = "26.1024.105326";
        internal const string BackendSha256 = "04db2f8a7910c2f30c47b9c3084c2283f80a0194c9d135e4665a955026ae8169";
        internal const string SnapshotSha256 = "b0a269d293246cb1565918ddbb0b36300d57087eb27ae68222a0e7095832a1b4";
        internal const string CfSourceCommit = "163dee0d80c61c8497794927c673a8ad9d726e1b";
        internal const string CfVersion = "26.1026.092143";
        internal const string CfSnapshotSha256 = "9b11f3bde4fc0967505dbcf1fae2c6fb42588570e9c06251fdaed109f2897636";
        internal const string CfBackendSha256 = "4bf26aec92c7a0f188fc8d190e060efa7ad2f37c2ec82ed7f731e5ccb9ae7f09";
        // This exact successor still uses NativeDirect-v1 SID-scoped slots
        // (at most sixteen), plus reference registration before any dispatch.
        // Missing registration cannot bypass either retained writer exclusion.
        internal const string StdioSourceCommit = "a704ae2f675796913d127746cec956469c6b69b0";
        internal const string StdioVersion = "26.1104.010313";
        internal const string StdioSnapshotSha256 = "8d3cbd69ea1f51f02c121746d1ec891f527ef85fceb7c5f68eb2c08b57b2141a";
        internal const string StdioBackendSha256 = "bd329497768c0914ef99e60166b144d5b5342b5eb0786d51a2acfe9ec9f372c5";
        // Measured complete local queries took 739-741ms; the previous 500ms
        // caller fence discarded valid answers. Keep this bounded independently
        // of the unchanged 10s scan/20s MCP startup limits, with one query in flight.
        internal const int QueryWaitMilliseconds = 1000;
        internal static string BackendFor(string version, string snapshot) {
            if (version == Version && snapshot == SnapshotSha256) return BackendSha256;
            if (version == CfVersion && snapshot == CfSnapshotSha256) return CfBackendSha256;
            if (version == StdioVersion && snapshot == StdioSnapshotSha256) return StdioBackendSha256;
            throw new IOException("Unreviewed admission contract version/snapshot.");
        }
        // This is writer eligibility, never an original exit/engineering attestation.
        internal static bool Covered(IndexOwner owner, LegacyWriterObservation observed, int ownSession, string ownSid) {
            if (!observed.Complete || !long.TryParse(owner.CreationFileTime, out long original) || original <= 0) return false;
            if (!observed.Present) return true; // complete process-provider query: original cannot dispatch now
            if (observed.CreationLowerBound <= 0 || (observed.PrecisionTicks != 1 && observed.PrecisionTicks != 10)) return false;
            if (original < observed.CreationLowerBound || original > observed.CreationLowerBound + observed.PrecisionTicks - 1) return true;
            return observed.Session == ownSession && observed.Sid == ownSid; // sixteen retained mutexes exclude this precise scope
        }
        internal static LegacyWriterObservation Observe(IndexOwner owner) {
            var direct = NativeIndexWindows.QueryScope(owner);
            if (direct != null) return direct;
            // A provider/COM connection can exceed its enumeration timeout. Keep
            // at most one read-only query in flight; a timeout never starts more.
            if (!query.Wait(0)) return new LegacyWriterObservation();
            var task = Task.Run(() => { try { return Query(owner); } catch { return new LegacyWriterObservation(); } finally { query.Release(); } });
            return task.Wait(QueryWaitMilliseconds) ? task.GetAwaiter().GetResult() : new LegacyWriterObservation();
        }
        private static LegacyWriterObservation Query(IndexOwner owner) {
#if NETFRAMEWORK
            // Query runs outside the short ledger commit. No process creation,
            // executable execution, UI, TIA API or process-control rights.
            var options = new EnumerationOptions { ReturnImmediately = false, Rewindable = false, Timeout = TimeSpan.FromMilliseconds(250) };
            using var search = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"), new ObjectQuery("SELECT ProcessId, CreationDate, SessionId FROM Win32_Process WHERE ProcessId = " + owner.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture)), options);
            using var results = search.Get();
            var rows = results.Cast<ManagementObject>().Take(2).ToArray();
            try {
                if (rows.Length == 0) return new LegacyWriterObservation { Complete = true, Present = false };
                if (rows.Length != 1 || Convert.ToInt32(rows[0]["ProcessId"]) != owner.Pid || rows[0]["CreationDate"] is not string created) return new LegacyWriterObservation();
                long lower = ManagementDateTimeConverter.ToDateTime(created).ToUniversalTime().ToFileTimeUtc();
                string sid = "";
                // Projected WMI rows are not method-bound. Same-identity SID
                // proof must come from the exact read-only process/token handle
                // above; unavailable token scope remains incomplete/blocked.
                return new LegacyWriterObservation { Complete = true, Present = true, CreationLowerBound = lower, PrecisionTicks = 10, Session = Convert.ToInt32(rows[0]["SessionId"]), Sid = sid };
            } finally { foreach (var row in rows) row.Dispose(); }
#else
            throw new PlatformNotSupportedException("Production scope queries require Windows .NET Framework; focused controls supply observations.");
#endif
        }
    }
    internal sealed class NativeLegacyCoverage : IDisposable
    {
        private readonly string root;
        private readonly int session;
        private readonly string sid;
        private readonly Dictionary<string, bool> observed = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly List<IDisposable> code = new List<IDisposable>();
        internal NativeLegacyCoverage(string root) {
            this.root = root;
            using var own = Process.GetCurrentProcess(); session = own.SessionId;
            using var identity = WindowsIdentity.GetCurrent();
            sid = identity.User?.Value ?? throw new IOException("Current admission user is unknown.");
        }
        internal static string Key(IndexOwner o) => o.Pid + ":" + o.CreationFileTime + ":" + (NativeIndexWindows.CanonicalImage(o.Image)?.ToUpperInvariant() ?? "invalid:" + o.Image);
        internal bool Covers(IndexClaim c) {
            string key = c.Generation + ":" + c.SnapshotSha256 + ":" + c.Version + ":" + Key(c.Owner);
            if (observed.TryGetValue(key, out bool known)) return known;
            bool covered = false;
            try {
                var lease = new NativeLegacyCodeLease(root, c); code.Add(lease);
                covered = NativeLegacyWriterScope.Covered(c.Owner, NativeLegacyWriterScope.Observe(c.Owner), session, sid);
            } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is System.ComponentModel.Win32Exception) { }
            observed[key] = covered; return covered;
        }
        public void Dispose() { for (int i = code.Count - 1; i >= 0; i--) code[i].Dispose(); code.Clear(); }
    }
    // Keep the audited old backend's actual bytes pinned for the whole scan/commit.
    // A display version alone never opts arbitrary code into legacy exclusion.
    internal sealed class NativeLegacyCodeLease : IDisposable
    {
        private readonly List<IDisposable> held = new List<IDisposable>();
        internal NativeLegacyCodeLease(string root, IndexClaim claim) {
            try {
                string expectedBackend = NativeLegacyWriterScope.BackendFor(claim.Version, claim.SnapshotSha256);
                if (!NativeIndexWindows.SameImage(claim.Owner.Image, Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"))) throw new IOException("Unreviewed legacy writer identity.");
                foreach (var asset in new[] {
                    new { name = "SiemensMCPServer.NativeLauncher.exe", hash = "a425ebb94daa3ec15a9ceb5b2ca12d9c21515839a74c357b342be44dcd31af2a" },
                    new { name = "SiemensMCPServer.NativeLauncher.exe.config", hash = "283e6f83ce4f4e55dd389f599bb235795b087dc71a28976ef9d7df4e8e26cdb2" }
                }) {
                    var loader = new NativeIndexWindows.FileLease(Path.Combine(root, asset.name), true); held.Add(loader); loader.Read(1048576, out var pin);
                    if (pin.Sha256 != asset.hash) throw new IOException("Unreviewed legacy loader/exception policy.");
                }
                string path = Path.Combine(root, "launcher", "snapshots", claim.SnapshotSha256 + ".json");
                var snapshot = new NativeIndexWindows.FileLease(path, true); held.Add(snapshot); byte[] raw = snapshot.Read(1048576, out var before);
                if (before.Sha256 != claim.SnapshotSha256) throw new IOException("Legacy source snapshot hash differs.");
                using var document = JsonDocument.Parse(raw); var data = document.RootElement;
                string relative = data.GetProperty("runtime").GetString()!;
                if (data.GetProperty("schemaVersion").GetInt32() != 1 || data.GetProperty("profile").GetString() != "direct-native" || data.GetProperty("version").GetString() != claim.Version || !System.Text.RegularExpressions.Regex.IsMatch(relative, "\\Ar/[0-9a-f]{16}\\z")) throw new IOException("Unknown legacy source snapshot.");
                var backend = data.GetProperty("files").EnumerateArray().Where(e => e.GetProperty("path").GetString() == "SiemensMCPServer.Mcp.exe").ToArray();
                if (backend.Length != 1 || backend[0].GetProperty("sha256").GetString() != expectedBackend) throw new IOException("Legacy admission contract does not cover this backend.");
                var executable = new NativeIndexWindows.FileLease(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar), "SiemensMCPServer.Mcp.exe"), true); held.Add(executable);
                executable.Read(4 * 1024 * 1024, out var image);
                if (image.Sha256 != expectedBackend || image.Bytes != backend[0].GetProperty("bytes").GetInt64()) throw new IOException("Legacy backend bytes differ from audited source.");
            } catch { Dispose(); throw; }
        }
        public void Dispose() { for (int i = held.Count - 1; i >= 0; i--) held[i].Dispose(); held.Clear(); }
    }
}
