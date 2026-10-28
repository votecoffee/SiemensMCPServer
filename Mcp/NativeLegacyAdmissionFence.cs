using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace SiemensMCPServer.Mcp
{
    // a78b8e3 retains one NativeDirect-v1 mutex for the entire host lifetime.
    // Never use a capacity probe as exclusion: retain every acquired handle.
    internal sealed class NativeLegacyAdmissionFence : IDisposable
    {
        private readonly List<Mutex> held = new List<Mutex>();
        [StructLayout(LayoutKind.Sequential)] private struct Basic { public int Count; public byte OwnedByCaller, Abandoned; }
        [DllImport("ntdll.dll")] private static extern int NtQueryMutant(IntPtr handle, int kind, out Basic info, int size, out int returned);
        internal static string[] Names() {
            using var identity = WindowsIdentity.GetCurrent();
            string sid = identity.User?.Value ?? throw new IOException("Legacy admission user is unavailable.");
            return Enumerable.Range(0, 16).Select(i => "Local\\SiemensMCPServer-NativeDirect-v1-" + sid + "-" + i).ToArray();
        }
        internal NativeLegacyAdmissionFence(string[] names) {
            if (names.Length != 16 || names.Distinct(StringComparer.Ordinal).Count() != 16) throw new ArgumentException("Exactly sixteen distinct legacy admission names are required.");
            try {
                foreach (string name in names) {
                    var candidate = new Mutex(false, name);
                    try {
                        if (NtQueryMutant(candidate.SafeWaitHandle.DangerousGetHandle(), 0, out var before, Marshal.SizeOf<Basic>(), out _) < 0 || before.OwnedByCaller != 0)
                            throw new IOException("Legacy exclusion cannot be proved, or caller already owns a legacy lease.");
                        bool acquired; try { acquired = candidate.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
                        if (!acquired) throw new IOException("An old admission lease is held; maintenance refused without waiting.");
                        held.Add(candidate);
                        if (NtQueryMutant(candidate.SafeWaitHandle.DangerousGetHandle(), 0, out var after, Marshal.SizeOf<Basic>(), out _) < 0 || after.OwnedByCaller == 0 || after.Count != 0)
                            throw new IOException("Legacy exclusion ownership is unverified; no commit.");
                    } catch { if (!held.Contains(candidate)) candidate.Dispose(); throw; }
                }
            } catch { Dispose(); throw; }
        }
        public void Dispose() { for (int i = held.Count - 1; i >= 0; i--) { held[i].ReleaseMutex(); held[i].Dispose(); } held.Clear(); }
    }
}
