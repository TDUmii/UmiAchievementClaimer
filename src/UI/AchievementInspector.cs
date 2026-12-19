using System;
using System.Drawing;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    internal sealed class AchievementInspector : Form
    {
        private readonly ToolTip tip = new ToolTip();
        internal AchievementInspector(AchievementItem item, Image artwork, bool english)
        {
            Text = english ? "Achievement details" : "Chi tiết thành tựu";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(516, 298);
            MinimumSize = new Size(462, 311);
            MinimizeBox = ShowInTaskbar = ShowIcon = false;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(9.5F);
            Padding = new Padding(20, 16, 20, 18);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

            var top = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
            var icon = new PictureBox { Dock = DockStyle.Left, Width = 60, Image = artwork,
                SizeMode = PictureBoxSizeMode.Zoom, BackColor = UiTheme.Surface };
            if (artwork == null)
                icon.Paint += delegate(object sender, PaintEventArgs e) {
                    UiGlyph.Draw(e.Graphics, Glyph.Trophy, Rectangle.Inflate(icon.ClientRectangle, -13, -13),
                        item.Achieved ? UiTheme.Success : UiTheme.AccentInk);
                };
            var headline = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 0, 0) };
            var name = new Label { Dock = DockStyle.Fill, Text = item.Name ?? item.Id, UseMnemonic = false,
                AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = UiTheme.DisplayFont(15F, FontStyle.Bold) };
            tip.SetToolTip(name, name.Text);
            var state = new Label { Dock = DockStyle.Bottom, Height = 23, Font = UiTheme.Font(9.5F, FontStyle.Bold),
                ForeColor = item.Achieved ? UiTheme.Success : UiTheme.MutedText,
                Text = item.Achieved ? (english ? "Unlocked" : "Đã mở") : (english ? "Locked" : "Chưa mở") };
            headline.Controls.Add(name);
            headline.Controls.Add(state);
            top.Controls.Add(headline);
            top.Controls.Add(icon);
            layout.Controls.Add(top, 0, 0);

            var panel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Surface, Padding = new Padding(12, 10, 12, 8) };
            var description = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, WordWrap = true,
                BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.None,
                Font = UiTheme.Font(10F), AccessibleName = english ? "Description" : "Mô tả",
                Text = string.IsNullOrWhiteSpace(item.Description) ? (english ? "No description provided by Steam." : "Steam chưa có mô tả.") : item.Description };
            description.Resize += delegate {
                int h = TextRenderer.MeasureText(description.Text, description.Font, new Size(Math.Max(1, description.Width), 32767),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                description.ScrollBars = h > description.Height ? ScrollBars.Vertical : ScrollBars.None;
            };
            panel.Controls.Add(description);
            layout.Controls.Add(panel, 0, 1);
            string missing = english ? "Unavailable" : "Chưa có dữ liệu";
            string rarity = item.GlobalPercent < 0 ? missing : item.GlobalPercent.ToString("0.#") + "%  ·  " + SteamRarity.Tier(item.GlobalPercent, english);
            var ratio = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft, ForeColor = UiTheme.AccentInk, AutoEllipsis = true,
                Text = (english ? "Global unlock rate   " : "Tỷ lệ người chơi đã mở   ") + rarity };
            layout.Controls.Add(ratio, 0, 2);
            string when = item.UnlockUnix > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                .AddSeconds(item.UnlockUnix).ToLocalTime().ToString(english ? "MMM d, yyyy  HH:mm" : "dd/MM/yyyy  HH:mm") : missing;
            var id = new Label { Dock = DockStyle.Fill, ForeColor = UiTheme.MutedText, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Text = "API ID   " + item.Id };
            tip.SetToolTip(id, id.Text);
            layout.Controls.Add(id, 0, 3);
            var footer = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 8, 0, 0) };
            var time = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
                ForeColor = UiTheme.MutedText, Text = item.Achieved ? (english ? "Unlocked   " : "Đã mở lúc   ") + when : "" };
            var close = new UmiButton { Dock = DockStyle.Right, Width = 95, DialogResult = DialogResult.OK, Text = english ? "Close" : "Đóng" };
            var copy = new UmiButton { Dock = DockStyle.Right, Width = 133, IconKind = Glyph.Copy, Text = english ? "Copy API ID" : "Sao chép ID" };
            UiTheme.StyleButton(close, UmiButtonStyle.Secondary);
            UiTheme.StyleButton(copy, UmiButtonStyle.Ghost);
            copy.BackColor = UiTheme.Canvas;
            copy.Click += delegate {
                if (string.IsNullOrEmpty(item.Id)) return;
                try { Clipboard.SetText(item.Id); copy.Text = english ? "Copied" : "Đã chép"; copy.IconKind = Glyph.Check; }
                catch (System.Runtime.InteropServices.ExternalException) { copy.Text = english ? "Try again" : "Thử lại"; }
            };
            footer.Controls.Add(time);
            footer.Controls.Add(copy);
            footer.Controls.Add(close);
            layout.Controls.Add(footer, 0, 4);
            Controls.Add(layout);
            AcceptButton = CancelButton = close;
            Shown += delegate { close.Focus(); };
        }
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.Apply(this); }
    }
}
