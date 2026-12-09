using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using JohnnyBravo.IasViewer.Core;

namespace JohnnyBravo.IasViewer.App
{
    public sealed class Column
    {
        public string Key;
        public int W;                       // logical px at 96 dpi
        public bool Right, Mono;
        public Func<object, string> Text;
        public Func<object, IComparable> Sort;
        public Func<object, Color?> Dot;    // small status dot before the text
        public Func<object, Color?> Ink;    // text colour override
    }

    /// <summary>
    /// Owner-drawn virtual table in the style of the other Johnny Bravo apps: muted header, soft row lines,
    /// accent-wash selection. Sorts on header click, columns resize by dragging the header edge.
    /// </summary>
    public sealed class Grid : Control
    {
        public List<Column> Columns = new List<Column>();
        List<object> _all = new List<object>(), _rows = new List<object>();
        public IReadOnlyList<object> Rows => _rows;
        public int SelectedIndex = -1;
        public object Selected => SelectedIndex >= 0 && SelectedIndex < _rows.Count ? _rows[SelectedIndex] : null;
        public event Action SelectionChanged, ItemActivated;
        public event Action<Point> ContextRequested;
        public string EmptyText = "";

        readonly VScrollBar _vs = new VScrollBar();
        readonly HScrollBar _hs = new HScrollBar();
        int _hover = -1, _sortCol = 0, _resizeCol = -1, _resizeX0, _resizeW0;
        bool _sortDesc = false;
        string _filter = "";
        int RowH => Theme.S(26);
        int HeadH => Theme.S(30);
        int Pad => Theme.S(10);

        public Grid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            _vs.Dock = DockStyle.Right; _hs.Dock = DockStyle.Bottom;
            _vs.Scroll += (s, e) => Invalidate(); _hs.Scroll += (s, e) => Invalidate();
            _vs.ValueChanged += (s, e) => Invalidate(); _hs.ValueChanged += (s, e) => Invalidate();
            Controls.Add(_vs); Controls.Add(_hs);
        }

        // ------------------------------------------------------------------ data

        public void SetData(IEnumerable<object> items, bool keepPosition)
        {
            object sel = Selected; int top = _vs.Value;
            _all = items.ToList();
            Apply();
            if (keepPosition)
            {
                SelectedIndex = sel == null ? -1 : _rows.IndexOf(sel);
                UpdateScroll();
                _vs.Value = Math.Max(0, Math.Min(top, Math.Max(0, _vs.Maximum - _vs.LargeChange + 1)));
            }
            else { SelectedIndex = -1; UpdateScroll(); _vs.Value = 0; }
            Invalidate(); SelectionChanged?.Invoke();
        }

        public string Filter
        {
            get { return _filter; }
            set { _filter = (value ?? "").Trim(); object sel = Selected; Apply(); SelectedIndex = sel == null ? -1 : _rows.IndexOf(sel); UpdateScroll(); Invalidate(); SelectionChanged?.Invoke(); }
        }

        public int Total => _all.Count;

