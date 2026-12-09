using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using JohnnyBravo.IasViewer.Core;

namespace JohnnyBravo.IasViewer.App
{
    public static class AppLog
    {
        public static string File;
        static readonly object Gate = new object();

        public static void Init()
        {
            foreach (var cand in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JohnnyBravoIASViewer", "logs"),
                                         Path.Combine(Path.GetTempPath(), "JohnnyBravoIASViewer") })
            {
                try
                {
                    Directory.CreateDirectory(cand);
                    File = Path.Combine(cand, "johnnybravo-iasviewer-" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
                    return;
                }
                catch { }
            }
        }

        public static void Write(string s)
        {
            string line = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + s;
            lock (Gate) { try { if (File != null) System.IO.File.AppendAllText(File, line + Environment.NewLine); } catch { } }
        }
    }

    public sealed class Settings
    {
        public string Lang, Theme = "auto", Folder, Mask = Loader.DefaultMask, Period = "7";
        public bool AutoUpdate = true, Live;
        public int Tab;
        static string Path_;

        public static Settings Load()
        {
            var s = new Settings();
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            bool portable = System.IO.File.Exists(Path.Combine(exeDir, "portable.txt"));
            Path_ = portable ? Path.Combine(exeDir, "settings.ini")
                             : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JohnnyBravoIASViewer", "settings.ini");
            try
            {
                string read = Path_;
                if (!portable && !System.IO.File.Exists(read))   // settings of 1.0.0 (stack42 name)
                    read = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "stack42IASViewer", "settings.ini");
                if (!System.IO.File.Exists(read)) return s;
                foreach (var l in System.IO.File.ReadAllLines(read))
                {
                    int i = l.IndexOf('='); if (i < 0) continue;
                    string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
                    if (k == "lang") s.Lang = v;
                    if (k == "theme") s.Theme = v;
                    if (k == "folder" && v.Length > 0) s.Folder = v;
                    if (k == "mask" && v.Length > 0) s.Mask = v;
                    if (k == "period" && v.Length > 0) s.Period = v;
                    if (k == "autoupdate") s.AutoUpdate = v != "0";
                    if (k == "live") s.Live = v == "1";
                    if (k == "tab") int.TryParse(v, out s.Tab);
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path_));
                System.IO.File.WriteAllLines(Path_, new[]
                {
                    "lang=" + Lang, "theme=" + Theme, "folder=" + Folder, "mask=" + Mask, "period=" + Period,
                    "autoupdate=" + (AutoUpdate ? 1 : 0), "live=" + (Live ? 1 : 0), "tab=" + Tab,
                });
            }
            catch { }
        }
    }

    public sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.P.Text : Palette.Blend(Theme.P.Muted, Theme.P.Field, 0.6);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle; var g = e.Graphics; Theme.Hq(g);
            using (var b = new SolidBrush(Theme.P.Blonde)) using (var path = Theme.Round(r, Theme.Sf(3))) g.FillPath(b, path);
            using (var pen = new Pen(Theme.P.BlondeInk, Theme.Sf(1.6f)))
                g.DrawLines(pen, new[] { new PointF(r.X + r.Width * 0.25f, r.Y + r.Height * 0.52f), new PointF(r.X + r.Width * 0.43f, r.Y + r.Height * 0.7f), new PointF(r.X + r.Width * 0.76f, r.Y + r.Height * 0.3f) });
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.P.Muted; base.OnRenderArrow(e); }
    }

    /// <summary>Menus in the palette colours.</summary>
    public sealed class MenuColors : ProfessionalColorTable
    {
        Palette P => Theme.P;
        public override Color ToolStripDropDownBackground => P.Field;
        public override Color ImageMarginGradientBegin => P.Field;
        public override Color ImageMarginGradientMiddle => P.Field;
        public override Color ImageMarginGradientEnd => P.Field;
        public override Color MenuBorder => P.Line;
        public override Color MenuItemBorder => P.BlondeWash;
        public override Color MenuItemSelected => P.BlondeWash;
        public override Color MenuItemSelectedGradientBegin => P.BlondeWash;
        public override Color MenuItemSelectedGradientEnd => P.BlondeWash;
        public override Color SeparatorDark => P.LineSoft;
        public override Color SeparatorLight => P.LineSoft;
        public override Color CheckBackground => P.Blonde;
        public override Color CheckSelectedBackground => P.Blonde;
        public override Color CheckPressedBackground => P.Blonde;
    }
}
