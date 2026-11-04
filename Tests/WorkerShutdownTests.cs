using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class WorkerShutdownTests
{
    sealed class Fixture
    {
        public bool Alive = true;
        public bool? Published, Payload;
        public int Kills, Disposes;
        public readonly List<string> Calls = new();
        public readonly Dictionary<string, Exception> Errors = new();
        void Step(string name) { Calls.Add(name); if (Errors.TryGetValue(name, out var error)) throw error; }
        public void Run(bool bound = true) => WorkerShutdown.Run(
            () => Step("stdin"),
            () => { Step("wait"); return !Alive; },
            bound ? () => { Step("kill"); Kills++; Alive = false; } : null,
            false,
            () => Step("stderr"),
            () => { Step("observe"); return !Alive; },
            gone => { Step("receipt"); Published = gone; },
            () => { Step("dispose"); Disposes++; },
            gone => { Step("payload"); Payload = gone; });
        public bool SuccessorCanAcquire() => !Alive && Published == true;
    }
    static void Retains(Exception? error, params Exception[] originals)
    {
        Assert.NotNull(error);
        var all = error is AggregateException aggregate ? aggregate.Flatten().InnerExceptions.ToArray() : new[] { error! };
        foreach (var original in originals) Assert.Contains(original, all);
    }
    [Fact] public void NormalOwnedCleanupReleasesTheSyntheticSlot()
    {
        var f = new Fixture(); f.Run(); Assert.True(f.SuccessorCanAcquire()); Assert.True(f.Payload); Assert.Equal(1, f.Disposes);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void StdinCloseFailureDoesNotSkipAuthorizedTerminationOrFinalCleanup(bool encoder)
    {
        var f = new Fixture(); Exception original = encoder ? new EncoderFallbackException("synthetic close encoder failure") : new IOException("synthetic stdin close failure");
        f.Errors["stdin"] = original; var error = Record.Exception(() => f.Run());
        Assert.True(f.SuccessorCanAcquire()); Assert.True(f.Payload); Assert.Equal(1, f.Disposes); Retains(error, original);
    }
    [Fact] public void WaitFailureStillAttemptsAuthorizedTerminationAndTheCapacityReceipt()
    {
        var f = new Fixture(); var original = new Win32Exception(6, "synthetic wait observation failure"); f.Errors["wait"] = original;
        var error = Record.Exception(() => f.Run());
        Assert.Equal(1, f.Kills); Assert.True(f.SuccessorCanAcquire()); Assert.True(f.Payload); Assert.Equal(1, f.Disposes); Retains(error, original);
    }
    [Fact] public void ExitObservationFailureDoesNotSkipReceiptOrHandleAndPayloadCleanup()
    {
        var f = new Fixture(); var original = new Win32Exception(6, "synthetic final observation failure"); f.Errors["observe"] = original;
        var error = Record.Exception(() => f.Run());
        Assert.True(f.SuccessorCanAcquire()); Assert.True(f.Payload); Assert.Equal(1, f.Disposes); Retains(error, original);
    }
    [Fact] public void AProcessHandleCloseFailureCannotSkipIndependentPayloadHandles()
    {
        var f = new Fixture(); var original = new IOException("synthetic first handle close failure"); f.Errors["dispose"] = original;
        var error = Record.Exception(() => f.Run()); Assert.True(f.Payload); Assert.True(f.SuccessorCanAcquire()); Retains(error, original);
    }
    [Fact] public void AllReceiptAndHandleErrorsSurviveIndependentCleanup()
    {
        var f = new Fixture(); var receipt = new IOException("synthetic receipt failure"); var handle = new IOException("synthetic handle failure"); var payload = new IOException("synthetic payload failure");
        f.Errors["receipt"] = receipt; f.Errors["dispose"] = handle; f.Errors["payload"] = payload;
        var error = Record.Exception(() => f.Run()); Assert.Contains("payload", f.Calls); Retains(error, receipt, handle, payload);
        Assert.Null(f.Published); Assert.False(f.SuccessorCanAcquire());
    }
    [Fact] public void UnboundWorkerNeverGainsTerminationPermissionOrAConfirmedDeparture()
    {
        var f = new Fixture(); var original = new Win32Exception(6, "synthetic unbound wait failure"); f.Errors["wait"] = original;
        var error = Record.Exception(() => f.Run(bound: false)); Assert.Equal(0, f.Kills); Assert.True(f.Alive); Assert.False(f.Published); Assert.False(f.Payload);
        Assert.Equal(1, f.Disposes); Assert.False(f.SuccessorCanAcquire()); Retains(error, original);
    }
    [Fact] public void AReaderCloseErrorCannotSkipTheOtherReaderOrFinalHandles()
    {
        var calls = new List<string>(); var original = new IOException("synthetic stdout close failure");
        var error = Record.Exception(() => WorkerShutdown.Run(() => { }, () => true, null, false, () => { }, () => true,
            gone => { Assert.True(gone); calls.Add("receipt"); }, () => calls.Add("process"), gone => calls.Add("payload"),
            closeOutput: () => { calls.Add("stdout"); throw original; }, closeError: () => calls.Add("stderr")));
        Assert.Equal(new[] { "stdout", "stderr", "receipt", "process", "payload" }, calls); Retains(error, original);
    }
    [Fact] public void ForceTerminationPrecedesAnyPotentiallyBlockedInputFlush()
    {
        var calls = new List<string>();
        WorkerShutdown.Run(() => calls.Add("stdin"), () => true, () => calls.Add("kill"), true, () => { }, () => true,
            _ => { }, () => { }, _ => { });
        Assert.Equal(new[] { "kill", "stdin" }, calls);
    }
    [Fact] public void UnconfirmedTerminationNeverPublishesFreeCapacity()
    {
        var f = new Fixture(); var wait = new Win32Exception(6); var stop = new Win32Exception(5); var observation = new Win32Exception(6);
        f.Errors["wait"] = wait; f.Errors["kill"] = stop; f.Errors["observe"] = observation;
        var error = Record.Exception(() => f.Run()); Retains(error, wait, stop, observation);
        Assert.False(f.Published); Assert.False(f.Payload); Assert.True(f.Alive); Assert.Equal(1, f.Disposes); Assert.False(f.SuccessorCanAcquire());
    }
    [Fact] public void BlockedAuthorizationStillAttemptsBothLocalHandleActionsAndPreservesAllErrors()
    {
        var original = new InvalidOperationException("synthetic protected owner"); var handle = new IOException("synthetic handle close"); int payload = 0;
        var error = Record.Exception(() => WorkerShutdown.Finish(() => throw handle, () => payload++, original));
        Retains(error, original, handle); Assert.Equal(1, payload);
    }
    [Fact] public void FailedWaitStillStopsTheOriginalOwnedHarmlessHelperAndAllowsItsSuccessor()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var process = new Process { StartInfo = new ProcessStartInfo {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
            Arguments = "-NoLogo -NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 30\"",
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        } };
        Assert.True(process.Start()); var originalHandle = process.Handle;
        var failure = new Win32Exception(6, "synthetic first wait failure on this fixture-owned helper");
        int waits = 0, kills = 0; bool? published = null, payload = null;
        try {
            var error = Record.Exception(() => WorkerShutdown.Run(process.StandardInput.Close,
                () => { if (++waits == 1) throw failure; return process.WaitForExit(3000); },
                () => { kills++; process.Kill(); }, false, () => { }, () => process.HasExited,
                gone => published = gone,
                () => { /* Fixture retains its original handle through readback. */ }, gone => payload = gone));
            Assert.True(kills == 1, "The original owned helper remained after cleanup; alive=" + !process.HasExited + ", published=" + published);
            Assert.True(process.WaitForExit(3000)); Assert.Equal(originalHandle, process.Handle);
            Assert.True(published); Assert.True(payload); Retains(error, failure);
            bool successorCanAcquire = !process.HasExited ? false : published == true;
            Assert.True(successorCanAcquire);
        } finally {
            // Only this newly created harmless helper is controlled; no peer or
            // selected MCP/TIA process participates in this fixture.
            if (!process.HasExited) process.Kill();
            Assert.True(process.WaitForExit(3000));
            process.StandardInput.Dispose(); process.StandardOutput.Dispose(); process.StandardError.Dispose();
        }
    }
}
