using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    // Observe only the inherited pipe's state during recovery. Never consume
    // bytes or install a second stdin reader beside the eventual SDK transport.
    internal sealed class BootstrapInputV2 : IDisposable
    {
        private readonly IntPtr input;
        private readonly Timer timer;
        private int ended;
        [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int id);
        [DllImport("kernel32.dll")] private static extern uint GetFileType(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool PeekNamedPipe(IntPtr handle, IntPtr buffer, uint size, IntPtr read, out uint available, IntPtr remaining);
        internal BootstrapInputV2() {
            input = GetStdHandle(-10);
            if (input == IntPtr.Zero || input == new IntPtr(-1) || GetFileType(input) != 3) throw new IOException("V2 requires its inherited stdio pipe.");
            timer = new Timer(Check, null, Timeout.Infinite, Timeout.Infinite);
            timer.Change(0, 50);
        }
        private void Check(object? ignored) {
            if (Volatile.Read(ref ended) != 0) return;
            if (PeekNamedPipe(input, IntPtr.Zero, 0, IntPtr.Zero, out _, IntPtr.Zero)) return;
            int error = Marshal.GetLastWin32Error();
            if (Interlocked.Exchange(ref ended, 1) != 0) return;
            if (error == 109 || error == 233) NativeHostLifetime.InputEnded();
            else { Console.Error.WriteLine("Bootstrap input observation is unverified: " + new Win32Exception(error).Message); NativeHostLifetime.BeginDrain("bootstrap-input-unverified"); }
        }
        public void Dispose() {
            using var drained = new ManualResetEvent(false);
            if (!timer.Dispose(drained) || !drained.WaitOne(1000)) throw new IOException("Bootstrap input observer drain unconfirmed.");
        }
    }
}
