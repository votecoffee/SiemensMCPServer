using System;
using System.IO;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    // Domain-local one-use boundary. Peeking must end before the SDK can issue
    // a blocking read against the same inherited synchronous pipe handle.
    internal sealed class BootstrapObserverHandoffV2 : IDisposable
    {
        private IDisposable? observer;
        private bool consumed, drained, uncertain;
        internal bool ObserverActive => !drained;
        internal BootstrapObserverHandoffV2(IDisposable observer) { this.observer = observer ?? throw new ArgumentNullException(nameof(observer)); }
        internal int RunSdkOnce(Func<int> dispatch) {
            if (dispatch == null) throw new ArgumentNullException(nameof(dispatch));
            if (consumed) throw new InvalidOperationException("SDK handoff attempt is consumed."); consumed = true;
            Dispose();
            if (ObserverActive) throw new IOException("Bootstrap observer is not confirmed drained.");
            return dispatch();
        }
        public void Dispose() {
            consumed = true; // Cancellation/failure disposal cannot later start SDK work.
            if (uncertain) throw new IOException("Bootstrap observer drain is uncertain; no retry.");
            if (drained) return;
            var owned = observer; observer = null;
            try { owned!.Dispose(); drained = true; }
            catch { uncertain = true; throw; }
        }
    }
}
