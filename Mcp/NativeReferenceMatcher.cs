using System;
using System.Collections.Generic;
using System.Globalization;

namespace SiemensMCPServer.Mcp
{
    // One immutable set of owner spellings per fresh scan, never a reference
    // result cache. Literal matching remains ordinal and permits all overlaps.
    internal sealed class NativeReferenceMatcher
    {
        private sealed class Needle
        {
            internal string Generation = "", Created = "", Pid = "";
        }
        private readonly Needle[] needles;
        private readonly Dictionary<uint, string> pids = new Dictionary<uint, string>();

        internal NativeReferenceMatcher(IndexClaim[] claims)
        {
            needles = new Needle[claims.Length];
            for (int n = 0; n < claims.Length; n++) {
                var claim = claims[n];
                string pid = claim.Owner.Pid.ToString(CultureInfo.InvariantCulture);
                needles[n] = new Needle { Generation = claim.Generation, Created = claim.Owner.CreationFileTime, Pid = pid };
                // The regex never yielded a minus sign. Zero is retained for
                // exact parity even though a valid Windows owner PID is positive.
                if (claim.Owner.Pid >= 0) pids[(uint)claim.Owner.Pid] = pid;
            }
        }

        internal IEnumerable<string> Matches(string text)
        {
            // Equivalent to whole ASCII [0-9] runs of length 1..10. Collect
            // only requested canonical PID spellings; allocate no token strings,
            // Match objects or per-file owner formatting. At most 128 PID hits
            // can be retained in a production scan, irrespective of file size.
            var found = new HashSet<string>(StringComparer.Ordinal);
            for (int n = 0; n < text.Length;) {
                if (!Digit(text[n])) { n++; continue; }
                int start = n; ulong value = 0;
                do {
                    if (n - start < 10) value = value * 10 + (uint)(text[n] - '0');
                    n++;
                } while (n < text.Length && Digit(text[n]));
                int length = n - start;
                // Leading zeros are significant: "001" is not PID "1".
                // Runs longer than ten never yield an embedded shorter token.
                if (length <= 10 && (length == 1 || text[start] != '0') && value <= int.MaxValue
                    && pids.TryGetValue((uint)value, out string pid)) found.Add(pid);
            }
            foreach (var needle in needles)
                if (text.IndexOf(needle.Generation, StringComparison.Ordinal) >= 0
                    || text.IndexOf(needle.Created, StringComparison.Ordinal) >= 0
                    || found.Contains(needle.Pid)) yield return needle.Generation;
        }

        private static bool Digit(char value) => value >= '0' && value <= '9';
    }
}
