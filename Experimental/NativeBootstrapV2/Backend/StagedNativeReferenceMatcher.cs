using System;
using System.Collections.Generic;

namespace SiemensMCPServer.Mcp
{
    // One immutable ordinal automaton per fresh scan. Two literal searches per
    // owner used to rescan every large retained XML string up to 256 times.
    // Failure transitions retain suffixes/overlaps; numeric PID runs share the
    // same character pass. No reference result or file content is cached.
    internal sealed class NativeReferenceMatcher
    {
        private struct Mask { internal ulong Low, High; }
        private sealed class Node {
            internal readonly Dictionary<char, int> Edges = new Dictionary<char, int>();
            internal int Failure;
            internal Mask Hits;
        }
        private readonly string[] generations;
        private readonly int[] ascii = new int[128], transitions;
        private readonly Dictionary<char, int> unicode = new Dictionary<char, int>();
        private readonly Dictionary<uint, Mask> pids = new Dictionary<uint, Mask>();
        private readonly Mask[] outputs;
        private readonly int width;

        internal NativeReferenceMatcher(IndexClaim[] claims) {
            if (claims.Length > 128) throw new ArgumentOutOfRangeException(nameof(claims));
            generations = new string[claims.Length];
            var nodes = new List<Node> { new Node() }; var alphabet = new SortedSet<char>();
            for (int n = 0; n < claims.Length; n++) {
                generations[n] = claims[n].Generation;
                Mask bit = n < 64 ? new Mask { Low = 1UL << n } : new Mask { High = 1UL << (n - 64) };
                Add(claims[n].Generation, bit); Add(claims[n].Owner.CreationFileTime, bit);
                if (claims[n].Owner.Pid >= 0) {
                    uint pid = (uint)claims[n].Owner.Pid; pids.TryGetValue(pid, out var prior);
                    pids[pid] = Union(prior, bit);
                }
            }
            for (int n = 0; n < ascii.Length; n++) ascii[n] = -1;
            var letters = new char[alphabet.Count]; alphabet.CopyTo(letters);
            for (int n = 0; n < letters.Length; n++) {
                if (letters[n] < 128) ascii[letters[n]] = n; else unicode.Add(letters[n], n);
            }
            width = Math.Max(1, letters.Length);
            transitions = new int[checked(nodes.Count * width)]; outputs = new Mask[nodes.Count];
            var queue = new Queue<int>();
            foreach (var edge in nodes[0].Edges) { transitions[Column(edge.Key)] = edge.Value; queue.Enqueue(edge.Value); }
            outputs[0] = nodes[0].Hits;
            while (queue.Count != 0) {
                int state = queue.Dequeue(), failure = nodes[state].Failure;
                outputs[state] = Union(nodes[state].Hits, outputs[failure]);
                for (int column = 0; column < letters.Length; column++) {
                    int fallback = transitions[failure * width + column];
                    if (nodes[state].Edges.TryGetValue(letters[column], out int child)) {
                        transitions[state * width + column] = child;
                        nodes[child].Failure = fallback; queue.Enqueue(child);
                    } else transitions[state * width + column] = fallback;
                }
            }
            void Add(string literal, Mask bit) {
                int state = 0;
                foreach (char value in literal) {
                    alphabet.Add(value);
                    if (!nodes[state].Edges.TryGetValue(value, out int next)) {
                        next = nodes.Count; nodes[state].Edges.Add(value, next); nodes.Add(new Node());
                    }
                    state = next;
                }
                nodes[state].Hits = Union(nodes[state].Hits, bit);
            }
        }
        private static Mask Union(Mask a, Mask b) => new Mask { Low = a.Low | b.Low, High = a.High | b.High };
        private int Column(char value) => value < 128 ? ascii[value] : unicode.TryGetValue(value, out int column) ? column : -1;
        internal IEnumerable<string> Matches(string text) {
            Mask found = outputs[0]; int state = 0, digits = 0; ulong number = 0; bool leadingZero = false;
            foreach (char value in text) {
                int column = Column(value); state = column < 0 ? 0 : transitions[state * width + column];
                found = Union(found, outputs[state]);
                if (value >= '0' && value <= '9') {
                    if (digits == 0) { leadingZero = value == '0'; number = 0; }
                    if (digits < 10) number = number * 10 + (uint)(value - '0');
                    if (digits < 11) digits++;
                } else FinishPid();
            }
            FinishPid();
            for (int n = 0; n < generations.Length; n++)
                if (n < 64 ? (found.Low & (1UL << n)) != 0 : (found.High & (1UL << (n - 64))) != 0) yield return generations[n];
            void FinishPid() {
                if (digits > 0 && digits <= 10 && (!leadingZero || digits == 1) && number <= int.MaxValue && pids.TryGetValue((uint)number, out var hit)) found = Union(found, hit);
                digits = 0;
            }
        }
    }
}
