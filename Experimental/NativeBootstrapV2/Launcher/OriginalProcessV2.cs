using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SiemensMCPServer.Experimental.NativeBootstrapV2;

namespace SiemensMCPServer.NativeLauncher
{
    internal sealed class OriginalProcessV2 : IDisposable
    {
        private readonly SafeProcessHandle handle;
        internal OriginalActorV2 Actor { get; }
        [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder image, ref uint size);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(SafeProcessHandle process, uint timeout);
        internal OriginalProcessV2() {
            uint pid = GetCurrentProcessId(); handle = OpenProcess(0x101000, false, pid);
            if (handle.IsInvalid) { handle.Dispose(); throw new Win32Exception(); }
            try {
                var image = new StringBuilder(32768); uint size = (uint)image.Capacity;
                if (!GetProcessTimes(handle, out long creation, out _, out _, out _) || !QueryFullProcessImageName(handle, 0, image, ref size)) throw new Win32Exception();
                Actor = new OriginalActorV2(checked((int)pid), creation.ToString(System.Globalization.CultureInfo.InvariantCulture), image.ToString()); Check();
            } catch { handle.Dispose(); throw; }
        }
        internal void Check() {
            if (WaitForSingleObject(handle, 0) != 258 || GetCurrentProcessId() != Actor.Pid || !GetProcessTimes(handle, out long birth, out _, out _, out _) || birth.ToString(System.Globalization.CultureInfo.InvariantCulture) != Actor.CreationFileTime) throw new InvalidOperationException("Original process is unverified.");
        }
        public void Dispose() => handle.Dispose();
    }
}
