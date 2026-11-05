using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SiemensMCPServer.NativeLauncher;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher
{
    internal static class Program
    {
        public static int Main(string[] args) {
            try {
                if (args.Length < 1 || (args.Length - 1) % 2 != 0) throw new ArgumentException("Use a documented publisher action with exact named inputs.");
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 1; i < args.Length; i += 2) { if (!args[i].StartsWith("--", StringComparison.Ordinal) || values.ContainsKey(args[i])) throw new ArgumentException("Invalid/duplicate option."); values.Add(args[i], args[i + 1]); }
                string Get(string name) => values.TryGetValue("--" + name, out string value) ? value : throw new ArgumentException("Missing --" + name);
                void Keys(params string[] names) { if (!values.Keys.OrderBy(n => n).SequenceEqual(names.Select(n => "--" + n).OrderBy(n => n))) throw new ArgumentException("Unexpected options."); }
                object result;
                if (args[0] == "prepare") {
                    Keys("root", "package", "package-sha256", "plan"); string path = Path.GetFullPath(Get("plan")); var plan = TransitionV2.Prepare(Get("root"), Get("package"), Get("package-sha256"));
                    if (path.StartsWith(plan.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Keep plan outside the managed root.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!); byte[] raw = TransitionV2.Encode(plan); TransitionV2.WriteNew(path, raw);
                    result = new { state = "prepared-no-target-writes", plan = path, planSha256 = Selection.Hash(raw), selectorSha256 = plan.SelectorSha256, newAssetCount = 3, sharedAssetCount = 9, nativeApprovalGranted = false };
                } else if (args[0] == "prepare-backend-update") {
                    Keys("root", "package", "package-sha256", "plan"); string path = Path.GetFullPath(Get("plan"));
                    var plan = BackendUpdateV2.Prepare(Get("root"), Get("package"), Get("package-sha256")); TransitionV2.External(path, plan.Root);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!); byte[] raw = TransitionV2.Encode(plan); TransitionV2.WriteNew(path, raw);
                    result = new { state = "backend-update-prepared-no-target-writes", plan = path, planSha256 = Selection.Hash(raw), previousSelectorSha256 = plan.PreviousSelectorSha256, selectorSha256 = plan.SelectorSha256, assetWrites = 0, frozenAssets = 15, nativeApprovalGranted = false };
                } else if (args[0] == "prepare-write-promotion") {
                    Keys("root", "plan");
                    string path = Path.GetFullPath(Get("plan"));
                    var plan = WritePromotionV2.Prepare(Get("root"));
                    TransitionV2.External(path, plan.Root);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    byte[] raw = TransitionV2.Encode(plan);
                    TransitionV2.WriteNew(path, raw);
                    result = new { state = "write-promotion-prepared-no-target-writes", plan = path, planSha256 = Selection.Hash(raw), previousSelectorSha256 = plan.PreviousSelector.Sha256, selectorSha256 = plan.SelectorSha256, snapshotSha256 = plan.Selector.SnapshotSha256, allowWrites = true, nativeApprovalGranted = false };
                } else {
                    Keys("plan", "plan-sha256", "review", "review-sha256");
                    result = args[0] == "stage" ? TransitionV2.Stage(Get("plan"), Get("plan-sha256"), Get("review"), Get("review-sha256"))
                        : args[0] == "publish-selector" ? TransitionV2.PublishSelector(Get("plan"), Get("plan-sha256"), Get("review"), Get("review-sha256"))
                        : args[0] == "stage-backend-update" ? BackendUpdateV2.Stage(Get("plan"), Get("plan-sha256"), Get("review"), Get("review-sha256"))
                        : args[0] == "publish-backend-selector" ? BackendUpdateV2.PublishSelector(Get("plan"), Get("plan-sha256"), Get("review"), Get("review-sha256"))
                        : args[0] == "publish-write-promotion" ? WritePromotionV2.Publish(Get("plan"), Get("plan-sha256"), Get("review"), Get("review-sha256"))
                        : throw new ArgumentException("Unknown action.");
                }
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(result, Selection.Json)); return 0;
            } catch (Exception error) { Console.Error.WriteLine("V2 transition refused: " + error.GetType().Name + ": " + error.Message + " Retain any intent/partial files; no automatic retry."); return 1; }
        }
    }
}
