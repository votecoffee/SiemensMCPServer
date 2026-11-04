using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SiemensMCPServer.Extensions;
using Xunit;

public class ExtensionFramePumpTests
{
    private sealed class Reader : TextReader
    {
        private readonly object sync = new(); private string? frame; private int index; private bool ended;
        internal readonly ManualResetEventSlim Waiting = new();
        internal void Supply(string value) { lock (sync) { Assert.Null(frame); frame = value; index = 0; Waiting.Reset(); Monitor.PulseAll(sync); } }
        internal void End() { lock (sync) { ended = true; Monitor.PulseAll(sync); } }
        public override int Read() { lock (sync) {
            while (frame == null && !ended) { Waiting.Set(); Monitor.Wait(sync); }
            if (frame == null) return -1;
            int value = frame[index++]; if (index == frame.Length) frame = null;
            return value;
        } }
    }
    private sealed class Writer : TextWriter
    {
        private int count; internal int Count => Volatile.Read(ref count); public override Encoding Encoding => Encoding.UTF8;
        public override void WriteLine(string? value) => Interlocked.Increment(ref count);
    }
    [Fact] public void DeliveredFramesAreCollectibleWhileTheSamePipeWaitsForItsNextRequest()
    {
        var reader = new Reader(); var writer = new Writer(); var weak = new List<WeakReference>(); Exception? failure = null;
        var thread = new Thread(() => { try { ExtensionFramePump.Run(reader, writer, request => {
            var response = new ExtensionResponse { Id = request.Id, Result = request.Input.Clone() };
            lock (weak) { weak.Add(new WeakReference(request)); weak.Add(new WeakReference(response)); }
            return response;
        }); } catch (Exception ex) { failure = ex; } });
        thread.Start();
        try {
            reader.Supply("\uFEFF{\"id\":1,\"operation\":\"fixture\",\"input\":{\"text\":\"ñ 😀\"}}\n");
            Assert.True(SpinWait.SpinUntil(() => writer.Count == 1 && reader.Waiting.IsSet, TimeSpan.FromSeconds(3)));
            Assert.True(SpinWait.SpinUntil(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); lock (weak) return weak.All(w => !w.IsAlive); }, TimeSpan.FromSeconds(3)));
            reader.Supply("{\"id\":2,\"operation\":\"fixture\",\"input\":{}}\n");
            Assert.True(SpinWait.SpinUntil(() => writer.Count == 2, TimeSpan.FromSeconds(3)));
        } finally { reader.End(); Assert.True(thread.Join(TimeSpan.FromSeconds(3))); reader.Waiting.Dispose(); }
        Assert.Null(failure);
    }
}
