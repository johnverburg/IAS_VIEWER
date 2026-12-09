using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using JohnnyBravo.IasViewer.Core;

[assembly: AssemblyTitle("Johnny Bravo IAS Viewer")]
[assembly: AssemblyProduct("Johnny Bravo IAS Viewer")]
[assembly: AssemblyDescription("NPS / IAS RADIUS log viewer")]
[assembly: AssemblyCompany("John Verburg")]
[assembly: AssemblyCopyright("© 2026 John Verburg")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: AssemblyInformationalVersion("1.0.1")]

namespace JohnnyBravo.IasViewer.App
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            bool demo = args.Contains("--demo") || !windows;
            string shot = Arg(args, "--shot");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AppLog.Init();
            if (windows && Updater.HandOffLegacy()) return 0;
            Updater.CleanupOld();
            var settings = Settings.Load();
            I18n.Set(Arg(args, "--lang") ?? settings.Lang ?? I18n.DefaultLang());
            Theme.Init();
            Theme.SetMode(Arg(args, "--theme") ?? settings.Theme);
            if (Arg(args, "--folder") != null) settings.Folder = Arg(args, "--folder");
            AppLog.Write("Start " + Application.ProductVersion + (demo ? " (demo)" : "") + " on " + Environment.OSVersion.VersionString +
                         ", " + (Environment.Is64BitProcess ? "64" : "32") + "-bit CLR " + Environment.Version);

            Application.ThreadException += (s, e) => Crash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Crash(e.ExceptionObject as Exception);

            var form = new MainForm(demo, settings);
            if (shot != null)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(0, 0);
                string dialog = Arg(args, "--dialog"), tab = Arg(args, "--tab");
                form.Shown += (s, e) =>
                {
                    var t = new Timer { Interval = 1500 };
                    t.Tick += (o, x) =>
                    {
                        t.Stop();
                        if (tab != null) form.SelectTab(int.Parse(tab));
                        form.SelectRow(3);
                        if (dialog != null)
                        {
                            var dlg = form.MakeDialog(dialog);
                            if (dlg != null) { dlg.StartPosition = FormStartPosition.Manual; dlg.Location = new Point(120, 90); dlg.Show(form); }
                        }
                    };
                    t.Start();
                };
            }
            Application.Run(form);
            return 0;
        }

        static string Arg(string[] a, string name)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static void Crash(Exception ex)
        {
            AppLog.Write("CRASH: " + ex);
            try { MessageDialog.Info(null, I18n.T("err"), ex?.Message ?? "?"); } catch { }
        }
    }
}
