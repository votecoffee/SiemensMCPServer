using System;
using System.Diagnostics;
using System.Threading;

namespace SiemensMCPServer.Mcp
{
    internal sealed class LocalWorkerIdleRetirement : IDisposable
    {
        private readonly object sync = new object();
        private readonly int seconds;
        private readonly Func<bool> retire;
        private readonly Func<long> clock;
        private readonly Timer? timer;
        private long lastActivity;
        private int active, retired;
        private bool armed, stopping;
        private string? failure;
        internal LocalWorkerIdleRetirement(int seconds, Func<bool> retire, Func<long>? monotonicMilliseconds = null, bool automatic = true)
        {
            if (seconds < 0 || seconds > 3600) throw new ArgumentOutOfRangeException(nameof(seconds));
            this.seconds = seconds; this.retire = retire;
            clock = monotonicMilliseconds ?? (() => (long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency)));
            lastActivity = clock();
            if (automatic && seconds != 0) {
                // The runtime may be constructed inside its first MCP request.
                // A long-lived timer must not capture that request's context.
                if (ExecutionContext.IsFlowSuppressed()) timer = CreateTimer();
                else using (ExecutionContext.SuppressFlow()) timer = CreateTimer();
            }
        }
        private Timer CreateTimer() => new Timer(state => ((LocalWorkerIdleRetirement)state!).Check(), this, 1000, 1000);
        internal void Enter() { lock (sync) { active++; lastActivity = clock(); if (!stopping && seconds != 0) armed = true; } }
        internal void Leave() { lock (sync) { active--; lastActivity = clock(); } }
        internal void Disarm() { lock (sync) armed = false; }
        internal void Check()
        {
            lock (sync) {
                if (stopping || failure != null || !armed || active != 0 || clock() - lastActivity < seconds * 1000L) return;
                try { if (retire()) { armed = false; retired++; } }
                catch (Exception ex) {
                    string message = ex.GetType().Name + ": " + ex.Message;
                    failure = message.Substring(0, Math.Min(message.Length, 512));
                    // Keep uncertain resources/fences. No automatic cleanup retry.
                }
            }
        }
        internal object Snapshot() { lock (sync) return new { timeoutSeconds = seconds, armed, active, retired, stopping, failure }; }
        public void Dispose() { lock (sync) { stopping = true; armed = false; } timer?.Dispose(); }
    }
}
