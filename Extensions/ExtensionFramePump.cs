using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace SiemensMCPServer.Extensions
{
    internal static class ExtensionFramePump
    {
        internal static void Run(TextReader input, TextWriter output, Func<ExtensionRequest, ExtensionResponse> dispatch)
        {
            bool first = true;
            while (Next(input, output, dispatch, ref first)) { }
        }
        // Completed raw/decoded/encoded payloads leave the stack before the next
        // blocking read. Do not inline this into the long-lived framing loop.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Next(TextReader input, TextWriter output, Func<ExtensionRequest, ExtensionResponse> dispatch, ref bool first)
        {
            string? line = ExtensionWire.ReadLine(input);
            if (line == null) return false;
            if (first && line.StartsWith("\uFEFF", StringComparison.Ordinal)) line = line.Substring(1);
            first = false;
            var request = JsonSerializer.Deserialize<ExtensionRequest>(line, ExtensionWire.Options) ?? throw new InvalidDataException("Missing extension request.");
            var response = dispatch(request);
            output.WriteLine(ExtensionWire.Serialize(response)); output.Flush();
            return true;
        }
    }
}
