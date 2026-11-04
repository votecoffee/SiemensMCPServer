using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SiemensMCPServer.Mcp
{
    // Query-only process checks and same-file retention. Never manufactures an exit receipt.
    internal sealed class IndexOwner
    {
        public int Pid { get; set; }
        public string CreationFileTime { get; set; } = "";
        public string Image { get; set; } = "";
        internal static IndexOwner Current() {
            using var p = Process.GetCurrentProcess();
            return new IndexOwner { Pid = p.Id, CreationFileTime = p.StartTime.ToUniversalTime().ToFileTimeUtc().ToString(System.Globalization.CultureInfo.InvariantCulture), Image = p.MainModule!.FileName };
        }
    }
    internal static class NativeIndexWindows
    {
        [StructLayout(LayoutKind.Sequential)] private struct Basic { public long Created, Accessed, Written, Changed; public uint Attributes; }
        [StructLayout(LayoutKind.Sequential)] private struct Info {
            public uint Attributes; public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info info);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int kind, out Basic info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, ref Basic info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetFileTime(SafeFileHandle h, IntPtr created, ref long accessed, IntPtr written);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint size, uint flags);
        [DllImport("advapi32.dll")] private static extern uint GetSecurityInfo(SafeFileHandle h, int type, uint flags, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl, out IntPtr descriptor);
        [DllImport("advapi32.dll")] private static extern uint GetSecurityDescriptorLength(IntPtr descriptor);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder image, ref uint size);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr h, uint timeout);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ProcessIdToSessionId(uint pid, out uint session);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr buffer, uint length, out uint needed);
        // Windows image spelling is not an ownership discriminator. Preserve
        // PID/birth and original evidence; compare only fully rooted canonical
        // image paths with the Windows ordinal case-insensitive rule.
        internal static string? CanonicalImage(string image) {
            try {
                if (string.IsNullOrWhiteSpace(image)) return null;
                string root = Path.GetPathRoot(image);
                if (string.IsNullOrEmpty(root) || root.Length < 3) return null;
                return Path.GetFullPath(image);
            } catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return null; }
        }
        internal static bool SameImage(string left, string right) {
            string? a = CanonicalImage(left), b = CanonicalImage(right);
            return a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
        internal static LegacyWriterObservation? QueryScope(IndexOwner owner) {
            IntPtr process = OpenProcess(0x101000, false, (uint)owner.Pid);
            if (process == IntPtr.Zero) return null;
            try {
                if (!GetProcessTimes(process, out long created, out _, out _, out _)) return null;
                if (!long.TryParse(owner.CreationFileTime, out long expected)) return null;
                if (created != expected) return new LegacyWriterObservation { Complete = true, Present = true, CreationLowerBound = created, PrecisionTicks = 1 };
                var image = new StringBuilder(32768); uint size = (uint)image.Capacity;
                if (!QueryFullProcessImageName(process, 0, image, ref size) || !SameImage(image.ToString(), owner.Image) || !ProcessIdToSessionId((uint)owner.Pid, out uint session)) return null;
                if (!OpenProcessToken(process, 8, out var token)) return null; // TOKEN_QUERY only
                try {
                    GetTokenInformation(token, 1, IntPtr.Zero, 0, out uint needed);
                    if (needed < IntPtr.Size || needed > 65536) return null;
                    IntPtr buffer = Marshal.AllocHGlobal((int)needed);
                    try {
                        if (!GetTokenInformation(token, 1, buffer, needed, out _)) return null;
                        string sid = new System.Security.Principal.SecurityIdentifier(Marshal.ReadIntPtr(buffer)).Value;
                        return new LegacyWriterObservation { Complete = true, Present = true, CreationLowerBound = created, PrecisionTicks = 1, Session = (int)session, Sid = sid };
                    } finally { Marshal.FreeHGlobal(buffer); }
                } finally { CloseHandle(token); }
            } finally { CloseHandle(process); }
        }
        internal static string Hash(byte[] raw) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", "").ToLowerInvariant(); }
        internal const int InitialPhysicalPathCharacters = 512;
        internal const int MaximumPhysicalPathCharacters = 32768;
        internal static string PhysicalPath(SafeFileHandle handle) {
            // Every call still queries this original handle. Most paths fit in
            // 512 characters; an insufficient buffer falls back once to the
            // original maximum, preserving its flags, bound and failure rules.
            var value = new StringBuilder(InitialPhysicalPathCharacters);
            uint size = GetFinalPathNameByHandle(handle, value, (uint)value.Capacity, 0);
            if (size >= value.Capacity) {
                value = new StringBuilder(MaximumPhysicalPathCharacters);
                size = GetFinalPathNameByHandle(handle, value, (uint)value.Capacity, 0);
            }
            if (size == 0 || size >= value.Capacity) throw new Win32Exception();
            string path = value.ToString(); return path.StartsWith("\\\\?\\", StringComparison.Ordinal) ? path.Substring(4) : path;
        }
        internal static void Ordinary(string path) {
            for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
                if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked index path refused.");
        }
        internal static string OwnerState(IndexOwner owner) {
            if (owner.Pid < 1 || !long.TryParse(owner.CreationFileTime, out long expected) || expected <= 0 || CanonicalImage(owner.Image) == null) return "unknown";
            IntPtr h = OpenProcess(0x101000, false, (uint)owner.Pid);
            if (h == IntPtr.Zero) { int error = Marshal.GetLastWin32Error(); return error == 87 || error == 1168 ? "absent" : "unknown"; }
            try {
                if (!GetProcessTimes(h, out long created, out _, out _, out _)) return "unknown";
                if (created != expected) return "different";
                var image = new StringBuilder(32768); uint size = (uint)image.Capacity;
                if (!QueryFullProcessImageName(h, 0, image, ref size)) return "unknown";
                return SameImage(image.ToString(), owner.Image) && WaitForSingleObject(h, 0) == 258 ? "live" : "unknown";
            } finally { CloseHandle(h); }
        }
        internal sealed class Snapshot
        {
            public uint Volume { get; set; }
            public ulong FileId { get; set; }
            public long Bytes { get; set; }
            public string Sha256 { get; set; } = "";
            public long Created { get; set; }
            public long Accessed { get; set; }
            public long Written { get; set; }
            public long Changed { get; set; }
            public uint Attributes { get; set; }
            public string OwnerGroupDacl { get; set; } = "";
            internal bool Same(Snapshot b) => Volume == b.Volume && FileId == b.FileId && Bytes == b.Bytes && Sha256 == b.Sha256 && Created == b.Created && Accessed == b.Accessed && Written == b.Written && Changed == b.Changed && Attributes == b.Attributes && OwnerGroupDacl == b.OwnerGroupDacl;
        }
        internal sealed class FileLease : IDisposable
        {
            private readonly FileStream stream;
            internal FileLease(string path, bool denyWrites = false, DirectoryScope? directories = null) {
                if (directories == null) Ordinary(path); else directories.Parent(path);
                // WRITE_ATTRIBUTES permits the documented all-ones access-time suppression.
                // Open the leaf itself: a replacement reparse point must not be followed.
                var h = CreateFile(path, 0x80020100, denyWrites ? 5u : 7u, IntPtr.Zero, 3, 0x200080, IntPtr.Zero);
                if (h.IsInvalid) { h.Dispose(); throw new Win32Exception(); }
                try { directories?.Opened(path, h); } catch { h.Dispose(); throw; }
                long suppress = -1;
                if (!SetFileTime(h, IntPtr.Zero, ref suppress, IntPtr.Zero)) { h.Dispose(); throw new Win32Exception(); }
                stream = new FileStream(h, FileAccess.Read);
            }
            internal byte[] Read(int maximum, out Snapshot snapshot) {
                if (!GetFileInformationByHandle(stream.SafeFileHandle, out var info) || !GetFileInformationByHandleEx(stream.SafeFileHandle, 0, out var basic, (uint)Marshal.SizeOf<Basic>())) throw new Win32Exception();
                if (info.Links != 1 || (basic.Attributes & 0x400) != 0 || stream.Length > maximum) throw new IOException("Index input exceeds bound or is linked.");
                uint error = GetSecurityInfo(stream.SafeFileHandle, 1, 7, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var sd);
                if (error != 0) throw new Win32Exception((int)error);
                string acl;
                try { byte[] raw = new byte[GetSecurityDescriptorLength(sd)]; Marshal.Copy(sd, raw, 0, raw.Length); acl = Convert.ToBase64String(raw); } finally { LocalFree(sd); }
                stream.Position = 0; byte[] data = new byte[stream.Length]; int offset = 0;
                while (offset < data.Length) { int n = stream.Read(data, offset, data.Length - offset); if (n == 0) throw new EndOfStreamException(); offset += n; }
                snapshot = new Snapshot { Volume = info.Volume, FileId = ((ulong)info.IndexHigh << 32) | info.IndexLow, Bytes = data.Length, Sha256 = Hash(data), Created = basic.Created, Accessed = basic.Accessed, Written = basic.Written, Changed = basic.Changed, Attributes = basic.Attributes, OwnerGroupDacl = acl };
                return data;
            }
            internal Snapshot Move(string source, string destination, Snapshot expected) {
                Read(32768, out var before); if (!before.Same(expected)) throw new IOException("Claim preimage changed.");
                Ordinary(destination); if (File.Exists(destination)) throw new IOException("Retention destination exists; no overwrite or replay.");
                File.Move(source, destination); // same-volume rename retains file ID and security object, including unqueried SACL
                var basic = new Basic { Created = expected.Created, Accessed = expected.Accessed, Written = expected.Written, Changed = expected.Changed, Attributes = expected.Attributes };
                if (!SetFileInformationByHandle(stream.SafeFileHandle, 0, ref basic, (uint)Marshal.SizeOf<Basic>())) throw new Win32Exception();
                Read(32768, out var after); if (!after.Same(expected)) throw new IOException("Moved claim verification failed; retain partial evidence.");
                return after;
            }
            internal string PhysicalPath() {
                return NativeIndexWindows.PhysicalPath(stream.SafeFileHandle);
            }
            public void Dispose() => stream.Dispose();
        }
        // A scan retains each original ancestor with no delete sharing. Recheck
        // those exact handles on every traversal and after opening each file;
        // directory writes remain shared so child atomic publication still works.
        // File contents retain their independent hashes, bounds and security checks.
        internal sealed class DirectoryScope : IDisposable
        {
            private readonly string root;
            private readonly System.Collections.Generic.Dictionary<string, SafeFileHandle[]> held = new System.Collections.Generic.Dictionary<string, SafeFileHandle[]>(StringComparer.OrdinalIgnoreCase);
            private readonly System.Collections.Generic.List<SafeFileHandle> order = new System.Collections.Generic.List<SafeFileHandle>();
            internal DirectoryScope(string root) {
                this.root = Path.GetFullPath(root).TrimEnd('\\', '/');
                try { Pin(this.root); } catch { Dispose(); throw; }
            }
            private string Contained(string path) {
                string full = Path.GetFullPath(path).TrimEnd('\\', '/');
                if (!full.Equals(root, StringComparison.OrdinalIgnoreCase) && !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Index path escapes retained directory scope.");
                return full;
            }
            private void Pin(string path) {
                // Preserve drive roots, whose trailing separator is significant.
                string full = Path.GetFullPath(path);
                // Cache only the original path-to-handle chain, never metadata
                // or an inspection result. Recheck EVERY retained ancestor in
                // the original root-to-leaf order on every traversal/open.
                if (held.TryGetValue(full, out var original)) { foreach (var ancestor in original) Inspect(ancestor); return; }
                string? parent = Path.GetDirectoryName(full);
                if (parent != null) Pin(parent);
                // A data-read handle participates in Windows sharing checks;
                // READ_ATTRIBUTES alone did not prevent directory rename in the
                // disposable control. Share writes for child atomic replacement.
                var handle = CreateFile(full, 0x80000000, 3, IntPtr.Zero, 3, 0x2200000, IntPtr.Zero);
                try {
                    if (handle.IsInvalid) throw new Win32Exception();
                    Inspect(handle);
                    SafeFileHandle[] ancestors = parent == null ? Array.Empty<SafeFileHandle>() : held[parent];
                    var chain = new SafeFileHandle[ancestors.Length + 1]; Array.Copy(ancestors, chain, ancestors.Length); chain[chain.Length - 1] = handle;
                    held.Add(full, chain); order.Add(handle);
                } catch { handle.Dispose(); throw; }
            }
            private static void Inspect(SafeFileHandle handle) {
                if (!GetFileInformationByHandle(handle, out var info)) throw new Win32Exception();
                if ((info.Attributes & 0x410) != 0x10) throw new IOException("Linked or non-directory index ancestor refused.");
            }
            internal void Opened(string path, SafeFileHandle handle) {
                Parent(path); // catches conversion between parent check and open
                string physical = NativeIndexWindows.PhysicalPath(handle);
                if (!string.Equals(physical, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) throw new IOException("Index file no longer belongs to its retained physical ancestors.");
            }
            internal void Directory(string path) => Pin(Contained(path));
            internal void Parent(string path) => Pin(Path.GetDirectoryName(Contained(path)) ?? throw new IOException("Index file has no parent."));
            internal FileAttributes Attributes(string path) {
                string full = Contained(path); Parent(full);
                FileAttributes attributes = File.GetAttributes(full);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked index path refused.");
                return attributes;
            }
            public void Dispose() { for (int i = order.Count - 1; i >= 0; i--) order[i].Dispose(); order.Clear(); held.Clear(); }
        }
    }
}
