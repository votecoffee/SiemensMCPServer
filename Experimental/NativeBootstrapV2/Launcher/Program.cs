using System;
using SiemensMCPServer.Experimental.NativeBootstrapV2;

namespace SiemensMCPServer.NativeLauncher
{
    internal static class BootstrapProgramV2
    {
        public static int Main(string[] args) {
            try {
                if (args.Length != 0) throw new ArgumentException("Experimental V2 accepts no command-line options.");
                using var selection = new SelectionV2(AppDomain.CurrentDomain.BaseDirectory);
                using var bridge = new ClaimBridgeV2(selection);
                string entry = Selection.Safe(selection.Runtime, "SiemensMCPServer.Mcp.exe");
                var setup = new AppDomainSetup { ApplicationBase = selection.Runtime, ConfigurationFile = entry + ".config" };
                var domain = AppDomain.CreateDomain("Siemens isolated bootstrap ABI v2", null, setup);
                Environment.SetEnvironmentVariable("SIEMENS_MCP_MANAGEMENT_REGISTRY", Selection.Safe(selection.Root, "state/registry"));
                var backend = (BootstrapEntryPointV2)domain.CreateInstanceAndUnwrap("SiemensMCPServer.Mcp", BootstrapWireV2.BackendType);
                var result = backend.Run(bridge);
                // Managed return is not an observed process/native terminal.
                return result.Disposition == BootstrapDispositionV2.ManagedReturn && result.OwnClaimFinalized && !result.CleanupFailed ? result.ManagedReturnCode ?? 1 : 1;
                // Keep the domain until process teardown: the owning parent/Job
                // observers cannot safely be unloaded while this root is live.
            } catch (Exception ex) { Console.Error.WriteLine("Experimental bootstrap V2 refused: " + ex.GetType().Name + ": " + ex.Message); return 1; }
        }
    }
}
