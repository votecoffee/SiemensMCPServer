using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SiemensMCPServer.Mcp
{
    // Four reads may overlap; ordered validation and every decision stay on the
    // caller. Each lane owns a separate retained directory scope. Mutable scope
    // dictionaries are never shared across simultaneous readers.
    internal sealed class NativeReferenceReader : IDisposable
    {
        internal const int Readers = 4;
        internal const int MaximumFileBytes = 8 * 1024 * 1024;
        // Four lane results plus the currently yielded record, never a full-scan
        // content cache or an unbounded task queue.
        internal const int MaximumBufferedBytes = (Readers + 1) * MaximumFileBytes;
        private readonly NativeIndexWindows.DirectoryScope?[] directories = new NativeIndexWindows.DirectoryScope?[Readers];
        private int active;
        internal sealed class Record {
            internal string Path = "";
            internal byte[] Bytes = Array.Empty<byte>();
            internal NativeIndexWindows.Snapshot Metadata = new NativeIndexWindows.Snapshot();
        }
        internal sealed class AttributeRecord { internal string Path = ""; internal FileAttributes Attributes; }
        internal NativeReferenceReader(string root) {
            try { for (int lane = 0; lane < Readers; lane++) directories[lane] = new NativeIndexWindows.DirectoryScope(root); }
            catch { Dispose(); throw; }
        }
        internal IEnumerable<AttributeRecord> Attributes(string[] paths, Action deadline) {
            if (paths.Length > 16384) throw new IOException("Reference directory bound exceeded.");
            return Prefetch(paths, deadline, (path, lane) => new AttributeRecord { Path = path, Attributes = directories[lane]!.Attributes(path) });
        }
        internal IEnumerable<Record> Read(string[] sortedPaths, Action deadline) => ReadFiles(sortedPaths, deadline, readAhead: false);
        internal IEnumerable<Record> ReadAhead(string[] sortedPaths, Action deadline) => ReadFiles(sortedPaths, deadline, readAhead: true);
        private IEnumerable<Record> ReadFiles(string[] sortedPaths, Action deadline, bool readAhead) {
            if (sortedPaths.Length > 4096) throw new IOException("Reference file bound exceeded.");
            return Prefetch(sortedPaths, deadline, (path, lane) => {
                using var file = new NativeIndexWindows.FileLease(path, directories: directories[lane]);
                byte[] bytes = file.Read(MaximumFileBytes, out var metadata);
                return new Record { Path = path, Bytes = bytes, Metadata = metadata };
            }, readAhead ? (Func<Record, int>)(record => record.Bytes.Length) : null);
        }
        internal static IEnumerable<Record> Read(string root, string[] sortedPaths, Action deadline) {
            using var reader = new NativeReferenceReader(root);
            foreach (var record in reader.Read(sortedPaths, deadline)) yield return record;
        }
        private IEnumerable<T> Prefetch<T>(string[] paths, Action deadline, Func<string, int, T> read, Func<T, int>? bufferedBytes = null) {
            if (Interlocked.CompareExchange(ref active, 1, 0) != 0) throw new IOException("Reference reader already has an active bounded pass.");
            using var stop = new CancellationTokenSource();
            var pending = new Task<T>?[Readers];
            int previousBytes = 0;
            try {
                for (int lane = 0; lane < Readers && lane < paths.Length; lane++) pending[lane] = Start(lane, lane);
                for (int index = 0; index < paths.Length; index++) {
                    deadline(); int lane = index % Readers;
                    T record = pending[lane]!.GetAwaiter().GetResult(); pending[lane] = null;
                    deadline();
                    int next = index + Readers;
                    // The consumer may still hold its previous record until
                    // MoveNext returns. Budget that pair as one maximum-size
                    // file before refilling the fourth lane ahead of the yield.
                    int bytes = bufferedBytes?.Invoke(record) ?? 0;
                    bool refillAhead = bufferedBytes != null && bytes <= MaximumFileBytes - previousBytes;
                    previousBytes = bytes;
                    if (refillAhead && next < paths.Length) pending[lane] = Start(lane, next);
                    yield return record;
                    if (!refillAhead && next < paths.Length) { deadline(); pending[lane] = Start(lane, next); }
                }
            } finally {
                stop.Cancel();
                // Join original reads before releasing any parent scope or
                // caller fence. Never turn an unconsumed fault into acceptance.
                foreach (var task in pending) if (task != null) { try { task.GetAwaiter().GetResult(); } catch { } }
                Volatile.Write(ref active, 0);
            }
            Task<T> Start(int lane, int index) => Task.Run(() => {
                stop.Token.ThrowIfCancellationRequested(); deadline();
                T value = read(paths[index], lane); deadline(); return value;
            });
        }
        public void Dispose() { foreach (var scope in directories) scope?.Dispose(); }
    }
}