        void Apply()
        {
            IEnumerable<object> q = _all;
            if (_filter.Length > 0)
            {
                // all words must match somewhere in the row; "-word" excludes
                var words = _filter.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                q = q.Where(o =>
                {
                    string line = string.Join("\u0001", Columns.Select(c => c.Text(o) ?? ""));
                    foreach (var w in words)
                    {
                        bool neg = w.Length > 1 && w[0] == '-';
                        string ww = neg ? w.Substring(1) : w;
                        bool hit = line.IndexOf(ww, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (hit == neg) return false;
                    }
                    return true;
                });
            }
            var list = q.ToList();
            if (_sortCol >= 0 && _sortCol < Columns.Count)
            {
                var c = Columns[_sortCol];
                Func<object, IComparable> key = c.Sort ?? (o => c.Text(o) ?? "");
                var idx = list.Select((o, i) => new { o, i, k = key(o) });
                list = (_sortDesc ? idx.OrderByDescending(x => x.k, Comparer<IComparable>.Default).ThenByDescending(x => x.i)
                                  : idx.OrderBy(x => x.k, Comparer<IComparable>.Default).ThenBy(x => x.i)).Select(x => x.o).ToList();
            }
            _rows = list;
        }

        public void SortBy(int col, bool desc) { _sortCol = col; _sortDesc = desc; object sel = Selected; Apply(); SelectedIndex = sel == null ? -1 : _rows.IndexOf(sel); Invalidate(); }

        // ------------------------------------------------------------------ geometry

        int[] Widths(out int total)
        {
            int avail = Width - (_vs.Visible ? _vs.Width : 0);
            var w = Columns.Select(c => Theme.S(c.W)).ToArray();
            total = w.Sum();
            if (w.Length > 0 && total < avail) { w[w.Length - 1] += avail - total; total = avail; }
            return w;
        }

        int VisRows => Math.Max(1, (Height - HeadH - (_hs.Visible ? _hs.Height : 0)) / RowH);

        void UpdateScroll()
        {
            int total; Widths(out total);
            int avail = Width - (_vs.Visible ? _vs.Width : 0);
            _hs.Visible = total > avail + 1;
            _hs.Maximum = Math.Max(0, total); _hs.LargeChange = Math.Max(1, avail); _hs.SmallChange = Theme.S(40);
            if (_hs.Value > Math.Max(0, total - avail)) _hs.Value = Math.Max(0, total - avail);
            int vis = VisRows;
            _vs.Visible = _rows.Count > vis;
            _vs.Maximum = Math.Max(0, _rows.Count - 1); _vs.LargeChange = vis; _vs.SmallChange = 1;
            if (_vs.Value > Math.Max(0, _rows.Count - vis)) _vs.Value = Math.Max(0, _rows.Count - vis);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateScroll(); }
        int Top0 => _vs.Visible ? _vs.Value : 0;
        int X0 => _hs.Visible ? _hs.Value : 0;
        int IndexAt(int y) { if (y < HeadH) return -1; int i = (y - HeadH) / RowH + Top0; return i < _rows.Count ? i : -1; }

        int ColAt(int x, out bool edge)
        {
            int total; var w = Widths(out total);
            int cx = -X0; edge = false;
            for (int c = 0; c < w.Length; c++)
            {
                if (Math.Abs(x - (cx + w[c])) <= Theme.S(4) && c < w.Length - 1) { edge = true; return c; }
                if (x >= cx && x < cx + w[c]) return c;
                cx += w[c];
            }
            return -1;
        }

        // ------------------------------------------------------------------ input

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Shift) != 0 && _hs.Visible)
            {
                _hs.Value = Math.Max(0, Math.Min(_hs.Maximum - _hs.LargeChange + 1, _hs.Value - Math.Sign(e.Delta) * Theme.S(60)));
                return;
            }
            if (!_vs.Visible) return;
            _vs.Value = Math.Max(0, Math.Min(_vs.Maximum - _vs.LargeChange + 1, _vs.Value - Math.Sign(e.Delta) * 3));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_resizeCol >= 0)
            {
                Columns[_resizeCol].W = Math.Max(40, (int)((_resizeW0 + e.X - _resizeX0) / Theme.Scale));
                UpdateScroll(); Invalidate(); return;
            }
            bool edge = false;
            if (e.Y < HeadH) ColAt(e.X, out edge);
            Cursor = edge ? Cursors.VSplit : Cursors.Default;
            int h = IndexAt(e.Y);
            if (h != _hover) { _hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Y < HeadH && e.Button == MouseButtons.Left)
            {
                bool edge; int c = ColAt(e.X, out edge);
                if (edge) { _resizeCol = c; _resizeX0 = e.X; _resizeW0 = Theme.S(Columns[c].W); Capture = true; }
                return;
            }
            int i = IndexAt(e.Y);
            if (i >= 0) Select(i);
            if (e.Button == MouseButtons.Right && i >= 0) ContextRequested?.Invoke(PointToScreen(e.Location));
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_resizeCol >= 0) { _resizeCol = -1; Capture = false; return; }
            if (e.Y < HeadH && e.Button == MouseButtons.Left)
            {
                bool edge; int c = ColAt(e.X, out edge);
                if (c >= 0 && !edge) { if (c == _sortCol) _sortDesc = !_sortDesc; else { _sortCol = c; _sortDesc = false; } SortBy(_sortCol, _sortDesc); }
            }
            base.OnMouseUp(e);
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            var p = PointToClient(MousePosition);
            if (p.Y >= HeadH && Selected != null) ItemActivated?.Invoke();
            base.OnDoubleClick(e);
        }

        public void Select(int i)
        {
            i = Math.Max(-1, Math.Min(_rows.Count - 1, i));
            if (i == SelectedIndex) return;
            SelectedIndex = i;
            if (i >= 0 && _vs.Visible)
            {
                if (i < _vs.Value) _vs.Value = i;
                else if (i >= _vs.Value + VisRows) _vs.Value = Math.Min(_vs.Maximum - _vs.LargeChange + 1, i - VisRows + 1);
            }
            Invalidate(); SelectionChanged?.Invoke();
        }

        protected override bool IsInputKey(Keys k) =>
            k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End || k == Keys.PageUp || k == Keys.PageDown || base.IsInputKey(k);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int i = SelectedIndex;
            switch (e.KeyCode)
            {
                case Keys.Down: Select(i + 1); break;
                case Keys.Up: Select(Math.Max(0, i - 1)); break;
                case Keys.PageDown: Select(i + VisRows); break;
                case Keys.PageUp: Select(Math.Max(0, i - VisRows)); break;
                case Keys.Home: Select(0); break;
                case Keys.End: Select(_rows.Count - 1); break;
                case Keys.Enter: if (Selected != null) ItemActivated?.Invoke(); break;
                case Keys.Apps: if (Selected != null) ContextRequested?.Invoke(PointToScreen(new Point(Theme.S(40), HeadH + (Math.Max(0, i - Top0) + 1) * RowH))); break;
            }
            if (e.Control && e.KeyCode == Keys.C && Selected != null) { CopyRow(Selected); e.Handled = true; }
            base.OnKeyDown(e);
        }

        public string RowText(object o, string sep = "\t") => string.Join(sep, Columns.Select(c => c.Text(o) ?? ""));
        public string HeaderText(string sep = "\t") => string.Join(sep, Columns.Select(c => I18n.T(c.Key)));
        public void CopyRow(object o) { try { Clipboard.SetText(HeaderText() + Environment.NewLine + RowText(o)); } catch { } }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        // ------------------------------------------------------------------ paint

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var p = Theme.P;
            g.Clear(p.Bg);
            int total; var w = Widths(out total);
            int width = Width - (_vs.Visible ? _vs.Width : 0);
            int bottom = Height - (_hs.Visible ? _hs.Height : 0);
            int pad = Pad;

            // header
            using (var b = new SolidBrush(p.Bg)) g.FillRectangle(b, 0, 0, width, HeadH);
            int x = -X0;
            for (int c = 0; c < Columns.Count; c++)
            {
                var col = Columns[c];
                var r = new Rectangle(x + pad, 0, w[c] - pad * 2, HeadH);
                bool sorted = c == _sortCol;
                string label = I18n.T(col.Key);
                Theme.Text(g, label, sorted ? Theme.SmallBold : Theme.Small, sorted ? p.Text : p.Muted, r,
                    (col.Right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter);
                if (sorted)
                {
                    int tw = TextRenderer.MeasureText(label, Theme.SmallBold).Width;
                    float ax = col.Right ? r.Right - tw - Theme.S(10) : Math.Min(r.Right - Theme.S(6), r.X + tw + Theme.S(4)), ay = HeadH / 2f;
                    Theme.Hq(g);
                    using (var b = new SolidBrush(p.Focus))
                        g.FillPolygon(b, _sortDesc
                            ? new[] { new PointF(ax, ay - Theme.Sf(1.5f)), new PointF(ax + Theme.Sf(7), ay - Theme.Sf(1.5f)), new PointF(ax + Theme.Sf(3.5f), ay + Theme.Sf(2.5f)) }
                            : new[] { new PointF(ax, ay + Theme.Sf(2.5f)), new PointF(ax + Theme.Sf(7), ay + Theme.Sf(2.5f)), new PointF(ax + Theme.Sf(3.5f), ay - Theme.Sf(1.5f)) });
                    g.SmoothingMode = SmoothingMode.None;
                }
                if (c < Columns.Count - 1) using (var pen = new Pen(p.LineSoft)) g.DrawLine(pen, x + w[c] - 1, Theme.S(8), x + w[c] - 1, HeadH - Theme.S(8));
                x += w[c];
            }
            using (var pen = new Pen(p.Line)) g.DrawLine(pen, 0, HeadH - 1, width, HeadH - 1);

            if (_rows.Count == 0)
            {
                Theme.Text(g, EmptyText, Theme.Ui, p.Muted, new Rectangle(0, HeadH, width, Theme.S(80)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            int y = HeadH;
            g.SetClip(new Rectangle(0, HeadH, width, bottom - HeadH));
            using (var soft = new Pen(p.LineSoft))
                for (int i = Top0; i < _rows.Count && y < bottom; i++, y += RowH)
                {
                    var o = _rows[i];
                    var row = new Rectangle(0, y, width, RowH);
                    bool sel = i == SelectedIndex;
                    if (sel) using (var b = new SolidBrush(p.BlondeWash)) g.FillRectangle(b, row);
                    else if (i == _hover) using (var b = new SolidBrush(p.RowHover)) g.FillRectangle(b, row);
                    if (sel && Focused) using (var b = new SolidBrush(p.Blonde)) g.FillRectangle(b, 0, y, Theme.S(3), RowH);
                    g.DrawLine(soft, 0, y + RowH - 1, width, y + RowH - 1);
                    x = -X0;
                    for (int c = 0; c < Columns.Count; c++)
                    {
                        var col = Columns[c];
                        if (x + w[c] > 0 && x < width)
                        {
                            var r = new Rectangle(x + pad, y, w[c] - pad * 2, RowH);
                            var dot = col.Dot?.Invoke(o);
                            if (dot.HasValue)
                            {
                                Theme.Hq(g);
                                using (var b = new SolidBrush(dot.Value)) g.FillEllipse(b, x + pad, y + RowH / 2f - Theme.Sf(4), Theme.Sf(8), Theme.Sf(8));
                                g.SmoothingMode = SmoothingMode.None;
                                r.X += Theme.S(15); r.Width -= Theme.S(15);
                            }
                            Theme.Text(g, col.Text(o), col.Mono ? Theme.Mono : Theme.Ui, col.Ink?.Invoke(o) ?? p.Text, r,
                                (col.Right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter);
                        }
                        x += w[c];
                    }
                }
            g.ResetClip();
        }
    }

    /// <summary>Tab strip: text tabs with a count and an accent underline for the active one.</summary>
    public sealed class Tabs : ThemedControl
    {
        public readonly List<string> Labels = new List<string>();
        public readonly List<string> Counts = new List<string>();
        public int Active;
        public event Action Changed;
        readonly List<Rectangle> _hit = new List<Rectangle>();
        int _hoverTab = -1;
        public string RightText = "";

        public Tabs() { Height = Theme.S(38); TabStop = false; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = _hit.FindIndex(r => r.Contains(e.Location));
            if (h != _hoverTab) { _hoverTab = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { _hoverTab = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = _hit.FindIndex(r => r.Contains(e.Location));
            if (h >= 0 && h != Active) { Active = h; Invalidate(); Changed?.Invoke(); }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var p = Theme.P;
            g.Clear(BackColor);
            _hit.Clear();
            int x = Theme.S(14);
            for (int i = 0; i < Labels.Count; i++)
            {
                bool act = i == Active;
                var f = act ? Theme.UiBold : Theme.Ui;
                int tw = TextRenderer.MeasureText(Labels[i], f).Width;
                string cnt = i < Counts.Count ? Counts[i] : "";
                int cw = cnt.Length > 0 ? TextRenderer.MeasureText(cnt, Theme.SmallBold).Width + Theme.S(12) : 0;
                var r = new Rectangle(x, 0, tw + (cw > 0 ? cw + Theme.S(6) : 0) + Theme.S(16), Height);
                _hit.Add(r);
                Theme.Text(g, Labels[i], f, act || i == _hoverTab ? p.Text : p.Muted, new Rectangle(r.X + Theme.S(8), 0, tw + 4, Height));
                if (cw > 0)
                {
                    Theme.Hq(g);
                    var pr = new RectangleF(r.X + Theme.S(8) + tw + Theme.S(6), Height / 2f - Theme.Sf(9), cw, Theme.Sf(18));
                    using (var path = Theme.Round(pr, pr.Height / 2))
                    using (var b = new SolidBrush(act ? p.Blonde : p.Chrome)) g.FillPath(b, path);
                    g.SmoothingMode = SmoothingMode.None;
                    TextRenderer.DrawText(g, cnt, Theme.SmallBold, Rectangle.Round(pr), act ? p.BlondeInk : p.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                if (act) using (var b = new SolidBrush(p.Blonde)) g.FillRectangle(b, r.X + Theme.S(4), Height - Theme.S(3), r.Width - Theme.S(8), Theme.S(3));
                x = r.Right + Theme.S(6);
            }
            using (var pen = new Pen(p.Line)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            if (RightText.Length > 0)
                Theme.Text(g, RightText, Theme.Small, p.Muted, new Rectangle(x + Theme.S(12), 0, Width - x - Theme.S(26), Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }
}
