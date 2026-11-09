using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.Hmi;
using Siemens.Engineering.Hmi.Screen;

namespace SiemensMCPServer.Mcp
{
    internal static class ClassicScreenImportNative
    {
        internal static void ValidateSingle(object composition, HmiTarget? hmi, string path, string directory, bool overwrite)
        {
            if (composition is ScreenComposition)
                Validate(hmi ?? throw new InvalidOperationException("Cannot identify the receiving Classic HMI."), new[] { ReadCandidate(directory, path) }, overwrite);
        }

        internal static void ValidateBundle(HmiTarget? hmi, string directory, TransferResource[] resources, bool overwrite)
        {
            if (hmi == null) return;
            var candidates = resources.Where(r => r.NativeType == ClassicScreenImportCheck.NativeType || ClassicScreenImportCheck.IsScreenDestination(r.ImportPath))
                .Select(r => ReadCandidate(TransferBundle.SafePath(directory, r.SourceDirectory), r.ImportPath)).ToArray();
            if (candidates.Length != 0) Validate(hmi, candidates, overwrite);
        }

        private static ClassicScreenIdentity ReadCandidate(string directory, string path)
        {
            if (!ClassicScreenImportCheck.IsScreenDestination(path))
                throw new InvalidOperationException("Classic screen import requires an exact screen composition destination.");
            var files = Directory.GetFiles(directory, "*.xml", SearchOption.TopDirectoryOnly);
            if (files.Length != 1) throw new InvalidDataException("Expected one Classic screen XML in " + directory);
            return ClassicScreenImportCheck.Read(files[0], path);
        }

        internal static string FolderPath(object folder)
        {
            var names = new Stack<string>();
            object current = folder;
            while (current is ScreenUserFolder child) {
                if (names.Count == 64) throw new InvalidOperationException("Classic screen folder depth exceeds the inspection limit.");
                names.Push(child.Name);
                current = ((IEngineeringObject)child).Parent;
            }
            if (!(current is ScreenSystemFolder)) throw new InvalidOperationException("Cannot identify the receiving Classic screen folder.");
            return names.Aggregate(ClassicScreenImportCheck.Root, ClassicScreenImportCheck.ChildFolder);
        }

        internal static void Validate(HmiTarget hmi, IEnumerable<ClassicScreenIdentity> candidates, bool overwrite)
        {
            var receiving = new List<ClassicScreenIdentity>();
            var root = hmi.ScreenFolder;
            int folders = 0;
            Visit(root.Screens, root.Folders, ClassicScreenImportCheck.Root, 0);
            ClassicScreenImportCheck.RequireAvailable(candidates, receiving, overwrite);

            void Visit(ScreenComposition screens, ScreenUserFolderComposition children, string path, int depth)
            {
                if (++folders > 10000 || depth > 64) throw new InvalidOperationException("Classic receiving screen hierarchy exceeds the inspection limit.");
                foreach (Screen screen in screens) {
                    if (receiving.Count >= 20000) throw new InvalidOperationException("Classic receiving screen count exceeds the inspection limit.");
                    string name = screen.Name;
                    string destination = path + ClassicScreenImportCheck.Screens;
                    receiving.Add(new ClassicScreenIdentity(destination, name, ReadNumber(screen, destination, name), ""));
                }
                foreach (ScreenUserFolder child in children)
                    Visit(child.Screens, child.Folders, ClassicScreenImportCheck.ChildFolder(path, child.Name), depth + 1);
            }
        }

        private static long ReadNumber(Screen screen, string destination, string name)
        {
            var engineering = (IEngineeringObject)screen;
            var field = engineering.GetAttributeInfos().FirstOrDefault(a => a.Name == "Number" || a.Name == "ScreenNumber");
            if (field != null && long.TryParse(Convert.ToString(engineering.GetAttribute(field.Name), CultureInfo.InvariantCulture),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out long number) && number >= 0) return number;

            // V15.1 has no typed Number property. Some API/device combinations
            // expose it only in the read-only native export.
            using var stage = NativeXmlStage.Create("screen.xml");
            screen.Export(new FileInfo(stage.Report.NativePath), ExportOptions.WithDefaults);
            var identity = ClassicScreenImportCheck.Read(stage.Report.NativePath, destination);
            if (identity.Name == name && identity.Number.HasValue) return identity.Number.Value;
            throw new InvalidOperationException("Cannot verify the receiving Classic screen number for '" + name + "' at " + identity.ObjectPath + ".");
        }
    }
}
