// Render the real detached desktop form for documentation. No TIA process
// discovery, native attachment, mock project data, or desktop input is used.
// Compile with the .NET Framework csc and System.Windows.Forms/System.Drawing.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal static class CaptureDesktop
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("GUI executable, API version and new output PNG are required.");
        string executable = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[2]);
        if (File.Exists(output)) throw new IOException("Choose a new screenshot path.");
        string directory = Path.GetDirectoryName(executable);
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string dependency = Path.Combine(directory, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var assembly = Assembly.LoadFrom(executable);
        assembly.GetType("SiemensMCPServer.TiaPortalAssemblyResolver", true).GetMethod("Initialize").Invoke(null, new object[] { args[1] });
        var storeType = assembly.GetType("SiemensMCPServer.SafeguardStore", true);
        object store = Activator.CreateInstance(storeType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { Path.Combine(Path.GetDirectoryName(output), "capture-settings.json") }, null);
        var formType = assembly.GetType("SiemensMCPServer.MainForm", true);
        using (var form = (Form)Activator.CreateInstance(formType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { false, store }, null)) {
            form.Icon = Icon.ExtractAssociatedIcon(executable);
            form.ShowInTaskbar = false;
            form.Show();
            Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height)) {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save(output, ImageFormat.Png);
            }
            form.Close();
        }
        return 0;
    }
}
