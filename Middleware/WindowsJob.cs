using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SiemensMCPServer.Middleware;

// Assign the supervisor before it can create a child. No breakaway flag is set.
// Its retained Job handle closes at OS process teardown, even on a hard exit.
internal sealed class WindowsJob
{
    private readonly IntPtr handle;
    private WindowsJob(IntPtr handle) => this.handle = handle;

    [StructLayout(LayoutKind.Sequential)] private struct Limits
    {
        internal long ProcessTime, JobTime;
        internal uint Flags;
        internal UIntPtr MinWorkingSet, MaxWorkingSet;
        internal uint ProcessLimit;
        internal UIntPtr Affinity;
        internal uint Priority, Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters
    {
        internal ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes;
    }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimits
    {
        internal Limits Basic;
        internal IoCounters Io;
        internal UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Accounting
    {
        internal long UserTime, KernelTime, PeriodUserTime, PeriodKernelTime;
        internal uint PageFaults, TotalProcesses, ActiveProcesses, TerminatedProcesses;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr attributes, IntPtr name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr job, int kind, ref ExtendedLimits limits, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(IntPtr job, int kind, out Accounting accounting, uint size, IntPtr returnedSize);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    internal static WindowsJob Enter(uint processes, uint memoryMiB)
    {
        IntPtr job = CreateJobObject(IntPtr.Zero, IntPtr.Zero);
        if (job == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot create Windows Job.");
        var limits = new ExtendedLimits {
            Basic = new Limits { Flags = 0x2000 | 0x0200 | 0x0008, ProcessLimit = processes },
            JobMemory = (UIntPtr)(memoryMiB * 1024UL * 1024)
        };
        if (SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()) &&
            AssignProcessToJobObject(job, GetCurrentProcess())) return new WindowsJob(job);
        int error = Marshal.GetLastWin32Error();
        CloseHandle(job);
        throw new Win32Exception(error, "Cannot enter Windows Job. No operation was started.");
    }

    internal void VerifyNoChildren()
    {
        if (!QueryInformationJobObject(handle, 1, out var info, (uint)Marshal.SizeOf<Accounting>(), IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot verify Windows Job membership.");
        if (info.ActiveProcesses != 1) throw new InvalidOperationException("Windows Job still contains an owned child.");
    }
}
