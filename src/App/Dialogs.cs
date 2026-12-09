using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using JohnnyBravo.IasViewer.Core;

namespace JohnnyBravo.IasViewer.App
{
    /// <summary>Themed modal dialog with a simple top-to-bottom layout.</summary>
    public class DialogBase : Form
    {
        protected int Y;
        protected readonly int Pad = Theme.S(18);
        protected int Inner => ClientSize.Width - Pad * 2;
        protected readonly FlatButton OkBtn, CancelBtn;
        readonly Pane _buttons;

        public DialogBase(string title, int width = 560)
        {
            Text = title;
            Font = Theme.Ui;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.P.Bg; ForeColor = Theme.P.Text;
            ClientSize = new Size(Theme.S(width), Theme.S(200));
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            Y = Pad;

            _buttons = new Pane { Dock = DockStyle.Bottom, Height = Theme.S(56), BackColor = Theme.P.Chrome, LineTop = true };
            OkBtn = new FlatButton(I18n.T("ok")) { Primary = true }; OkBtn.Fit();
            CancelBtn = new FlatButton(I18n.T("cancel")); CancelBtn.Fit();
            OkBtn.Click += (s, e) => { if (Validate2()) { DialogResult = DialogResult.OK; Close(); } };
            CancelBtn.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            _buttons.Controls.Add(OkBtn); _buttons.Controls.Add(CancelBtn);
            _buttons.Resize += (s, e) => LayoutButtons();
            Controls.Add(_buttons);
        }

        void LayoutButtons()
        {
            int x = _buttons.Width - Pad;
            foreach (var b in new Control[] { OkBtn, CancelBtn })
            {
                if (!b.Visible) continue;
                x -= b.Width; b.Location = new Point(x, (_buttons.Height - b.Height) / 2); x -= Theme.S(8);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            base.OnKeyDown(e);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ClientSize = new Size(ClientSize.Width, Y + Pad + _buttons.Height);
            LayoutButtons();
            Theme.TitleBar(this);
        }

        protected virtual bool Validate2() => true;

        protected Label AddText(string text, Color? color = null, Font font = null)
        {
            var l = new Label
            {
                Text = text, Font = font ?? Theme.Ui, ForeColor = color ?? Theme.P.Text, BackColor = Color.Transparent,
                Location = new Point(Pad, Y), AutoSize = false, Width = Inner,
            };
            using (var g = CreateGraphics())
                l.Height = TextRenderer.MeasureText(g, text, l.Font, new Size(Inner, 2000), TextFormatFlags.WordBreak).Height + Theme.S(2);
            Controls.Add(l); Y = l.Bottom + Theme.S(10);
            return l;
        }

        protected T AddField<T>(string caption, T box, int width = 0, bool newRow = true, int x = -1) where T : Control
        {
            int px = x < 0 ? Pad : x;
            var c = new Caption(caption) { Location = new Point(px, Y) };
            Controls.Add(c);
            box.Location = new Point(px, Y + Theme.S(18));
            box.Width = width > 0 ? width : Inner;
            Controls.Add(box);
            if (newRow) Y = box.Bottom + Theme.S(12);
            return box;
        }

        protected void Space(int px) { Y += Theme.S(px); }
    }

    public sealed class MessageDialog : DialogBase
    {
        public MessageDialog(string title, string text, bool danger = false, string okText = null, bool showCancel = true, string extra = null)
            : base(title, 520)
        {
            AddText(title, null, Theme.Title);
            AddText(text);
            if (extra != null) AddText(extra, Theme.P.Muted, Theme.Small);
            if (okText != null) { OkBtn.Text = okText; OkBtn.Fit(); }
            if (danger) { OkBtn.Primary = false; OkBtn.Danger = true; }
            CancelBtn.Visible = showCancel;
        }

        public static bool Confirm(IWin32Window owner, string title, string text, bool danger = false, string okText = null)
        {
            using (var d = new MessageDialog(title, text, danger, okText)) return d.ShowDialog(owner) == DialogResult.OK;
        }
        public static void Info(IWin32Window owner, string title, string text)
        {
            using (var d = new MessageDialog(title, text, false, null, false)) d.ShowDialog(owner);
        }
    }
}
