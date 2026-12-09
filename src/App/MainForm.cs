using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using JohnnyBravo.IasViewer.Core;

namespace JohnnyBravo.IasViewer.App
{
    public sealed class MainForm : Form
    {
        readonly bool _demo;
        readonly Settings _set;
        LoadResult _data;
        CancellationTokenSource _cts;
        bool _loading, _reloadQueued;
        DateTime _loadedAt;

        readonly Pane _header = new Pane { Dock = DockStyle.Top, LineBottom = true };
        readonly ProgressStrip _strip = new ProgressStrip { Dock = DockStyle.Top };
        readonly Tabs _tabs = new Tabs { Dock = DockStyle.Top };
        readonly Pane _status = new Pane { Dock = DockStyle.Bottom, LineTop = true };
        readonly Panel _body = new Panel { Dock = DockStyle.Fill };
        readonly Grid _gRec = new Grid { Dock = DockStyle.Fill }, _gCon = new Grid { Dock = DockStyle.Fill }, _gRej = new Grid { Dock = DockStyle.Fill };
        Grid[] Grids => new[] { _gRec, _gCon, _gRej };
        Grid Active => Grids[_tabs.Active];

        readonly Label _title = new Label(), _statusText = new Label(), _statusRight = new Label();
        readonly Pill _upd = new Pill(), _mode = new Pill(), _lang = new Pill { Arrow = true }, _theme = new Pill { Arrow = true };
        readonly FlatButton _bFolder = new FlatButton(), _bLoad = new FlatButton { Primary = true }, _bLive = new FlatButton(),
                            _bExport = new FlatButton(), _bMore = new FlatButton { ShowArrow = true };
        readonly FieldBox _folder = FieldBox.Input(""), _mask = FieldBox.Input(""), _search = FieldBox.Input("");
        readonly FieldBox _period = FieldBox.Combo("x");
        readonly Caption _cFolder = new Caption(""), _cMask = new Caption(""), _cPeriod = new Caption("");
        readonly ContextMenuStrip _ctx = new ContextMenuStrip(), _moreMenu = new ContextMenuStrip();
        readonly ToolTip _tip = new ToolTip();
        readonly Logo _logo = new Logo();
        readonly System.Windows.Forms.Timer _live = new System.Windows.Forms.Timer { Interval = 15000 };
        readonly System.Windows.Forms.Timer _searchDelay = new System.Windows.Forms.Timer { Interval = 250 };
        static readonly string[] Periods = { "today", "7", "30", "90", "all" };

        TextBox FolderBox => (TextBox)_folder.Inner;
        TextBox MaskBox => (TextBox)_mask.Inner;
        TextBox SearchBox => (TextBox)_search.Inner;
        ComboBox PeriodBox => (ComboBox)_period.Inner;

        public MainForm(bool demo, Settings s)
        {
            _demo = demo; _set = s;
            Text = "Johnny Bravo IAS Viewer";
            Font = Theme.Ui;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(Theme.S(900), Theme.S(560));
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Theme.S(1360), wa.Width), Math.Min(Theme.S(820), wa.Height));
            StartPosition = FormStartPosition.CenterScreen;
            if (wa.Width < Theme.S(1100) || wa.Height < Theme.S(700)) WindowState = FormWindowState.Maximized;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            KeyPreview = true;

            BuildHeader();
            BuildStatus();
            BuildGrids();
            _tabs.Labels.AddRange(new[] { "", "", "" });
            _tabs.Active = Math.Max(0, Math.Min(2, _set.Tab));
            _tabs.Changed += () => { ShowTab(); _set.Tab = _tabs.Active; _set.Save(); };

            _body.Controls.AddRange(Grids);
            Controls.Add(_body);
            Controls.Add(_tabs);
            Controls.Add(_strip);
            Controls.Add(_status);
            Controls.Add(_header);

            FolderBox.Text = _demo ? Demo.Create(DateTime.Now) : (_set.Folder ?? Loader.ConfiguredFolder());
            MaskBox.Text = _set.Mask;
            _ctx.Renderer = _moreMenu.Renderer = new MenuRenderer();
            _ctx.Opening += (o, e) => FillContext();
            _moreMenu.Opening += (o, e) => FillMore();
            _live.Tick += (o, e) => { if (!_loading && !AnyModal()) Reload(true); };
            _searchDelay.Tick += (o, e) => { _searchDelay.Stop(); ApplySearch(); };

