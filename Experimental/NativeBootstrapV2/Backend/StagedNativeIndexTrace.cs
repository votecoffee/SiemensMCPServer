using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SiemensMCPServer.Mcp
{
    // Buffer during a scan/commit: writing our diagnostics between prepare and
    // apply would invalidate the exact reference inventory we just reviewed.
    // A single bounded, allowlisted record is published after the attempt ends.
    internal sealed class NativeIndexTrace
    {
        private static readonly string[] Phases = { "queued", "register", "coalesce", "headroom", "epoch", "claims", "retained-batches", "writer-eligibility", "resources", "enumerate", "references", "finalize", "validate", "owner-audit", "commit", "moves", "write-plan", "execution-exclusion" };
        private static readonly string[] Modes = { "automatic", "prepare", "apply", "restore", "bootstrap-v2" };
        private static readonly string[] Outcomes = { "headroom-satisfied", "coalesced", "blocked", "prepared", "applied", "restored", "refused" };
        private static readonly string[] Errors = { "none", "scan-deadline", "commit-deadline", "stale-snapshot", "reference-busy", "legacy-busy", "io", "access", "invalid-data", "json", "win32", "other" };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Dictionary<string, long> timings = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Action<object> publish;
        private readonly string mode;
        private string phase = "queued";
        private long started;
        private bool finished;
        internal NativeIndexTrace(string mode, Action<object> publish) {
            if (!Modes.Contains(mode)) throw new ArgumentException("Unknown maintenance diagnostic mode.");
            this.mode = mode; this.publish = publish;
        }
        internal void Phase(string value) {
            if (!Phases.Contains(value)) throw new ArgumentException("Unknown maintenance diagnostic phase.");
            long now = clock.ElapsedMilliseconds;
            timings[phase] = (timings.TryGetValue(phase, out long previous) ? previous : 0) + now - started;
            phase = value; started = now;
        }
        // A total overlapping interval, not another sequential phase. Measured
        // from acquisition through release of the execution-reference exclusion,
        // including a busy legacy refusal; no paths or native payload are retained.
        internal void ExecutionExclusion(long milliseconds) {
            if (finished || milliseconds < 0 || milliseconds > clock.ElapsedMilliseconds) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            timings["execution-exclusion"] = milliseconds;
        }
        private static string Error(Exception? error) {
            if (error == null) return "none";
            if (error.Message == "Bounded index scan deadline exceeded; no commit." || error.Message == NativeIndexScanBudget.ManualExceeded) return "scan-deadline";
            if (error.Message.StartsWith("Short commit preflight deadline exceeded", StringComparison.Ordinal) || error.Message.StartsWith("Commit deadline exceeded", StringComparison.Ordinal)) return "commit-deadline";
            if (error.Message == NativeIndexCommitBudget.ManualPreflightExceeded || error.Message == NativeIndexCommitBudget.ManualMoveExceeded) return "commit-deadline";
            if (error.Message.StartsWith("Reference snapshot changed", StringComparison.Ordinal) || error.Message.StartsWith("Active index changed", StringComparison.Ordinal) || error.Message.StartsWith("Reference writer epoch changed", StringComparison.Ordinal)) return "stale-snapshot";
            if (error.Message == "Index reference fence is busy; no work dispatched.") return "reference-busy";
            if (error.Message.StartsWith("An old admission lease is held", StringComparison.Ordinal)) return "legacy-busy";
            return error is UnauthorizedAccessException || error is System.Security.SecurityException ? "access" : error is InvalidDataException || error is ArgumentException ? "invalid-data" : error is JsonException ? "json" : error is System.ComponentModel.Win32Exception ? "win32" : error is IOException ? "io" : "other";
        }
        internal void Finish(string outcome, Exception? error = null) {
            if (finished) return;
            if (!Outcomes.Contains(outcome)) throw new ArgumentException("Unknown maintenance diagnostic outcome.");
            Phase(phase); finished = true;
            // Never retain exception messages, paths, arguments or native payload.
            publish(new { mode, phase, outcome, error = Error(error), hresult = error == null ? (int?)null : error.HResult, elapsedMilliseconds = clock.ElapsedMilliseconds, phases = timings });
        }
        internal static bool Valid(JsonElement value) {
            string[] fields = { "mode", "phase", "outcome", "error", "hresult", "elapsedMilliseconds", "phases" };
            if (value.ValueKind != JsonValueKind.Object || !value.EnumerateObject().Select(p => p.Name).OrderBy(p => p).SequenceEqual(fields.OrderBy(p => p))) return false;
            if (!Modes.Contains(value.GetProperty("mode").GetString()) || !Phases.Contains(value.GetProperty("phase").GetString()) || !Outcomes.Contains(value.GetProperty("outcome").GetString()) || !Errors.Contains(value.GetProperty("error").GetString())) return false;
            var hr = value.GetProperty("hresult");
            if (hr.ValueKind != JsonValueKind.Null && !hr.TryGetInt32(out _) || !value.GetProperty("elapsedMilliseconds").TryGetInt64(out long total) || total < 0) return false;
            var times = value.GetProperty("phases");
            if (times.ValueKind != JsonValueKind.Object) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in times.EnumerateObject()) if (!Phases.Contains(p.Name) || !seen.Add(p.Name) || !p.Value.TryGetInt64(out long milliseconds) || milliseconds < 0 || milliseconds > total) return false;
            return seen.Count > 0;
        }
    }
}
