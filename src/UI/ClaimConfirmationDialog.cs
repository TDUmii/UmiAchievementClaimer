using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    internal sealed class ClaimConfirmationDialog : Form
    {
        private readonly FlatLibraryList review = new FlatLibraryList();
        private readonly ThemedScrollBar scroll = new ThemedScrollBar();
        private readonly ToolTip tips = new ToolTip();
        private readonly Font title = UiTheme.Font(10F, FontStyle.Bold);
        private readonly Font meta = UiTheme.MonoFont(9F);

        public ClaimConfirmationDialog(DetectedGame game, IEnumerable<AchievementItem> selected, int totalCount, int hidden, bool english)
        {
            AchievementItem[] items = selected.ToArray();
            if (items.Length == 0 || items.Any(x => x == null || x.Achieved || string.IsNullOrWhiteSpace(x.Id)) ||
                items.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != items.Length)
                throw new ArgumentException("A claim requires an explicit selection of locked achievements.");
            string count = items.Length.ToString();
            Text = english ? "Review selection" : "Xem lại lựa chọn";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(536, 272 + Math.Min(items.Length, 5) * 48);
            Padding = new Padding(23, 20, 23, 20);
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(10F);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int h in new[] { 39, 32, 32 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            var heading = new Label { Dock = DockStyle.Fill, Font = UiTheme.DisplayFont(18, FontStyle.Bold),
                Text = english ? "Review achievements" : "Xác nhận mở thành tựu", UseMnemonic = false };
            root.Controls.Add(heading, 0, 0);
            var gameName = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, Text = game.Name,
                UseMnemonic = false, Font = UiTheme.Font(11F, FontStyle.Bold) };
            tips.SetToolTip(gameName, game.Name);
            root.Controls.Add(gameName, 0, 1);
            root.Controls.Add(new Label { Dock = DockStyle.Fill, Font = UiTheme.Font(9.5F),
                ForeColor = hidden > 0 ? UiTheme.Warning : UiTheme.MutedText,
                Text = "AppID " + game.AppId + "     ·     " + count + "/" + totalCount + (english ? " selected" : " đã chọn") +
                    (hidden > 0 ? "     ·     " + hidden + (english ? " hidden by filters" : " mục bị bộ lọc ẩn") : "") }, 0, 2);
            var listHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Surface };
            review.BorderStyle = BorderStyle.None;
            review.Dock = DockStyle.Fill;
            review.DrawMode = DrawMode.OwnerDrawFixed;
            review.ItemHeight = 48;
            review.IntegralHeight = false;
            review.AccessibleName = english ? "Achievements to claim" : "Thành tựu sẽ mở";
            review.BackColor = UiTheme.Surface;
            review.ForeColor = UiTheme.Text;
            review.DrawItem += DrawItem;
            review.Items.AddRange(items);
            int hover = -1;
            review.MouseMove += delegate(object sender, MouseEventArgs e) {
                int index = review.IndexFromPoint(e.Location);
                if (index == hover) return;
                hover = index;
                tips.SetToolTip(review, index < 0 ? "" : items[index].Name + Environment.NewLine + items[index].Id);
            };
            review.Resize += delegate { UpdateScroll(); };
            review.SelectedIndexChanged += delegate { UpdateScroll(); };
            review.MouseWheel += delegate { BeginInvoke(new Action(UpdateScroll)); };
            scroll.AccessibleName = english ? "Scroll selection" : "Cuộn danh sách đã chọn";
            scroll.Width = 12;
            scroll.Dock = DockStyle.Right;
            scroll.ValueChanged += delegate { if (review.Items.Count > 0) review.TopIndex = scroll.Value; };
            listHost.Controls.Add(review);
            listHost.Controls.Add(scroll);
            root.Controls.Add(listHost, 0, 3);
            root.Controls.Add(new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UiTheme.Warning, Font = UiTheme.Font(9.5F), Text = english ?
                "Close the game first. This changes your Steam profile and may not be fully reversible." :
                "Hãy đóng game trước khi tiếp tục. Thao tác này thay đổi hồ sơ Steam và có thể không hoàn tác được." }, 0, 4);
            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var cancel = new UmiButton { Text = english ? "Cancel" : "Hủy", DialogResult = DialogResult.Cancel,
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0), TabIndex = 0 };
            var confirm = new UmiButton { Text = english ? "Claim " + count + " selected" : "Mở " + count + " thành tựu",
                DialogResult = DialogResult.OK, IconKind = Glyph.Trophy, Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0), TabIndex = 1 };
            UiTheme.StyleButton(cancel, UmiButtonStyle.Secondary);
            UiTheme.StyleButton(confirm, UmiButtonStyle.Primary);
            actions.Controls.Add(cancel, 0, 0);
            actions.Controls.Add(confirm, 1, 0);
            root.Controls.Add(actions, 0, 5);
            Controls.Add(root);
            AcceptButton = CancelButton = cancel;
            Shown += delegate { UpdateScroll(); cancel.Focus(); };
        }

        private void UpdateScroll()
        {
            if (review.IsDisposed || !review.IsHandleCreated) return;
            scroll.SetRange(0, Math.Max(0, review.Items.Count - 1),
                Math.Max(1, review.Height / Math.Max(1, review.ItemHeight)), review.TopIndex);
        }
        private void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= review.Items.Count) return;
            var item = (AchievementItem)review.Items[e.Index];
            Rectangle b = e.Bounds;
            using (var brush = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? UiTheme.Border : UiTheme.Surface))
                e.Graphics.FillRectangle(brush, b);
            UiGlyph.Draw(e.Graphics, Glyph.Check, new Rectangle(b.Left + 11, b.Top + (b.Height - 18) / 2, 18, 18), UiTheme.AccentInk);
            int h = b.Height / 2;
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(e.Graphics, item.Name ?? item.Id, title, new Rectangle(37, b.Top + 2, b.Width - 46, h - 2),
                UiTheme.Text, flags | TextFormatFlags.Bottom);
            TextRenderer.DrawText(e.Graphics, item.Id, meta, new Rectangle(37, b.Top + h + 2, b.Width - 46, h - 2),
                UiTheme.MutedText, flags);
            using (var pen = new Pen(UiTheme.Border)) e.Graphics.DrawLine(pen, b.Left + 12, b.Bottom - 1, b.Right - 12, b.Bottom - 1);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { tips.Dispose(); title.Dispose(); meta.Dispose(); }
            base.Dispose(disposing);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.Apply(this); }
    }
}
