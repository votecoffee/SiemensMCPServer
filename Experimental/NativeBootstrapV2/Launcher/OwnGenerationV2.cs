using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.NativeLauncher
{
    // New adapter, never the v1 Generation.Dispose path. Dispose alone retains
    // the active record. All methods are local to the launcher-owned bridge.
    internal sealed class OwnGenerationV2 : IOwnClaimTicketV2
    {
        private readonly string root, path, snapshot, version;
        private readonly NativeIndexWindows.Snapshot preimage;
        private int? managedReturn;
        private bool consumed;
        public OriginalActorV2 Root { get; }
        public string Generation { get; }
        private OwnGenerationV2(string root, OriginalActorV2 owner, string snapshot, string version) {
            this.root = root; Root = owner; this.snapshot = snapshot; this.version = version; Generation = Guid.NewGuid().ToString("N");
            path = Selection.Safe(root, "state/active/" + Generation + ".json");
            WriteNew(path, new { schemaVersion = 1, generation = Generation, owner = Actor(), snapshotSha256 = snapshot, version, state = "active", exitCode = (int?)null,
                nativeOutcome = "UNKNOWN; managed return and private drain are separate from OS/native outcome." });
            using var file = new NativeIndexWindows.FileLease(path, true); file.Read(32768, out preimage);
        }
        internal static OwnGenerationV2? TryAcquire(string physicalRoot, OriginalActorV2 owner, string snapshot, string version) {
            if (owner == null || !BootstrapWireV2.Hex(snapshot, 64) || string.IsNullOrEmpty(version) || version.Length > 64) throw new ArgumentException("Original selection required.");
            string root = Path.GetFullPath(physicalRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar; Selection.NoLinks(root);
            string active = Selection.Safe(root, "state/active"); Directory.CreateDirectory(active);
            // Exact v1 trailing-separator namespace. Maintenance already locks
            // both historical aliases; this adapter does not create a new ledger.
            using var mutex = new Mutex(false, "Local\\SiemensNativeLauncherLedger-" + Selection.Hash(Encoding.UTF8.GetBytes(root.ToUpperInvariant())));
            bool entered; try { entered = mutex.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { entered = true; }
            if (!entered) throw new IOException("Native generation ledger is busy.");
            try {
                string[] names = Directory.EnumerateFiles(active, "*.json").Take(129).ToArray();
                if (names.Length > 128 || names.Any(p => !BootstrapWireV2.Hex(Path.GetFileNameWithoutExtension(p), 32))) throw new InvalidDataException("Invalid retained index; no claim created.");
                if (names.Length == 128) return null;
                return new OwnGenerationV2(root, owner, snapshot, version);
            } finally { mutex.ReleaseMutex(); }
        }
        private object Actor() => new { pid = Root.Pid, creationFileTime = Root.CreationFileTime, image = Root.Image };
        private static void WriteNew(string path, object record) {
            Selection.NoLinks(path); byte[] raw = JsonSerializer.SerializeToUtf8Bytes(record, Selection.Json);
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read); file.Write(raw, 0, raw.Length); file.Flush(true);
        }
        public void RecordManagedReturn(int code) {
            if (consumed || managedReturn.HasValue) throw new InvalidOperationException("Own claim return already consumed."); managedReturn = code;
        }
        public void FinalizeOwnClaimAfterConfirmedDrain() {
            if (consumed || !managedReturn.HasValue) throw new InvalidOperationException("Own claim cannot be retired.");
            consumed = true; // A partial intent/move is never replayed, including after an exception.
            using var file = new NativeIndexWindows.FileLease(path, true); file.Read(32768, out var current);
            if (!current.Same(preimage)) throw new IOException("Own claim changed; preserve evidence.");
            string receipt = Selection.Safe(root, "state/receipts/" + Generation); Directory.CreateDirectory(receipt);
            WriteNew(Path.Combine(receipt, "return-intent-v2.json"), new { format = "siemens-bootstrap-own-return-v2", generation = Generation, owner = Actor(), snapshotSha256 = snapshot, version,
                managedReturnCode = managedReturn.Value, observedTerminal = "UNKNOWN", nativeOutcome = "UNKNOWN", nativeUncertaintyCleared = false, privateDrain = "confirmed-by-selected-backend" });
            // Preserve original bytes/file identity; no timestamp restoration.
            string destination = Path.Combine(receipt, "claim.json"); File.Move(path, destination);
            if (!file.PhysicalPath().Equals(destination, StringComparison.OrdinalIgnoreCase)) throw new IOException("Original claim handle did not reach its receipt; preserve partial intent.");
            using var moved = new NativeIndexWindows.FileLease(destination, true); moved.Read(32768, out var after);
            if (after.Volume != preimage.Volume || after.FileId != preimage.FileId || after.Bytes != preimage.Bytes || after.Sha256 != preimage.Sha256 || after.OwnerGroupDacl != preimage.OwnerGroupDacl || after.Attributes != preimage.Attributes) throw new IOException("Own receipt identity/content changed; no replay.");
        }
        public void RetainUnknown() { consumed = true; }
        public void Dispose() { } // No archive on an exception or uncertain private drain.
    }
}
