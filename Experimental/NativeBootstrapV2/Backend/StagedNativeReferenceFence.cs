using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SiemensMCPServer.Mcp
{
    // Execution roots share a read lease. Maintenance requires an exclusive lease.
    // The epoch changes before a writer can dispatch, not after its first artifact.
    internal sealed class NativeReferenceFence
    {
        internal readonly string Root;
        internal static NativeReferenceFence? Current { get; private set; }
        private IndexOwner? owner;
        private Action? beforeExecution;
        private int reserve;
        private bool registered;
        private bool deferRegistration;
        private readonly object registration = new object();
        internal int Reserve => reserve;
        internal NativeReferenceFence(string root) { Root = Path.GetFullPath(root).TrimEnd('\\', '/'); NativeIndexWindows.Ordinary(Root); }
        private string LockPath => Path.Combine(Root, "state", "index-reference.lock");
        private string EpochPath => Path.Combine(Root, "state", "index-reference.epoch");
        internal static void Configure(int reserve, Action? beforeExecution = null) {
            var own = IndexOwner.Current();
            string image = Path.GetFileName(own.Image);
            bool v2 = string.Equals(image, SiemensMCPServer.Experimental.NativeBootstrapV2.BootstrapWireV2.LauncherName, StringComparison.OrdinalIgnoreCase);
            if (!v2 && !string.Equals(image, "SiemensMCPServer.NativeLauncher.exe", StringComparison.OrdinalIgnoreCase)) return;
            var fence = new NativeReferenceFence(Path.GetDirectoryName(own.Image)!);
            fence.owner = own; fence.reserve = reserve; fence.beforeExecution = beforeExecution; fence.deferRegistration = v2; Current = fence;
            if (v2) return;
            try { fence.Register(); }
            catch (IOException) { /* metadata stays available; execution must register before dispatch */ }
            catch (UnauthorizedAccessException) { /* retain evidence and refuse execution */ }
        }
        internal void Register(bool forExecution = false) {
            // Discovery and scheduled maintenance do not make V2 an execution writer.
            if (deferRegistration && !forExecution) return;
            lock (registration) {
                if (owner == null || registered) return;
                using (WriterCore()) {
                    string directory = Path.Combine(Root, "state", "index-participants"); Directory.CreateDirectory(directory);
                    string path = Path.Combine(directory, owner.Pid + "-" + owner.CreationFileTime + ".json");
                    NativeIndexWindows.Ordinary(path);
                    NativeIndexMaintenance.WriteNew(path, new { format = "siemens-index-participant-v1", owner, contract = "execution-reference-fence-v1", reserve });
                    registered = true;
                }
            }
        }
        internal IDisposable Exclusive() {
            using (EnterMutex()) {
                Directory.CreateDirectory(Path.Combine(Root, "state")); NativeIndexWindows.Ordinary(LockPath);
                return new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
        }
        internal IDisposable Writer() {
            Register(forExecution: true);
            var lease = WriterCore();
            try { beforeExecution?.Invoke(); return lease; }
            catch { lease.Dispose(); throw; }
        }
        private IDisposable WriterCore() {
            using (EnterMutex()) {
                Directory.CreateDirectory(Path.Combine(Root, "state"));
                NativeIndexWindows.Ordinary(LockPath);
                if (!File.Exists(LockPath)) { using var create = new FileStream(LockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                var lease = new FileStream(LockPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                try { Advance(); return lease; } catch { lease.Dispose(); throw; }
            }
        }
        private IDisposable EnterMutex() {
            var mutex = new Mutex(false, "Local\\SiemensIndexReference-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())));
            bool acquired; try { acquired = mutex.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) { mutex.Dispose(); throw new IOException("Index reference fence is busy; no work dispatched."); }
            return new MutexLease(mutex);
        }
        internal long Epoch() {
            NativeIndexWindows.Ordinary(EpochPath);
            if (!File.Exists(EpochPath)) return 0;
            using var stream = new FileStream(EpochPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != 8) throw new IOException("Invalid reference epoch; preserve index.");
            byte[] raw = new byte[8]; if (stream.Read(raw, 0, 8) != 8) throw new EndOfStreamException();
            long value = BitConverter.ToInt64(raw, 0); if (value < 0) throw new IOException("Invalid reference epoch."); return value;
        }
        private void Advance() {
            long next = checked(Epoch() + 1); NativeIndexWindows.Ordinary(EpochPath);
            using var stream = new FileStream(EpochPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            byte[] raw = BitConverter.GetBytes(next); stream.Write(raw, 0, raw.Length); stream.SetLength(8); stream.Flush(true);
        }
        internal sealed class MutexLease : IDisposable {
            private readonly Mutex mutex;
            internal MutexLease(Mutex mutex) { this.mutex = mutex; }
            public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
        }
    }
}
