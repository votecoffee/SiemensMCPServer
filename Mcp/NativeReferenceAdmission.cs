using System;

namespace SiemensMCPServer.Mcp
{
    // Access is serialized by NativeWorkAdmission. A charged memory budget may
    // outlive execution, but must not keep metadata maintenance fenced out.
    internal sealed class NativeReferenceAdmission
    {
        private IDisposable? writer;
        internal bool Held => writer != null;
        internal bool Drained { get; private set; }
        internal void Enter(Func<IDisposable?> acquire)
        {
            if (writer == null) writer = acquire();
            Drained = false; // Only after reacquiring the writer fence.
        }
        internal void Drain(bool allPrivateWorkersGone)
        {
            if (!allPrivateWorkersGone) return;
            writer?.Dispose(); writer = null;
            Drained = true;
        }
    }
}
