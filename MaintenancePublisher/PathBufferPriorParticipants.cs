using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace SiemensMCPServer.Mcp
{
    public static partial class NativeMaintenanceAcceptance
    {
        [DllImport("kernel32.dll", EntryPoint = "OpenProcess", SetLastError = true)] private static extern IntPtr PathBufferOpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", EntryPoint = "GetProcessTimes", SetLastError = true)] private static extern bool PathBufferProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool PathBufferProcessImage(IntPtr process, uint flags, StringBuilder name, ref uint length);
        [DllImport("kernel32.dll", EntryPoint = "WaitForSingleObject")] private static extern uint PathBufferWait(IntPtr process, uint timeout);
        [DllImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)] private static extern bool PathBufferCloseProcess(IntPtr process);
        internal static bool PathBufferPriorParticipantMatches(JsonElement participant, JsonElement owner) {
            Keys(participant, "format", "owner", "contract", "reserve"); Keys(owner, "pid", "creationFileTime", "image");
            var p = participant.GetProperty("owner"); Keys(p, "pid", "creationFileTime", "image");
            return Text(participant, "format") == "siemens-index-participant-v1" && Text(participant, "contract") == "execution-reference-fence-v1"
                && p.GetProperty("pid").GetInt32() == owner.GetProperty("pid").GetInt32() && Text(p, "creationFileTime") == Text(owner, "creationFileTime")
                && Path.GetFullPath(Text(p, "image")).Equals(Path.GetFullPath(Text(owner, "image")), StringComparison.OrdinalIgnoreCase)
                && participant.GetProperty("reserve").TryGetInt32(out int reserve) && reserve >= 1 && reserve <= 64;
        }
        // Publication does not register or adopt a peer. Exact133856 is absent
        // from the unchanged legacy table, so every still-live prior owner must
        // already participate in the reviewed reference-before-dispatch contract.
        private static void RequirePathBufferPriorParticipants(Lease lease, string root) {
            string active = Path.Combine(root, "state", "active"); var paths = Directory.EnumerateFiles(active, "*.json").OrderBy(p => p, StringComparer.Ordinal).Take(129).ToArray();
            Need(paths.Length <= 128, "Prior active inventory exceeds the frozen bound.");
            foreach (string path in paths) {
                var claim = Json(lease.Read(path, 32768)); if (Text(claim, "version") != "26.1104.133856") continue;
                Need(Digest(claim, "snapshotSha256") == "588f0ec4c968551c3dc31bee2f006f3442a7c81912e83c978fe32a0551d6d83b", "Prior version alone cannot establish writer compatibility.");
                var owner = claim.GetProperty("owner"); Keys(owner, "pid", "creationFileTime", "image"); int pid = owner.GetProperty("pid").GetInt32();
                bool parsedBirth = long.TryParse(Text(owner, "creationFileTime"), out long birth);
                Need(pid > 0 && parsedBirth && birth > 0, "Unknown prior owner identity.");
                string image = Path.GetFullPath(Text(owner, "image")); Need(image.Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Unreviewed prior executable path.");
                IntPtr process = PathBufferOpenProcess(0x101000, false, (uint)pid); // query-limited + synchronize only
                if (process == IntPtr.Zero) { int error = Marshal.GetLastWin32Error(); Need(error == 87 || error == 1168, "Prior owner is unverifiable; preserve it."); continue; }
                try {
                    if (!PathBufferProcessTimes(process, out long actual, out _, out _, out _)) throw new Win32Exception();
                    if (actual != birth) continue; // this PID is a different original identity
                    var name = new StringBuilder(32768); uint length = (uint)name.Capacity;
                    if (!PathBufferProcessImage(process, 0, name, ref length)) throw new Win32Exception();
                    Need(Path.GetFullPath(name.ToString()).Equals(image, StringComparison.OrdinalIgnoreCase) && PathBufferWait(process, 0) == 258, "Prior original identity is unknown; preserve it.");
                    string participant = Path.Combine(root, "state", "index-participants", pid + "-" + Text(owner, "creationFileTime") + ".json");
                    Need(File.Exists(participant), "Live133856 owner has no participant; no adoption or version-only coverage.");
                    Need(PathBufferPriorParticipantMatches(Json(lease.Read(participant, 4096)), owner), "Live133856 owner participant differs; preserve it.");
                } finally { if (!PathBufferCloseProcess(process)) throw new Win32Exception(); }
            }
            Need(paths.SequenceEqual(Directory.EnumerateFiles(active, "*.json").OrderBy(p => p, StringComparer.Ordinal).Take(129)), "Prior inventory changed during publication validation; no implicit retry.");
        }
    }
}
