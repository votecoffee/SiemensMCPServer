using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SiemensMCPServer.Mcp
{
    internal sealed class ClassicScreenIdentity
    {
        internal ClassicScreenIdentity(string destination, string name, long? number, string source)
        { Destination = destination; Name = name; Number = number; Source = source; }

        internal string Destination { get; }
        internal string Name { get; }
        internal long? Number { get; }
        internal string Source { get; }
        internal string ObjectPath => Destination + "/n:" + Uri.EscapeDataString(Name);
    }

    internal static class ClassicScreenImportCheck
    {
        internal const string NativeType = "Siemens.Engineering.Hmi.Screen.Screen";
        internal const string Root = "p:ScreenFolder";
        internal const string Screens = "/p:Screens";
        internal static string ChildFolder(string parent, string name) => parent + "/p:Folders/n:" + Uri.EscapeDataString(name);
        internal static bool IsScreenDestination(string path) => path.StartsWith(Root + "/", StringComparison.Ordinal) && path.EndsWith(Screens, StringComparison.Ordinal);

        internal static ClassicScreenIdentity Read(string file, string destination)
        {
            using var stream = File.OpenRead(file);
            return Read(stream, destination, file);
        }

        internal static ClassicScreenIdentity Read(Stream stream, string destination, string source)
        {
            if (stream.Length > 64 * 1024 * 1024) throw new InvalidDataException("Screen XML exceeds the transfer limit.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var document = TransferFiles.Xml(NativeXmlValidation.Read(bytes.ToArray()));
            var screen = document.Root?.Name == "Document"
                ? document.Root.Elements().Where(e => e.Name != "Engineering" && e.Name != "DocumentInfo").SingleOrDefault()
                : null;
            if (screen?.Name != "Hmi.Screen.Screen") throw new InvalidDataException("Expected one native Classic screen in " + source);
            var attributes = screen.Elements("AttributeList").SingleOrDefault();
            string? name = attributes?.Elements("Name").SingleOrDefault()?.Value;
            if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("Missing native screen Name in " + source);
            var field = attributes!.Elements("Number").SingleOrDefault();
            long? number = null;
            if (field != null) {
                if (!long.TryParse(field.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) || parsed < 0)
                    throw new InvalidDataException("Invalid native screen Number in " + source);
                number = parsed;
            }
            return new ClassicScreenIdentity(destination, name!, number, source);
        }

        internal static void RequireAvailable(IEnumerable<ClassicScreenIdentity> candidates, IEnumerable<ClassicScreenIdentity> receiving, bool overwrite)
        {
            var numbers = new Dictionary<long, ClassicScreenIdentity>();
            var names = new Dictionary<string, ClassicScreenIdentity>(StringComparer.OrdinalIgnoreCase);
            var incomingNumbers = new Dictionary<long, ClassicScreenIdentity>();
            var incomingNames = new Dictionary<string, ClassicScreenIdentity>(StringComparer.OrdinalIgnoreCase);
            foreach (var existing in receiving) {
                if (existing.Number.HasValue && numbers.ContainsKey(existing.Number.Value) || names.ContainsKey(existing.ObjectPath))
                    throw new InvalidOperationException("Receiving screen inventory has ambiguous identities at " + existing.ObjectPath + ".");
                if (existing.Number.HasValue) numbers.Add(existing.Number.Value, existing);
                names.Add(existing.ObjectPath, existing);
            }
            foreach (var candidate in candidates) {
                if (candidate.Number is long number) {
                    if (numbers.TryGetValue(number, out var owner) && (!overwrite || owner.ObjectPath != candidate.ObjectPath))
                        throw new InvalidOperationException($"Classic screen import blocked before native dispatch. Number {number} for '{candidate.Name}' ({candidate.ObjectPath}) is already owned by '{owner.Name}' ({owner.ObjectPath}). Choose an available number or review a separate deletion of the existing screen, then preflight again. Source: {candidate.Source}");
                    if (incomingNumbers.TryGetValue(number, out var other))
                        throw new InvalidOperationException($"Classic screen import blocked before native dispatch. Incoming screens '{other.Name}' ({other.ObjectPath}) and '{candidate.Name}' ({candidate.ObjectPath}) both request number {number}.");
                    incomingNumbers.Add(number, candidate);
                }
                if (names.TryGetValue(candidate.ObjectPath, out var existing) && (!overwrite || existing.ObjectPath != candidate.ObjectPath))
                    throw new InvalidOperationException($"Classic screen import blocked before native dispatch. '{candidate.Name}' conflicts with existing '{existing.Name}' at {existing.ObjectPath}. Use an exact name and destination with Overwrite, or select a different name.");
                if (incomingNames.ContainsKey(candidate.ObjectPath))
                    throw new InvalidOperationException("Classic screen import blocked before native dispatch. Duplicate incoming screen destination " + candidate.ObjectPath + ".");
                incomingNames.Add(candidate.ObjectPath, candidate);
            }
            if (incomingNumbers.Count != 0 && incomingNumbers.Count != incomingNames.Count)
                throw new InvalidOperationException("Classic screen import blocked before native dispatch. The batch mixes explicit and TIA-assigned numbers. Supply explicit numbers or import the unnumbered screens separately.");
        }
    }
}
