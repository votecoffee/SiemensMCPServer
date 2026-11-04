using System;
using System.Linq;

namespace SiemensMCPServer
{
    internal static class NativeHandleFailure
    {
        internal static bool InvalidatesAttachment(Exception error)
        {
            if (error is AggregateException aggregate && aggregate.InnerExceptions.Any(InvalidatesAttachment)) return true;
            string name = error.GetType().Name;
            if (name == "EngineeringObjectDisposedException" || name == "InvalidComObjectException"
                || name == "ObjectDisposedException" && (error.GetType().Namespace ?? "").StartsWith("Siemens.Engineering", StringComparison.Ordinal)
                || error.HResult == unchecked((int)0x80010108) || error.HResult == unchecked((int)0x800706BA)) return true;
            return error.InnerException != null && InvalidatesAttachment(error.InnerException);
        }
        internal static T Run<T>(Func<T> operation, Action<Exception> invalidate)
        {
            try { return operation(); }
            catch (Exception error) {
                if (InvalidatesAttachment(error)) {
                    try { invalidate(error); }
                    catch (Exception cleanup) { error.Data["attachmentInvalidationCleanupError"] = cleanup.GetType().FullName + ": " + cleanup.Message; }
                }
                throw; // preserve the original native failure, even if detach fails
            }
        }
    }
}
