using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SiemensMCPServer.Mcp
{
    // Existing backend executable, independent maintenance entry. This branch
    // precedes SDK/Job/metadata/workspace/TIA initialization and the fixed launcher.
    internal static class NativeIndexCommand
    {
        internal static int Run(string[] args) {
            if (args.Length < 4 || args.Length > 5 || args[0] != "--native-index-maintenance") throw new ArgumentException("Invalid maintenance arguments.");
            string Value(string name) {
                var matches = args.Skip(1).Where(a => a.StartsWith(name + "=", StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1) throw new ArgumentException("Supply exactly one " + name); return matches[0].Substring(name.Length + 1);
            }
            foreach (string a in args.Skip(1)) if (!new[] { "--root=", "--action=", "--plan=", "--expected-plan-sha256=" }.Any(prefix => a.StartsWith(prefix, StringComparison.Ordinal))) throw new ArgumentException("Unknown maintenance argument.");
            string root = Value("--root"), action = Value("--action"), path = Value("--plan");
            if (!Path.IsPathRooted(root) || !Path.IsPathRooted(path)) throw new ArgumentException("Use explicit absolute root/plan paths.");
            var fence = new NativeReferenceFence(root); NativeIndexWindows.Ordinary(path);
            string launcher = Path.Combine(fence.Root, "SiemensMCPServer.NativeLauncher.exe");
            using (var identity = new NativeIndexWindows.FileLease(launcher))
                if (!string.Equals(identity.PhysicalPath(), launcher, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use the approved physical app root; aliases cannot create another ledger namespace.");
            if (Path.GetFullPath(path).StartsWith(fence.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Keep reviewed plans outside the managed app root.");
            var owner = IndexOwner.Current();
            // Keep CLI diagnostics beside the caller's external review plan. An
            // in-root diagnostic written after prepare would stale its inventory.
            var diagnostics = new NativeStageRecorder(path + "." + action + "." + owner.Pid + "-" + owner.CreationFileTime + ".diagnostics.jsonl", new { pid = owner.Pid, creationFileTime = owner.CreationFileTime, image = owner.Image }, 1, 8192);
            var trace = new NativeIndexTrace(action, details => diagnostics.Record("index-maintenance", details));
            string outcome = "refused"; Exception? failure = null;
            try {
                trace.Phase("validate");
                int reserve = new SafeguardStore(Path.Combine(fence.Root, "settings", "safeguards.json")).Current().MaxMetadataFrontends;
                Console.Error.WriteLine("Manual maintenance scan budget: " + NativeIndexScanBudget.ManualMilliseconds + " ms; automatic/background scan budget: " + NativeIndexScanBudget.AutomaticMilliseconds + " ms. Manual commit preflight: " + NativeIndexCommitBudget.ManualPreflightMilliseconds + " ms; automatic preflight: " + NativeIndexCommitBudget.AutomaticPreflightMilliseconds + " ms. Manual batch/move phase: " + NativeIndexCommitBudget.MoveMilliseconds + " ms starting before the first durable write; nominal short-lock window up to " + NativeIndexCommitBudget.ManualNominalWindowMilliseconds + " ms plus the bounded final inventory/result-write/handle-release tail. Automatic shared 500/1000 ms clock and lock acquisition bounds are unchanged.");
                object result;
                if (action == "prepare" && args.Length == 4) {
                    var plan = NativeIndexMaintenance.PrepareManual(fence, reserve, trace: trace); trace.Phase("write-plan"); NativeIndexMaintenance.WriteNew(path, plan);
                    outcome = plan.Blockers.Length == 0 ? "prepared" : "blocked";
                    result = new { state = "prepared-not-applied", plan = path, blockers = plan.Blockers, selected = plan.Selected.Length, active = plan.ActiveIds.Length, reserve, scanBudgetMilliseconds = NativeIndexScanBudget.ManualMilliseconds, automaticScanBudgetMilliseconds = NativeIndexScanBudget.AutomaticMilliseconds,
                        manualCommitPreflightBudgetMilliseconds = NativeIndexCommitBudget.ManualPreflightMilliseconds, automaticCommitPreflightBudgetMilliseconds = NativeIndexCommitBudget.AutomaticPreflightMilliseconds, moveBudgetMilliseconds = NativeIndexCommitBudget.MoveMilliseconds, manualMoveBudgetStarts = "before-first-batch-or-intent-write", manualNominalLockWindowMilliseconds = NativeIndexCommitBudget.ManualNominalWindowMilliseconds, boundedTail = "Final inventory/result write and handle release remain after the last move check.", originalExit = "UNKNOWN", nativeUncertaintyCleared = false, mcpStarted = false, nativeStarted = false };
                } else if ((action == "apply" || action == "restore") && args.Length == 5) {
                    string expected = Value("--expected-plan-sha256");
                    using var file = new NativeIndexWindows.FileLease(path, true); byte[] raw = file.Read(2 * 1024 * 1024, out var metadata);
                    if (expected.Length != 64 || metadata.Sha256 != expected) throw new InvalidDataException("Reviewed plan hash mismatch.");
                    var plan = NativeIndexMaintenance.Decode<IndexPlan>(raw);
                    if (plan.Reserve != reserve) throw new InvalidDataException("Configured metadata reserve changed; prepare a new plan.");
                    result = NativeIndexMaintenance.ApplyManual(fence, plan, action == "restore", trace: trace); outcome = action == "restore" ? "restored" : "applied";
                } else throw new ArgumentException("Use prepare, apply or restore with exact reviewed plan hash.");
                Console.WriteLine(JsonSerializer.Serialize(result, NativeIndexMaintenance.Json)); return 0;
            } catch (Exception ex) { failure = ex; throw; }
            finally { trace.Finish(outcome, failure); diagnostics.Flush(250); }
        }
    }
}
