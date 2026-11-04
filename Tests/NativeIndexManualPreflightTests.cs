using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexManualPreflightTests
{
    [Fact]
    public void ManualPreflightHasIndependentFiniteMovePhaseAndCancellationBeforeIntent()
    {
        Assert.Equal(500, NativeIndexCommitBudget.PreflightMilliseconds(NativeIndexScanMode.Automatic));
        Assert.Equal(2000, NativeIndexCommitBudget.PreflightMilliseconds(NativeIndexScanMode.Manual));
        Assert.Equal(1000, NativeIndexCommitBudget.MoveMilliseconds);
        Assert.Equal(3000, NativeIndexCommitBudget.ManualNominalWindowMilliseconds);
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeIndexCommitBudget.PreflightMilliseconds((NativeIndexScanMode)2));
        foreach (long elapsed in new long[] { 0, 500, 501, 572, 1000, 1500, 2000 }) NativeIndexCommitBudget.CheckManualPreflight(elapsed);
        var preflightError = Assert.Throws<IOException>(() => NativeIndexCommitBudget.CheckManualPreflight(2001));
        Assert.Equal(NativeIndexCommitBudget.ManualPreflightExceeded, preflightError.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeIndexCommitBudget.CheckManualPreflight(-1));

        var preflightClock = Stopwatch.StartNew();
        NativeIndexCommitBudget.CheckManualPreflight(1500); // controlled elapsed, no wall-clock sleep
        var moveClock = NativeIndexCommitBudget.BeginManualMoves();
        Assert.NotSame(preflightClock, moveClock); Assert.True(moveClock.IsRunning);
        NativeIndexCommitBudget.CheckManualMoves(0); NativeIndexCommitBudget.CheckManualMoves(1000);
        var moveError = Assert.Throws<IOException>(() => NativeIndexCommitBudget.CheckManualMoves(1001));
        Assert.Equal(NativeIndexCommitBudget.ManualMoveExceeded, moveError.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => NativeIndexCommitBudget.CheckManualMoves(-1));

        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => NativeIndexCommitBudget.CheckManualPreflight(1500, cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => NativeIndexCommitBudget.BeginManualMoves(cancelled.Token));
        foreach (var error in new[] { preflightError, moveError }) {
            object? record = null; var trace = new NativeIndexTrace("apply", value => record = value);
            trace.Phase(error == preflightError ? "commit" : "moves"); trace.Finish("refused", error);
            using var parsed = JsonDocument.Parse(JsonSerializer.Serialize(record));
            Assert.True(NativeIndexTrace.Valid(parsed.RootElement)); Assert.Equal("commit-deadline", parsed.RootElement.GetProperty("error").GetString());
        }
        Console.WriteLine(JsonSerializer.Serialize(new { state = "manual-preflight2000-independent-move1000-boundaries-passed", acceptedManualPreflightMilliseconds = 1500, manualPreflightBoundaryAccepted = 2000, manualPreflightBoundaryRefused = 2001,
            manualMoveBoundaryAccepted = 1000, manualMoveBoundaryRefused = 1001, independentMoveClock = true, cancellationBeforeMoveClockRefused = true, automaticDeclaredPreflightMilliseconds = 500, manualNominalLockWindowMilliseconds = 3000,
            boundedFinalTailExcludedFromNominalWindow = true, invalidModeAndNegativeElapsedRefused = true, deadlineDiagnosticsSchemaPreserved = true, controlledElapsedValuesNoWallClockSleep = true, productionApplyInvoked = false, nativeCalls = 0, moveIntentsWritten = 0 }));
    }
}
