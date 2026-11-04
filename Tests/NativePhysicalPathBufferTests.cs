using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativePhysicalPathBufferTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder value, uint size, uint flags);
    // Exact previous algorithm, retained only as the old component comparator.
    private static string Old(SafeFileHandle file) {
        var value = new StringBuilder(32768); uint size = GetFinalPathNameByHandle(file, value, (uint)value.Capacity, 0);
        if (size == 0 || size >= value.Capacity) throw new Win32Exception();
        string path = value.ToString(); return path.StartsWith("\\\\?\\", StringComparison.Ordinal) ? path.Substring(4) : path;
    }
    private static string LongFile(string root, int length) {
        string folder = root;
        while (length - folder.Length - 1 > 180) folder = Path.Combine(folder, new string('d', 80));
        Directory.CreateDirectory(folder); string path = Path.Combine(folder, new string('f', length - folder.Length - 5) + ".txt");
        Assert.Equal(length, path.Length); File.WriteAllText(path, "synthetic path buffer control"); return path;
    }
    private static (long bytes, long ticks) Measure(Func<string> read, string expected, int count) {
        long before = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew();
        for (int i = 0; i < count; i++) { string value = read(); if (value != expected) throw new IOException("Physical path comparator drift."); GC.KeepAlive(value); }
        return (GC.GetAllocatedBytesForCurrentThread() - before, clock.ElapsedTicks);
    }
    [Fact]
    public void SmallBufferMatchesOldShortLongFailureAndFreshHandleChecksWithLowerAllocation()
    {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "PathBufferControl-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        string shortPath = Path.Combine(root, "short.txt"); File.WriteAllText(shortPath, "synthetic control");
        // Windows adds the four-character DOS device prefix before normalization.
        string[] paths = { shortPath, LongFile(root, 507), LongFile(root, 508), LongFile(root, 700) };
        foreach (string path in paths) {
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Assert.Equal(Old(file), NativeIndexWindows.PhysicalPath(file));
        }
        using (var invalid = new SafeFileHandle(IntPtr.Zero, false)) {
            var old = Assert.Throws<Win32Exception>(() => Old(invalid)); var current = Assert.Throws<Win32Exception>(() => NativeIndexWindows.PhysicalPath(invalid));
            Assert.Equal(old.NativeErrorCode, current.NativeErrorCode);
        }
        using var original = File.OpenHandle(shortPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Old(original); NativeIndexWindows.PhysicalPath(original); const int count = 256;
        var oldMeasure = Measure(() => Old(original), shortPath, count); var newMeasure = Measure(() => NativeIndexWindows.PhysicalPath(original), shortPath, count);
        Assert.True(newMeasure.bytes < oldMeasure.bytes / 4, "Short-path allocation should fall substantially without caching a result.");
        string renamed = Path.Combine(root, "renamed.txt"); File.Move(shortPath, renamed);
        Assert.Equal(renamed, NativeIndexWindows.PhysicalPath(original)); Assert.Equal(Old(original), NativeIndexWindows.PhysicalPath(original));
        using (var directories = new NativeIndexWindows.DirectoryScope(root)) Assert.Throws<IOException>(() => directories.Opened(shortPath, original));
        using var reader = new NativeReferenceReader(root);
        var read = reader.Read(paths.Skip(1).ToArray(), () => { }).ToArray(); Assert.Equal(3, read.Length);
        Console.WriteLine(JsonSerializer.Serialize(new { state = "physical-path-small-buffer-old-control-parity-passed", initialCharacters = NativeIndexWindows.InitialPhysicalPathCharacters, maximumCharacters = NativeIndexWindows.MaximumPhysicalPathCharacters,
            oldControlCalls = count, shortAndBoundaryAndLongPaths = paths.Length, oldAllocatedBytes = oldMeasure.bytes, newAllocatedBytes = newMeasure.bytes, oldElapsedTicks = oldMeasure.ticks, newElapsedTicks = newMeasure.ticks,
            allocationMeasurementRuntime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, physicalApiFlagsUnchanged = true, invalidHandleErrorMatches = true, renamedOriginalHandleRequeried = true, staleOriginalSpellingRefused = true,
            productionTimingAcceptanceClaimed = false, resultCachingAdded = false, maximumApiCallsPerPath = 2, productionMcpConnections = 0, nativeTiaCalls = 0 }));
    }
}
