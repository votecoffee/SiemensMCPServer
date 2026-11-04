using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace SiemensMCPServer.Mcp
{
    // Explicit manual recovery has two finite phases. Automatic maintenance
    // retains its original shared 500/1000ms clock and literal checks.
    internal static class NativeIndexCommitBudget
    {
        internal const int AutomaticPreflightMilliseconds = 500;
        internal const int ManualPreflightMilliseconds = 2000;
        internal const int MoveMilliseconds = 1000;
        internal const int ManualNominalWindowMilliseconds = ManualPreflightMilliseconds + MoveMilliseconds;
        internal const string ManualPreflightExceeded = "Manual commit preflight deadline exceeded (2000 ms); no move.";
        internal const string ManualMoveExceeded = "Manual move deadline exceeded (1000 ms); preserve partial batch and do not retry.";

        internal static int PreflightMilliseconds(NativeIndexScanMode mode)
            => mode == NativeIndexScanMode.Manual ? ManualPreflightMilliseconds
                : mode == NativeIndexScanMode.Automatic ? AutomaticPreflightMilliseconds
                : throw new ArgumentOutOfRangeException(nameof(mode));

        internal static void CheckManualPreflight(long elapsedMilliseconds, CancellationToken stopping = default) {
            stopping.ThrowIfCancellationRequested();
            if (elapsedMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
            if (elapsedMilliseconds > ManualPreflightMilliseconds) throw new IOException(ManualPreflightExceeded);
        }
        internal static Stopwatch BeginManualMoves(CancellationToken stopping = default) {
            stopping.ThrowIfCancellationRequested();
            return Stopwatch.StartNew();
        }
        internal static void CheckManualMoves(long elapsedMilliseconds) {
            if (elapsedMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
            if (elapsedMilliseconds > MoveMilliseconds) throw new IOException(ManualMoveExceeded);
        }
    }
}