            Theme.Changed += Restyle;
            I18n.Changed += Relabel;
            Relabel();
            Restyle();
            ShowTab();
        }

        static bool AnyModal() => Application.OpenForms.Cast<Form>().Any(f => f.Modal);

        // ------------------------------------------------------------------ layout

        void BuildHeader()
        {
            _header.Height = Theme.S(40 + 62);
            _logo.Location = new Point(Theme.S(14), Theme.S(9)); _logo.Size = new Size(Theme.S(22), Theme.S(22));
            _title.AutoSize = true; _title.Font = Theme.Title; _title.Location = new Point(Theme.S(42), Theme.S(11)); _title.BackColor = Color.Transparent;
            _mode.Visible = _demo;
            _header.Controls.AddRange(new Control[] { _logo, _title, _mode, _upd, _lang, _theme });
            _upd.Click += (o, e) => { if (_release != null) ShowUpdate(); else CheckUpdate(true); };
            _lang.Click += (o, e) => PopLang();
            _theme.Click += (o, e) => PopTheme();

            foreach (var c in new Control[] { _cFolder, _cMask, _cPeriod, _bFolder, _folder, _mask, _period, _bLoad, _bLive, _search, _bExport, _bMore })
                _header.Controls.Add(c);
            _bFolder.Click += (o, e) => PickFolder();
            _bLoad.Click += (o, e) => Reload(false);
            _bLive.Click += (o, e) => { _set.Live = !_set.Live; _set.Save(); UpdateLive(); };
            _bExport.Click += (o, e) => Export();
            _bMore.Click += (o, e) => _moreMenu.Show(_bMore, new Point(0, _bMore.Height + Theme.S(2)));
            FolderBox.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(false); } };
            MaskBox.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reload(false); } };
            SearchBox.TextChanged += (o, e) => { _searchDelay.Stop(); _searchDelay.Start(); };
            SearchBox.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Escape) { SearchBox.Text = ""; e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _searchDelay.Stop(); ApplySearch(); }
                if (e.KeyCode == Keys.Down) { Active.Focus(); if (Active.SelectedIndex < 0) Active.Select(0); e.SuppressKeyPress = true; }
            };
            PeriodBox.SelectionChangeCommitted += (o, e) => { _set.Period = Periods[Math.Max(0, PeriodBox.SelectedIndex)]; _set.Save(); Reload(false); };
            _header.Resize += (o, e) => LayoutHeader();
        }

        void LayoutHeader()
        {
            int r = _header.Width - Theme.S(14);
            _lang.Fit(); _theme.Fit(); _upd.Fit(); _mode.Fit();
            _lang.Location = new Point(r - _lang.Width, Theme.S(8)); r = _lang.Left - Theme.S(8);
            _theme.Location = new Point(r - _theme.Width, Theme.S(8)); r = _theme.Left - Theme.S(8);
            _upd.Location = new Point(r - _upd.Width, Theme.S(8));
            _mode.Location = new Point(_title.Right + Theme.S(12), Theme.S(8));

            int capY = Theme.S(42), y = Theme.S(60);
            int x = Theme.S(14);
            _bFolder.Fit(); _bLoad.Fit(); _bLive.Fit(); _bExport.Fit(); _bMore.Fit();
            int rightBlock = _bExport.Width + _bMore.Width + Theme.S(8);
            int searchW = Math.Max(Theme.S(160), Math.Min(Theme.S(280), _header.Width / 5));
            int fixedW = _bFolder.Width + Theme.S(110) + Theme.S(170) + _bLoad.Width + _bLive.Width + searchW + rightBlock + Theme.S(14 * 2 + 8 * 7 + 12);
            int folderW = Math.Max(Theme.S(180), _header.Width - fixedW);

            _cFolder.Location = new Point(x, capY);
            _folder.SetBounds(x, y, folderW, Theme.S(28)); x = _folder.Right + Theme.S(6);
            _bFolder.Location = new Point(x, y); x = _bFolder.Right + Theme.S(10);
            _cMask.Location = new Point(x, capY);
            _mask.SetBounds(x, y, Theme.S(110), Theme.S(28)); x = _mask.Right + Theme.S(8);
            _cPeriod.Location = new Point(x, capY);
            _period.SetBounds(x, y, Theme.S(170), Theme.S(28)); x = _period.Right + Theme.S(8);
            _bLoad.Location = new Point(x, y); x = _bLoad.Right + Theme.S(8);
            _bLive.Location = new Point(x, y); x = _bLive.Right + Theme.S(12);

            int rx = _header.Width - Theme.S(14);
            _bMore.Location = new Point(rx - _bMore.Width, y); rx = _bMore.Left - Theme.S(8);
            _bExport.Location = new Point(rx - _bExport.Width, y); rx = _bExport.Left - Theme.S(8);
            _search.SetBounds(Math.Max(x, rx - searchW), y, Math.Min(searchW, rx - x), Theme.S(28));
        }

        void BuildStatus()
        {
            _status.Height = Theme.S(26);
            foreach (var l in new[] { _statusText, _statusRight })
            {
                l.Font = Theme.Small; l.AutoSize = false; l.AutoEllipsis = true; l.BackColor = Color.Transparent;
            }
            _statusText.Dock = DockStyle.Fill; _statusText.TextAlign = ContentAlignment.MiddleLeft; _statusText.Padding = new Padding(Theme.S(12), 0, 0, 0);
            _statusRight.Dock = DockStyle.Right; _statusRight.Width = Theme.S(360); _statusRight.TextAlign = ContentAlignment.MiddleRight; _statusRight.Padding = new Padding(0, 0, Theme.S(12), 0);
            _status.Controls.Add(_statusText); _status.Controls.Add(_statusRight);
        }

        // ------------------------------------------------------------------ columns

        static readonly CultureInfo Cur = CultureInfo.CurrentCulture;
        static string Ts(DateTime t) => t == DateTime.MinValue ? "" : t.ToString("G", Cur);
        static string Num(long v) => v < 0 ? "" : v.ToString("N0", Cur);
        static string Dur(TimeSpan d) => ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + d.ToString("\\:mm\\:ss", CultureInfo.InvariantCulture);

        static string PacketText(IasRecord r)
        {
            if (r.PacketType == 4 && r.AcctStatus > 0) return "Accounting " + Lookup.StatusName(r.AcctStatus);
            return Lookup.PacketName(r.PacketType);
        }

        static Color? PacketDot(IasRecord r)
        {
            var p = Theme.P;
            switch (r.PacketType)
            {
                case 2: return p.Up;
                case 3: return p.Down;
                case 4: case 5: return p.Blonde;
                default: return p.Muted;
            }
        }

        static string ConnectRequest(Connect c) => c.Responded ? Lookup.ReasonName(c.Reason < 0 ? 0 : c.Reason) : I18n.T("no_response");
        static string ConnectResult(Connect c)
        {
            if (c.Responded && !c.Accepted) return I18n.T("rejected");
            if (c.HasSession && !c.Stopped) return I18n.T("active");
            if (c.Stopped && c.TerminateCause > 0) return Lookup.TerminateName(c.TerminateCause);
            return I18n.T("unknown");
        }
        static bool Live(Connect c) => c.HasSession && !c.Stopped;
        static Color? ConnectDot(Connect c)
        {
            var p = Theme.P;
            if (!c.Responded) return p.Muted;
            if (!c.Accepted) return p.Down;
            if (c.HasSession && !c.Stopped) return p.Blonde;
            return p.Up;
        }

        void BuildGrids()
        {
            Func<object, IasRecord> R = o => (IasRecord)o;
            Func<object, Connect> C = o => (Connect)o;
            Func<Color?> downInk = () => Theme.P.Down;

            _gRec.Columns.AddRange(new[]
            {
                new Column { Key = "c_time", W = 150, Text = o => Ts(R(o).Time), Sort = o => R(o).Time },
                new Column { Key = "c_type", W = 170, Text = o => PacketText(R(o)), Dot = o => PacketDot(R(o)) },
                new Column { Key = "c_user", W = 210, Text = o => R(o).Who },
                new Column { Key = "c_client", W = 140, Text = o => R(o).ClientName },
                new Column { Key = "c_clientip", W = 110, Text = o => R(o).ClientIp.Length > 0 ? R(o).ClientIp : R(o).NasIp, Mono = true },
                new Column { Key = "c_calling", W = 150, Text = o => R(o).CallingStation, Mono = true },
                new Column { Key = "c_userip", W = 110, Text = o => R(o).FramedIp, Mono = true },
                new Column { Key = "c_auth", W = 100, Text = o => Lookup.AuthName(R(o).AuthType) },
                new Column { Key = "c_policy", W = 190, Text = o => R(o).Policy },
                new Column { Key = "c_reason", W = 190, Text = o => R(o).Reason < 0 ? "" : Lookup.ReasonName(R(o).Reason), Sort = o => R(o).Reason,
                             Ink = o => R(o).Reason > 0 ? downInk() : (Color?)null },
                new Column { Key = "c_server", W = 100, Text = o => R(o).Server },
                new Column { Key = "c_file", W = 150, Text = o => R(o).File + ":" + R(o).Line, Sort = o => R(o).File + ":" + R(o).Line.ToString("D9") },
            });
            _gCon.Columns.AddRange(new[]
            {
                new Column { Key = "c_start", W = 150, Text = o => Ts(C(o).Start), Sort = o => C(o).Start },
                new Column { Key = "c_user", W = 210, Text = o => C(o).User, Dot = o => ConnectDot(C(o)) },
                new Column { Key = "c_stop", W = 150, Text = o => Live(C(o)) ? "" : Ts(C(o).Stop), Sort = o => Live(C(o)) ? DateTime.MaxValue : C(o).Stop },
                new Column { Key = "c_duration", W = 80, Right = true, Text = o => Live(C(o)) ? "" : Dur(C(o).Duration), Sort = o => C(o).Duration },
                new Column { Key = "c_userip", W = 110, Text = o => C(o).FramedIp, Mono = true },
                new Column { Key = "c_out", W = 110, Right = true, Text = o => Num(C(o).OutOctets), Sort = o => C(o).OutOctets },
                new Column { Key = "c_in", W = 110, Right = true, Text = o => Num(C(o).InOctets), Sort = o => C(o).InOctets },
                new Column { Key = "c_request", W = 180, Text = o => ConnectRequest(C(o)), Ink = o => C(o).Responded && !C(o).Accepted ? downInk() : (Color?)null },
                new Column { Key = "c_result", W = 140, Text = o => ConnectResult(C(o)) },
                new Column { Key = "c_client", W = 140, Text = o => C(o).Client },
                new Column { Key = "c_calling", W = 150, Text = o => C(o).CallingStation, Mono = true },
                new Column { Key = "c_policy", W = 190, Text = o => C(o).Policy },
            });
            _gRej.Columns.AddRange(new[]
            {
                new Column { Key = "c_time", W = 150, Text = o => Ts(R(o).Time), Sort = o => R(o).Time },
                new Column { Key = "c_user", W = 210, Text = o => R(o).Who, Dot = o => Theme.P.Down },
                new Column { Key = "c_client", W = 140, Text = o => R(o).Client },
                new Column { Key = "c_calling", W = 150, Text = o => R(o).CallingStation, Mono = true },
                new Column { Key = "c_code", W = 60, Right = true, Text = o => R(o).Reason.ToString(CultureInfo.InvariantCulture), Sort = o => R(o).Reason },
                new Column { Key = "c_reason", W = 210, Text = o => Lookup.ReasonName(R(o).Reason), Ink = o => downInk() },
                new Column { Key = "c_explain", W = 420, Text = o => Lookup.ReasonText(R(o).Reason) },
                new Column { Key = "c_policy", W = 190, Text = o => R(o).Policy.Length > 0 ? R(o).Policy : R(o).ProxyPolicy },
                new Column { Key = "c_auth", W = 100, Text = o => Lookup.AuthName(R(o).AuthType) },
            });
            foreach (var g in Grids)
            {
                var grid = g;
                grid.SortBy(0, true);   // newest first
                grid.ItemActivated += () => ShowDetails(grid.Selected);
                grid.ContextRequested += pt => _ctx.Show(pt);
                grid.SelectionChanged += UpdateStatusRight;
            }
        }

        void ShowTab()
        {
            for (int i = 0; i < 3; i++) Grids[i].Visible = i == _tabs.Active;
            Active.BringToFront();
            UpdateStatusRight();
        }

        // ------------------------------------------------------------------ loading

        DateTime? From()
        {
            string p = _set.Period;
            if (p == "all") return null;
            if (p == "today") return DateTime.Today;
            int days; if (!int.TryParse(p, out days)) days = 7;
            return DateTime.Today.AddDays(-(days - 1));
        }

        void Reload(bool live)
        {
            if (_loading) { _cts?.Cancel(); _reloadQueued = !live; return; }
            string folder = FolderBox.Text.Trim(), mask = MaskBox.Text.Trim();
            if (mask.Length == 0) { mask = Loader.DefaultMask; MaskBox.Text = mask; }
            if (!Directory.Exists(Loader.Native(folder)))
            {
                SetStatus(I18n.F("err_nofolder", folder), true);
                if (!live) MessageDialog.Info(this, I18n.T("err"), I18n.F("err_nofolder", folder));
                return;
            }
            if (!_demo) { _set.Folder = folder; _set.Mask = mask; _set.Save(); }
            _loading = true; _bLoad.Enabled = false;
            if (!live) { _strip.Value = 0; SetStatus(I18n.T("loading"), false); }
            var cts = _cts = new CancellationTokenSource();
            DateTime? from = From();
            var sw = Stopwatch.StartNew();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                LoadResult res = null; Exception err = null;
                try
                {
                    res = Loader.Load(folder, mask, from, null, (f, name) =>
                    {
                        if (!live && IsHandleCreated) BeginInvoke((Action)(() => { _strip.Value = f; if (name.Length > 0) SetStatus(I18n.F("reading", name), false); }));
                    }, cts.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { err = ex; AppLog.Write("Load: " + ex); }
                if (!IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    _loading = false; _bLoad.Enabled = true; _strip.Value = 0;
                    if (err != null)
                    {
                        string msg = err is UnauthorizedAccessException ? I18n.F("err_access", folder) : err.Message;
                        SetStatus(msg, true);
                        if (!live) MessageDialog.Info(this, I18n.T("err"), msg);
                    }
                    else if (res != null) Show(res, live, sw.Elapsed);
                    if (_reloadQueued) { _reloadQueued = false; Reload(false); }
                }));
            });
        }

        void Show(LoadResult res, bool live, TimeSpan took)
        {
            bool same = live && _data != null;
            _data = res; _loadedAt = DateTime.Now;
            _gRec.SetData(res.Records.Cast<object>(), same);
            _gCon.SetData(res.Connects.Cast<object>(), same);
            _gRej.SetData(res.Records.Where(r => r.IsFailure).Cast<object>(), same);
            UpdateCounts();
            string text;
            if (res.Files.Count == 0) text = I18n.F("no_files", MaskBox.Text, FolderBox.Text);
            else
            {
                text = I18n.F("loaded", res.Files.Count, SizeText(res.Bytes), res.Records.Count.ToString("N0", Cur), took.TotalSeconds.ToString("0.0", Cur));
                if (res.Skipped > 0) text += " · " + I18n.F("skipped", res.Skipped.ToString("N0", Cur));
                if (res.Errors.Count > 0) text += " · " + string.Join("; ", res.Errors);
            }
            SetStatus(text, res.Errors.Count > 0);
            foreach (var g in Grids) g.EmptyText = res.Files.Count == 0 ? I18n.F("no_files", MaskBox.Text, FolderBox.Text) : I18n.T("empty");
            UpdateStatusRight();
        }

        void UpdateCounts()
        {
            _tabs.Counts.Clear();
            foreach (var g in Grids)
                _tabs.Counts.Add(_data == null ? "" : g.Filter.Length > 0 ? g.Rows.Count.ToString("N0", Cur) + " / " + g.Total.ToString("N0", Cur) : g.Total.ToString("N0", Cur));
            _tabs.RightText = _data?.First == null ? "" : Ts(_data.First.Value) + "  –  " + Ts(_data.Last.Value);
            _tabs.Invalidate();
        }

        void ApplySearch()
        {
            foreach (var g in Grids) g.Filter = SearchBox.Text;
            UpdateCounts();
        }

        static string SizeText(long b) =>
            b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0", Cur) + " GB" :
            b >= 1L << 20 ? (b / (double)(1L << 20)).ToString("0.0", Cur) + " MB" :
            (b / 1024.0).ToString("0", Cur) + " KB";

        void SetStatus(string s, bool error)
        {
            _statusText.Text = s ?? "";
            _statusText.ForeColor = error ? Theme.P.Down : Theme.P.Muted;
        }

        void UpdateStatusRight()
        {
            var parts = new List<string>();
            if (_set.Live) parts.Add(I18n.T("live_on") + (_loadedAt == DateTime.MinValue ? "" : " " + _loadedAt.ToString("T", Cur)));
            if (Active.Selected != null) parts.Add(I18n.F("row_of", (Active.SelectedIndex + 1).ToString("N0", Cur), Active.Rows.Count.ToString("N0", Cur)));
            _statusRight.Text = string.Join("  ·  ", parts);
        }

        void UpdateLive()
        {
            _live.Enabled = _set.Live;
            _bLive.Text = (_set.Live ? "● " : "") + I18n.T("b_live");
            _bLive.Primary = false;
            _bLive.Fit(); _bLive.Invalidate();
            LayoutHeader(); UpdateStatusRight();
        }

        // ------------------------------------------------------------------ actions

        void PickFolder()
        {
            using (var d = new FolderBrowserDialog { Description = I18n.T("pick_folder"), ShowNewFolderButton = false })
            {
                try { if (Directory.Exists(FolderBox.Text)) d.SelectedPath = FolderBox.Text; } catch { }
                if (d.ShowDialog(this) != DialogResult.OK) return;
                FolderBox.Text = d.SelectedPath;
                Reload(false);
            }
        }

        void Export()
        {
            var g = Active;
            if (g.Rows.Count == 0) { MessageDialog.Info(this, I18n.T("b_export"), I18n.T("empty")); return; }
            string[] names = { "records", "connects", "rejects" };
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "ias-" + names[_tabs.Active] + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string sep = Cur.TextInfo.ListSeparator == ";" ? ";" : ",";
                Func<string, string> q = s => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
                try
                {
                    using (var w = new StreamWriter(d.FileName, false, new UTF8Encoding(true)))
                    {
                        w.WriteLine(string.Join(sep, g.Columns.Select(c => q(I18n.T(c.Key)))));
                        foreach (var o in g.Rows) w.WriteLine(string.Join(sep, g.Columns.Select(c => q(c.Text(o)))));
                    }
                    SetStatus(I18n.F("exported", g.Rows.Count.ToString("N0", Cur), d.FileName), false);
                }
                catch (Exception ex) { MessageDialog.Info(this, I18n.T("err"), ex.Message); }
            }
        }

        void ShowDetails(object o)
        {
            if (o == null) return;
            using (var d = new DetailDialog(o)) d.ShowDialog(this);
        }

        void FilterOn(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            SearchBox.Text = value.IndexOf(' ') >= 0 ? value.Split(' ')[0] : value;
            _searchDelay.Stop(); ApplySearch();
        }

        void FillContext()
        {
            _ctx.Items.Clear();
            var o = Active.Selected;
            var r = o as IasRecord; var c = o as Connect;
            string user = r?.Who ?? c?.User, client = r?.Client ?? c?.Client, mac = r?.CallingStation ?? c?.CallingStation;
            Add(_ctx, "m_details", () => ShowDetails(o), o != null);
            Add(_ctx, "m_copy", () => Active.CopyRow(o), o != null);
            _ctx.Items.Add(new ToolStripSeparator());
            Add(_ctx, "m_f_user", () => FilterOn(user), !string.IsNullOrEmpty(user));
            Add(_ctx, "m_f_client", () => FilterOn(client), !string.IsNullOrEmpty(client));
            Add(_ctx, "m_f_mac", () => FilterOn(mac), !string.IsNullOrEmpty(mac));
            if (_tabs.Active != 0)
                Add(_ctx, "m_in_records", () => { _tabs.Active = 0; ShowTab(); _tabs.Invalidate(); FilterOn(user); }, !string.IsNullOrEmpty(user));
            Add(_ctx, "m_f_clear", () => { SearchBox.Text = ""; ApplySearch(); }, SearchBox.Text.Length > 0);
        }

        void FillMore()
        {
            _moreMenu.Items.Clear();
            Add(_moreMenu, "m_ias_folder", () => { FolderBox.Text = Loader.ConfiguredFolder(); Reload(false); }, !_demo);
            Add(_moreMenu, "m_explorer", () => { try { Process.Start("explorer.exe", Loader.Native(FolderBox.Text)); } catch { } }, Directory.Exists(Loader.Native(FolderBox.Text)));
            _moreMenu.Items.Add(new ToolStripSeparator());
            Add(_moreMenu, "m_update", () => CheckUpdate(true), !_demo && Updater.Kind() != InstallKind.None);
            Add(_moreMenu, "m_autoupdate", () => { _set.AutoUpdate = !_set.AutoUpdate; _set.Save(); }, Updater.Kind() != InstallKind.None, _set.AutoUpdate);
            Add(_moreMenu, "m_log", () => { try { if (AppLog.File != null && File.Exists(AppLog.File)) Process.Start("notepad.exe", AppLog.File); } catch { } }, AppLog.File != null);
            Add(_moreMenu, "m_about", () => MessageDialog.Info(this, "Johnny Bravo IAS Viewer",
                I18n.F("about", Application.ProductVersion, Environment.Is64BitProcess ? "64-bit" : "32-bit", Environment.OSVersion.VersionString, Environment.Version.ToString())));
        }

        static void Add(ContextMenuStrip m, string key, Action a, bool enabled = true, bool check = false)
        {
            var it = new ToolStripMenuItem(I18n.T(key)) { Enabled = enabled, Checked = check, Font = Theme.Ui };
            it.Click += (o, e) => a();
            m.Items.Add(it);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5) { Reload(false); e.Handled = true; }
            if (e.Control && e.KeyCode == Keys.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; e.SuppressKeyPress = true; }
            if (e.Control && e.KeyCode == Keys.O) { PickFolder(); e.Handled = true; }
            if (e.Control && e.KeyCode == Keys.Tab) { _tabs.Active = (_tabs.Active + (e.Shift ? 2 : 1)) % 3; ShowTab(); _tabs.Invalidate(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // ------------------------------------------------------------------ text & colours

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        static void Cue(TextBox t, string s)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try { SendMessage(t.Handle, 0x1501, (IntPtr)1, s); } catch { }
        }

        void Relabel()
        {
            _title.Text = "Johnny Bravo IAS Viewer";
            _mode.Text = I18n.T("mode_demo"); _mode.Dot = Theme.P.Blonde;
            _cFolder.Text = I18n.T("f_folder"); _cMask.Text = I18n.T("f_mask"); _cPeriod.Text = I18n.T("f_period");
            _bFolder.Text = I18n.T("b_folder"); _bLoad.Text = I18n.T("b_load"); _bExport.Text = I18n.T("b_export"); _bMore.Text = I18n.T("b_more");
            _lang.Text = I18n.Lang == "en" ? "English" : I18n.Lang == "de" ? "Deutsch" : "Nederlands";
            _theme.Text = I18n.T("theme_" + Theme.Mode);
            _upd.Text = _release != null ? I18n.F("upd_pill", _release.Version) : I18n.T("b_updates");
            _upd.Dot = _release != null ? Theme.P.Blonde : (Color?)null;
            _tabs.Labels[0] = I18n.T("t_records"); _tabs.Labels[1] = I18n.T("t_connects"); _tabs.Labels[2] = I18n.T("t_rejects");
            int sel = Array.IndexOf(Periods, _set.Period);
            PeriodBox.Items.Clear();
            foreach (var p in Periods) PeriodBox.Items.Add(I18n.T("p_" + p));
            PeriodBox.SelectedIndex = sel < 0 ? 1 : sel;
            if (IsHandleCreated) { Cue(SearchBox, I18n.T("search_cue")); }
            _tip.SetToolTip(_bLive, I18n.T("tip_live")); _tip.SetToolTip(_mask, I18n.T("tip_mask"));
            _tip.SetToolTip(_upd, I18n.T("tip_update"));
            foreach (var g in Grids) g.EmptyText = _data == null ? I18n.T("empty_start") : I18n.T("empty");
            UpdateLive();
            UpdateCounts();
            foreach (var g in Grids) g.Invalidate();
            LayoutHeader();
        }

        void Restyle()
        {
            var p = Theme.P;
            BackColor = p.Bg; ForeColor = p.Text;
            _header.BackColor = p.Chrome; _status.BackColor = p.Chrome; _tabs.BackColor = p.Bg; _body.BackColor = p.Bg;
            _title.ForeColor = p.Text; _statusRight.ForeColor = p.Muted;
            _statusText.ForeColor = p.Muted;
            _strip.BackColor = p.Chrome;
            foreach (var c in new[] { _cFolder, _cMask, _cPeriod }) c.ForeColor = p.Muted;
            foreach (var f in new[] { _folder, _mask, _search, _period }) f.Restyle();
            if (_release != null) _upd.Dot = p.Blonde;
            _mode.Dot = p.Blonde;
            if (IsHandleCreated) Theme.TitleBar(this);
            foreach (Control c in AllControls(this)) c.Invalidate();
            _theme.Text = I18n.T("theme_" + Theme.Mode); _theme.Fit();
            LayoutHeader();
        }

        static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control c in root.Controls) { yield return c; foreach (var x in AllControls(c)) yield return x; }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Theme.TitleBar(this);
            Cue(SearchBox, I18n.T("search_cue"));
            LayoutHeader();
            BeginInvoke((Action)(() => Reload(false)));
            if (!_demo && _set.AutoUpdate && Updater.Kind() != InstallKind.None && Environment.OSVersion.Platform == PlatformID.Win32NT) CheckUpdate(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cts?.Cancel(); _live.Stop();
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ updates

        ReleaseInfo _release;

        void CheckUpdate(bool manual)
        {
            if (manual) { _upd.Text = I18n.T("upd_checking"); _upd.Fit(); LayoutHeader(); }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ReleaseInfo r = null; Exception err = null;
                try { r = Updater.CheckNewer(); } catch (Exception ex) { err = ex; AppLog.Write("Update check: " + ex.Message); }
                if (!IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    _release = r;
                    Relabel();
                    if (manual)
                    {
                        if (err != null) MessageDialog.Info(this, I18n.T("upd_title"), I18n.T("upd_failed") + "\n\n" + err.Message);
                        else if (r == null) MessageDialog.Info(this, I18n.T("upd_title"), I18n.F("upd_none", Updater.Current));
                        else ShowUpdate();
                    }
                }));
            });
        }

        void ShowUpdate()
        {
            if (_release == null) return;
            var kind = Updater.Kind();
            using (var d = new UpdateDialog(_release, kind))
                if (d.ShowDialog(this) != DialogResult.OK) return;
            bool exit = false; Exception err = null;
            var r = _release;
            Cursor = Cursors.WaitCursor; _strip.Indeterminate = true;
            var t = new Thread(() =>
            {
                try { exit = Updater.Install(r, s => BeginInvoke((Action)(() => SetStatus(s, false)))); }
                catch (Exception ex) { err = ex; AppLog.Write("Update: " + ex); }
            }) { IsBackground = true };
            t.Start();
            while (t.IsAlive) { Application.DoEvents(); Thread.Sleep(50); }
            Cursor = Cursors.Default; _strip.Indeterminate = false;
            if (err != null) { MessageDialog.Info(this, I18n.T("upd_title"), I18n.T("upd_failed") + "\n\n" + err.Message); return; }
            if (exit) { _set.Save(); Application.Exit(); }
        }

        // ------------------------------------------------------------------ test hooks (screenshots)

        public Form MakeDialog(string name)
        {
            switch (name)
            {
                case "update":
                    var rel = new ReleaseInfo { Version = new Version(1, 0, 1), Tag = "v1.0.1", Notes = "**Johnny Bravo IAS Viewer 1.0.1**\n\n- Example change one\n- Example change two" };
                    return new UpdateDialog(rel, InstallKind.Setup);
                case "details":
                    var c = _gCon.Rows.OfType<Connect>().FirstOrDefault(x => x.Stopped) ?? _gCon.Rows.OfType<Connect>().FirstOrDefault();
                    return c == null ? null : new DetailDialog(c);
            }
            return null;
        }

        public void SelectTab(int i) { _tabs.Active = i; ShowTab(); _tabs.Invalidate(); }
        public void SelectRow(int i) { Active.Select(i); }

        // ------------------------------------------------------------------ menus

        void PopLang()
        {
            var m = new ContextMenuStrip { Renderer = new MenuRenderer() };
            foreach (var kv in new[] { new[] { "nl", "Nederlands" }, new[] { "en", "English" }, new[] { "de", "Deutsch" } })
            {
                var it = new ToolStripMenuItem(kv[1]) { Checked = I18n.Lang == kv[0], Font = Theme.Ui };
                string code = kv[0];
                it.Click += (o, e) => { _set.Lang = code; _set.Save(); I18n.Set(code); };
                m.Items.Add(it);
            }
            m.Show(_lang, new Point(0, _lang.Height + Theme.S(2)));
        }

        void PopTheme()
        {
            var m = new ContextMenuStrip { Renderer = new MenuRenderer() };
            foreach (var mode in new[] { "auto", "light", "dark" })
            {
                var it = new ToolStripMenuItem(I18n.T("theme_" + mode)) { Checked = Theme.Mode == mode, Font = Theme.Ui };
                string md = mode;
                it.Click += (o, e) => { _set.Theme = md; _set.Save(); Theme.SetMode(md); };
                m.Items.Add(it);
            }
            m.Show(_theme, new Point(0, _theme.Height + Theme.S(2)));
        }

        /// <summary>The app mark: the accent circle with log lines and a key.</summary>
        sealed class Logo : Control
        {
            public Logo() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Theme.Hq(g); g.Clear(Parent.BackColor);
                var r = new RectangleF(1, 1, Width - 2, Height - 2);
                using (var b = new SolidBrush(Theme.P.Blonde)) g.FillEllipse(b, r);
                using (var b = new SolidBrush(Theme.P.BlondeInk))
                {
                    float w = r.Width * 0.56f, x = r.X + (r.Width - w) / 2, h = r.Height * 0.09f;
                    g.FillRectangle(b, x, r.Y + r.Height * 0.30f, w, h);
                    g.FillRectangle(b, x, r.Y + r.Height * 0.455f, w * 0.72f, h);
                    g.FillRectangle(b, x, r.Y + r.Height * 0.61f, w * 0.86f, h);
                    g.FillEllipse(b, x + w * 0.70f, r.Y + r.Height * 0.40f, w * 0.30f, w * 0.30f);
                }
            }
        }
    }

    /// <summary>All fields of a record, or of every record behind a connect.</summary>
    public sealed class DetailDialog : DialogBase
    {
        public DetailDialog(object o) : base(I18n.T("m_details"), 720)
        {
            var recs = o is Connect ? ((Connect)o).Records : new List<IasRecord> { (IasRecord)o };
            var c = o as Connect;
            string head = c != null
                ? c.User + "  ·  " + c.Start.ToString("G", CultureInfo.CurrentCulture) + "  ·  " + recs.Count + " " + I18n.T("records_lc")
                : ((IasRecord)o).Who + "  ·  " + ((IasRecord)o).Time.ToString("G", CultureInfo.CurrentCulture);
            AddText(head, null, Theme.Title);
            var sb = new StringBuilder();
            foreach (var r in recs)
            {
                if (recs.Count > 1) sb.AppendLine("── " + r.Time.ToString("G", CultureInfo.CurrentCulture) + "  " + Lookup.PacketName(r.PacketType) + "  (" + r.File + ":" + r.Line + ")");
                var fields = Parser.Fields(r.Raw).Where(kv => kv.Value.Length > 0).ToList();
                int w = fields.Count == 0 ? 0 : fields.Max(kv => kv.Key.Length);
                foreach (var kv in fields) sb.AppendLine(kv.Key.PadRight(w + 2) + kv.Value + Explain(kv.Key, kv.Value));
                if (recs.Count == 1) sb.AppendLine().AppendLine(r.File + ":" + r.Line);
                sb.AppendLine();
            }
            var box = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = Theme.Mono,
                Text = sb.ToString().TrimEnd(), BackColor = Theme.P.Chrome, ForeColor = Theme.P.Text, BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(Pad, Y), Size = new Size(Inner, Theme.S(420)),
            };
            Controls.Add(box); Y = box.Bottom + Theme.S(8);
            var copy = new FlatButton(I18n.T("m_copy")); copy.Fit();
            copy.Location = new Point(Pad + Inner - copy.Width, Y);
            copy.Click += (s, e) => { try { Clipboard.SetText(box.Text); copy.Text = "✓ " + I18n.T("m_copy"); copy.Fit(); copy.Left = Pad + Inner - copy.Width; } catch { } };
            Controls.Add(copy); Y = copy.Bottom;
            OkBtn.Text = I18n.T("close"); OkBtn.Fit();
            CancelBtn.Visible = false;
        }

        static string Explain(string key, string v)
        {
            int n; if (!int.TryParse(v, out n)) return "";
            switch (key)
            {
                case "Packet-Type": return "  (" + Lookup.PacketName(n) + ")";
                case "Reason-Code": return "  (" + Lookup.ReasonName(n) + ")";
                case "Authentication-Type": return "  (" + Lookup.AuthName(n) + ")";
                case "Acct-Status-Type": return "  (" + Lookup.StatusName(n) + ")";
                case "Acct-Terminate-Cause": return "  (" + Lookup.TerminateName(n) + ")";
                case "NAS-Port-Type": return "  (" + Lookup.PortTypeName(v) + ")";
            }
            return "";
        }
    }
}
