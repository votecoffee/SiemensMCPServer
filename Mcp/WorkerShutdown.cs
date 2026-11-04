using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace SiemensMCPServer.Mcp
{
    // Only an already authorized worker supplies terminate. An unbound launch
    // supplies null and must never gain process-control permission here.
    internal static class WorkerShutdown
    {
        internal static void Run(Action closeInput, Func<bool> waitForExit, Action? terminate, bool force,
            Action drainErrors, Func<bool> observeExit, Action<bool> publish, Action disposeProcess, Action<bool> releasePayload,
            Action? closeOutput = null, Action? closeError = null)
        {
            var failures = new List<Exception>();
            void Attempt(Action action) { try { action(); } catch (Exception ex) { failures.Add(ex); } }
            bool Observed(Func<bool> action) { try { return action(); } catch (Exception ex) { failures.Add(ex); return false; } }
            // A timed-out worker can be blocked on stdin; authorized termination
            // must precede closing/flushing that pipe in the force path.
            if (force && terminate != null) Attempt(terminate);
            Attempt(closeInput);
            bool exited = Observed(waitForExit);
            if (!exited && terminate != null) {
                Attempt(terminate);
                exited = Observed(waitForExit);
            }
            Attempt(drainErrors);
            // A failed later query cannot erase an original successful wait.
            exited = Observed(observeExit) || exited;
            if (closeOutput != null) Attempt(closeOutput);
            if (closeError != null) Attempt(closeError);
            Attempt(() => publish(exited));
            Attempt(disposeProcess);
            Attempt(() => releasePayload(exited));
            Throw(failures);
        }
        internal static void Finish(Action disposeProcess, Action releasePayload, Exception original)
        {
            var failures = new List<Exception> { original };
            try { disposeProcess(); } catch (Exception ex) { failures.Add(ex); }
            try { releasePayload(); } catch (Exception ex) { failures.Add(ex); }
            Throw(failures);
        }
        private static void Throw(List<Exception> failures)
        {
            if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
            if (failures.Count != 0) throw new AggregateException("Worker cleanup errors; original outcomes and resource evidence retained.", failures);
        }
    }
}
