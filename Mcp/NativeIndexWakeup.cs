using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SiemensMCPServer.Mcp
{
    // One in-process lane per owning backend: at most three fresh attempts per
    // request, with the existing sixty-second cooldown. No waiting host thread,
    // extra process, native workspace, repeating timer or persisted retry plan.
    internal sealed class NativeIndexWakeup
    {
        private readonly object sync = new object();
        private readonly Func<CancellationToken, Task> delay;
        private long next;
        private bool pending;
        private int writeFailure;
        private Task completion = Task.CompletedTask;
        internal Task Completion { get { lock (sync) return completion; } }
        internal void PreserveWriteFailure() => Interlocked.Exchange(ref writeFailure, 1);
        internal async Task DrainAsync() {
            await Completion.ConfigureAwait(false);
            if (Volatile.Read(ref writeFailure) != 0) throw new IOException("Index retention write is failed or uncertain; inspect the retained batch. No clean terminal outcome.");
        }
        internal NativeIndexWakeup(Func<CancellationToken, Task>? delay = null) { this.delay = delay ?? (token => Task.Delay(TimeSpan.FromSeconds(60), token)); }
        internal bool Request(Func<bool> freshPreIntentAttempt, CancellationToken stopping, Action queued) {
            lock (sync) {
                if (pending || stopping.IsCancellationRequested || Stopwatch.GetTimestamp() < next) return false;
                pending = true; queued();
                completion = Task.Run(async () => {
                    try {
                        for (int i = 0; i < 3; i++) {
                            stopping.ThrowIfCancellationRequested();
                            lock (sync) next = Stopwatch.GetTimestamp() + 60L * Stopwatch.Frequency;
                            if (!freshPreIntentAttempt() || i == 2) return;
                            await delay(stopping).ConfigureAwait(false);
                        }
                    } catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
                    finally { lock (sync) pending = false; }
                });
                return true;
            }
        }
    }
}
