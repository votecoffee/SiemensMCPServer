namespace SiemensMCPServer.Mcp
{
    // DTO needed by the unchanged linked NativeIndexWindows.QueryScope helper.
    // This launcher never supplies legacy coverage or calls that helper.
    internal sealed class LegacyWriterObservation
    {
        internal bool Complete;
        internal bool Present;
        internal long CreationLowerBound;
        internal int PrecisionTicks;
        internal int Session;
        internal string Sid = "";
    }
}
