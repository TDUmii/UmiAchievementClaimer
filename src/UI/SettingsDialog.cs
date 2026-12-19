using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    internal sealed class SettingsDialog : Form
    {
        private readonly UmiButton vietnameseButton = new UmiButton { Text = "Tiếng Việt" };
        private readonly UmiButton englishButton = new UmiButton { Text = "English" };
        private readonly UmiButton customAccentButton = new UmiButton();
        private readonly UmiButton updateButton = new UmiButton { IconKind = Glyph.Refresh };
        private readonly UmiButton closeButton = new UmiButton();
        private readonly Label heading = new Label();
        private readonly Label languageLabel = new Label();
        private readonly Label appearance = new Label();
        private readonly Label accent = new Label();
        private readonly Label version = new Label();
        private readonly Label saved = new Label();
        private readonly ThemeOption[] choices = {
            new ThemeOption("Steam Midnight", 0x0f121c, 0x1a1f2d, 0xb1a3ff),
            new ThemeOption("Carbon", 0x0b0d10, 0x171b20, 0xdeedf7),
            new ThemeOption("Arcade", 0x120d20, 0x22163b, 0xffb45e)
        };
        private readonly Action<bool> languageChanged;
        public bool English { get; private set; }

        public SettingsDialog(bool english, Action<bool> languageChanged)
        {
            English = english;
            this.languageChanged = languageChanged;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
            Font = UiTheme.Font(9.5F);
            ClientSize = new Size(510, 423);
            Padding = new Padding(22, 16, 22, 18);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int h in new[] { 44, 52, 40, 93, 52, 54, 54 })
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            heading.Font = UiTheme.DisplayFont(18F, FontStyle.Bold);
            foreach (var label in new[] { heading, languageLabel, appearance, accent, version, saved })
            {
                label.Dock = DockStyle.Fill;
                label.TextAlign = ContentAlignment.MiddleLeft;
                label.Margin = Padding.Empty;
                label.UseMnemonic = false;
            }
            languageLabel.Font = appearance.Font = UiTheme.Font(10F, FontStyle.Bold);
            saved.Font = UiTheme.Font(9F);
            root.Controls.Add(heading, 0, 0);
            var lang = Row(languageLabel, vietnameseButton, 110, englishButton, 104);
            root.Controls.Add(lang, 0, 1);
            root.Controls.Add(appearance, 0, 2);
            var themes = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            themes.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < choices.Length; i++)
            {
                var choice = choices[i];
                themes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
                choice.Dock = DockStyle.Fill;
                choice.Margin = new Padding(i == 0 ? 0 : 4, 1, i == 2 ? 0 : 4, 4);
                choice.Click += delegate { UiTheme.ApplyPreset(choice.Text); };
                themes.Controls.Add(choice, i, 0);
            }
            root.Controls.Add(themes, 0, 3);
            root.Controls.Add(Row(accent, customAccentButton, 155), 0, 4);
            root.Controls.Add(Row(version, updateButton, 172), 0, 5);
            root.Controls.Add(Row(saved, closeButton, 110), 0, 6);
            Controls.Add(root);
            vietnameseButton.Click += delegate { ChangeLanguage(false); };
            englishButton.Click += delegate { ChangeLanguage(true); };
            customAccentButton.Click += delegate {
                using (var colors = new ColorDialog { FullOpen = true, Color = UiTheme.Primary })
                    if (colors.ShowDialog(this) == DialogResult.OK) UiTheme.ApplyCustomAccent(colors.Color);
            };
            updateButton.Click += delegate { using (var dialog = new AppUpdateDialog(English)) dialog.ShowDialog(this); };
            closeButton.DialogResult = DialogResult.OK;
            AcceptButton = CancelButton = closeButton;
            UiTheme.Changed += ThemeChanged;
            RefreshState();
        }

        private static TableLayoutPanel Row(Label label, Button first, int width, Button second = null, int secondWidth = 0)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = second == null ? 2 : 3, RowCount = 1 };
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            row.Controls.Add(label, 0, 0);
            first.Dock = DockStyle.Fill;
            first.Margin = new Padding(6, 7, 0, 7);
            row.Controls.Add(first, 1, 0);
            if (second != null)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, secondWidth));
                second.Dock = DockStyle.Fill;
                second.Margin = first.Margin;
                row.Controls.Add(second, 2, 0);
            }
            return row;
        }
        private void ChangeLanguage(bool next)
        {
            if (English == next) return;
            English = next;
            if (languageChanged != null) languageChanged(next);
            RefreshState();
        }
        private void ThemeChanged(object sender, EventArgs e) { if (!IsDisposed && !Disposing) RefreshState(); }
        private void RefreshState()
        {
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            heading.Text = Text = English ? "Settings" : "Cài đặt";
            languageLabel.Text = English ? "Language" : "Ngôn ngữ";
            appearance.Text = English ? "Appearance" : "Giao diện";
            accent.Text = (English ? "Accent color   " : "Màu nhấn   ") + ColorTranslator.ToHtml(UiTheme.Primary);
            accent.ForeColor = UiTheme.AccentInk;
            version.Text = "Umi Achievement Claimer   " + AppUpdate.CurrentVersionText();
            saved.Text = English ? "Changes are saved automatically" : "Thay đổi được lưu tự động";
            saved.ForeColor = UiTheme.MutedText;
            customAccentButton.Text = English ? "Choose color…" : "Chọn màu…";
            updateButton.Text = English ? "Check for updates" : "Kiểm tra cập nhật";
            closeButton.Text = English ? "Done" : "Xong";
            UiTheme.StyleButton(closeButton, UmiButtonStyle.Primary);
            foreach (var b in new[] { vietnameseButton, englishButton, customAccentButton, updateButton })
                UiTheme.StyleButton(b, UmiButtonStyle.Secondary);
            var active = English ? englishButton : vietnameseButton;
            active.BackColor = UiTheme.Mix(UiTheme.Surface, UiTheme.Primary, 17);
            active.ForeColor = UiTheme.AccentInk;
            englishButton.IconKind = English ? Glyph.Check : Glyph.None;
            vietnameseButton.IconKind = English ? Glyph.None : Glyph.Check;
            customAccentButton.IconKind = UiTheme.ActiveName == "Custom" ? Glyph.Check : Glyph.None;
            foreach (var option in choices)
            {
                option.AccessibleName = option.Text;
                option.AccessibleDescription = UiTheme.ActiveName == option.Text ? (English ? "Active theme" : "Đang dùng") : "";
                option.Invalidate();
            }
            Invalidate(true);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) UiTheme.Changed -= ThemeChanged;
            base.Dispose(disposing);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.Apply(this); }
    }

    // A miniature preview makes the palettes comparable without applying them one by one.
    internal sealed class ThemeOption : Button
    {
        private readonly Color canvas, surface, accent;
        private bool hover;
        internal ThemeOption(string label, int canvasRgb, int surfaceRgb, int accentRgb)
        {
            canvas = Color.FromArgb(255, Color.FromArgb(canvasRgb));
            surface = Color.FromArgb(255, Color.FromArgb(surfaceRgb));
            accent = Color.FromArgb(255, Color.FromArgb(accentRgb));
            Text = label;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = UiTheme.Font(9F);
            DoubleBuffered = true;
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 60 || Height < 36) return;
            Graphics g = e.Graphics;
            g.Clear(UiTheme.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Font.Height;
            int pad = Math.Max(8, d * 2 / 3);
            int split = Height - d - pad * 2;
            bool active = UiTheme.ActiveName == Text;
            using (var path = UiTheme.RoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), 9))
            using (var body = new SolidBrush(surface))
            using (var background = new SolidBrush(canvas))
            using (var tint = new SolidBrush(accent))
            using (var ink = new SolidBrush(Color.FromArgb(155, 169, 194)))
            using (var stroke = new Pen(Focused && ShowFocusCues ? UiTheme.Cyan : active ? UiTheme.AccentInk :
                hover ? UiTheme.MutedText : UiTheme.Border, active || Focused && ShowFocusCues ? 2 : 1))
            {
                g.FillPath(body, path);
                g.FillRectangle(background, pad, pad, Width - 2 * pad, Math.Max(6, split - pad));
                g.FillRectangle(tint, pad * 2, pad * 2, Width / 3, Math.Max(3, d / 4));
                g.FillRectangle(ink, pad * 2, pad * 2 + d / 2 + 2, Width / 5, Math.Max(2, d / 6));
                g.FillEllipse(tint, Width - 2 * pad - d, pad * 2, d, d);
                g.DrawPath(stroke, path);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(pad, split, Width - 2 * pad - (active ? d : 0), Height - split - 2),
                Color.FromArgb(240, 243, 252), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            if (active) UiGlyph.Draw(g, Glyph.Check, new Rectangle(Width - pad - d, split + (Height - split - d) / 2, d, d), accent);
        }
    }
}
