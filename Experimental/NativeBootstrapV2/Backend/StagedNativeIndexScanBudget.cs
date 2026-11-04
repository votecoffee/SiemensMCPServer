using System;
using System.IO;
using System.Threading;

namespace SiemensMCPServer.Mcp
{
    internal enum NativeIndexScanMode { Automatic, Manual, BootstrapV2 = 20 }

    // Fixed application-owned choices, not a client flag or a policy override.
    // The manual command runs before SDK/native initialization and still checks
    // the complete current state. Commit phase budgets are declared separately.
    internal static class NativeIndexScanBudget
    {
        internal const int AutomaticMilliseconds = 10000;
        internal const int ManualMilliseconds = 30000;
        internal const int BootstrapMilliseconds = 10000;
        internal const string ManualExceeded = "Bounded manual index scan deadline exceeded (30000 ms); no commit.";

        internal static int Milliseconds(NativeIndexScanMode mode)
            => mode == NativeIndexScanMode.Automatic ? AutomaticMilliseconds
                : mode == NativeIndexScanMode.Manual ? ManualMilliseconds
                : mode == NativeIndexScanMode.BootstrapV2 ? BootstrapMilliseconds
                : throw new ArgumentOutOfRangeException(nameof(mode));

        internal static void Check(long elapsedMilliseconds, NativeIndexScanMode mode, CancellationToken stopping = default)
        {
            stopping.ThrowIfCancellationRequested();
            if (elapsedMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
            if (elapsedMilliseconds > Milliseconds(mode)) throw new IOException(mode == NativeIndexScanMode.Manual
                ? ManualExceeded : "Bounded index scan deadline exceeded; no commit.");
        }
    }
}
