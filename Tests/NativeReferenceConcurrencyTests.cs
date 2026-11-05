using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeReferenceConcurrencyTests
{
    // Exercise the production scheduler with controlled read completions. This
    // creates no MCP connection, process, admission lease or native resource.
    private static IEnumerable<int> Read(NativeReferenceReader reader, int count, Func<string, int, int> read, Func<int, int>? bufferedBytes)
    {
        var method = typeof(NativeReferenceReader).GetMethod("Prefetch", BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(int));
        return (IEnumerable<int>)method.Invoke(reader, new object?[] { Enumerable.Range(0, count).Select(n => n.ToString()).ToArray(), (Action)(() => { }), read, bufferedBytes })!;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FourReadsOverlapButValidationStaysOrderedAndFailureJoinsOriginalReads(bool readAhead, bool largeRecords)
    {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "FourReaderControl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using var reader = new NativeReferenceReader(root);
        using var entered = new CountdownEvent(4);
        using var firstYield = new ManualResetEventSlim();
        using var consume = new ManualResetEventSlim();
        using var secondYield = new ManualResetEventSlim();
        using var consumeSecond = new ManualResetEventSlim();
        var gates = Enumerable.Range(0, 4).Select(_ => new ManualResetEventSlim()).ToArray();
        int active = 0, peak = 0, calls = 0;
        var laneActive = new int[4];
        var result = new List<int>();
        Func<int, int>? bufferedBytes = readAhead ? _ => largeRecords ? NativeReferenceReader.MaximumFileBytes : 1 : null;
        Task consumer = Task.Run(() => {
            foreach (int value in Read(reader, 8, (path, lane) => {
                int n = int.Parse(path);
                Assert.InRange(lane, 0, 3);
                Assert.Equal(1, Interlocked.Increment(ref laneActive[lane]));
                int current = Interlocked.Increment(ref active);
                int observed;
                do { observed = Volatile.Read(ref peak); if (observed >= current) break; } while (Interlocked.CompareExchange(ref peak, current, observed) != observed);
                Interlocked.Increment(ref calls);
                try {
                    if (n < 4) { entered.Signal(); Assert.True(gates[n].Wait(TimeSpan.FromSeconds(10))); }
                    return n;
                } finally { Interlocked.Decrement(ref active); Interlocked.Decrement(ref laneActive[lane]); }
            }, bufferedBytes)) {
                result.Add(value);
                if (result.Count == 1) { firstYield.Set(); Assert.True(consume.Wait(TimeSpan.FromSeconds(10))); }
                if (result.Count == 2) { secondYield.Set(); Assert.True(consumeSecond.Wait(TimeSpan.FromSeconds(10))); }
            }
        });
        try {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(3)), "Four independent reads must start before any completes.");
            gates[3].Set(); gates[2].Set(); gates[1].Set();
            Assert.False(firstYield.IsSet);
            gates[0].Set(); Assert.True(firstYield.Wait(TimeSpan.FromSeconds(3)));
            if (readAhead) Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref calls) == 5, TimeSpan.FromSeconds(3)));
            Assert.Equal(readAhead ? 5 : 4, Volatile.Read(ref calls)); // validation has not requested another record
            consume.Set();
            Assert.True(secondYield.Wait(TimeSpan.FromSeconds(3)));
            int secondExpected = readAhead && !largeRecords ? 6 : 5;
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref calls) == secondExpected, TimeSpan.FromSeconds(3)));
            Assert.Equal(secondExpected, Volatile.Read(ref calls)); // two large records delay the next refill
            consumeSecond.Set();
            await consumer.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(Enumerable.Range(0, 8), result);
            Assert.Equal(4, peak); Assert.Equal(0, active);
        } finally {
            foreach (var gate in gates) gate.Set(); consume.Set(); consumeSecond.Set();
            try { await consumer.WaitAsync(TimeSpan.FromSeconds(5)); }
            finally { foreach (var gate in gates) gate.Dispose(); }
        }

        using var failingEntered = new CountdownEvent(4);
        using var fail = new ManualResetEventSlim();
        using var failureObserved = new ManualResetEventSlim();
        using var releaseOriginals = new ManualResetEventSlim();
        int originalReads = 0;
        Task<int[]> failing = Task.Run(() => Read(reader, 4, (path, lane) => {
            int n = int.Parse(path); Interlocked.Increment(ref originalReads); failingEntered.Signal();
            try {
                if (n < 2) { Assert.True(fail.Wait(TimeSpan.FromSeconds(10))); if (n == 1) { failureObserved.Set(); throw new IOException("controlled original read failure"); } }
                else Assert.True(releaseOriginals.Wait(TimeSpan.FromSeconds(10)));
                return n;
            } finally { Interlocked.Decrement(ref originalReads); }
        }, bufferedBytes).ToArray());
        try {
            Assert.True(failingEntered.Wait(TimeSpan.FromSeconds(3)));
            fail.Set(); Assert.True(failureObserved.Wait(TimeSpan.FromSeconds(3)));
            Assert.False(failing.IsCompleted); // disposal must still join the two blocked originals
            releaseOriginals.Set();
            var error = await Assert.ThrowsAsync<IOException>(() => failing.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal("controlled original read failure", error.Message); Assert.Equal(0, originalReads);
        } finally {
            fail.Set(); releaseOriginals.Set();
            try { await failing.WaitAsync(TimeSpan.FromSeconds(5)); } catch (IOException) { }
        }
        Console.WriteLine(JsonSerializer.Serialize(new { state = "four-reader-order-backpressure-and-failure-join-passed", maximumOverlappingReads = peak, orderedRecords = result.Count, originalReadsAtReturn = originalReads, rawBufferBoundBytes = NativeReferenceReader.MaximumBufferedBytes, processCalls = 0, nativeCalls = 0 }));
    }
}
