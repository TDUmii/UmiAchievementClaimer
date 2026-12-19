using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    // The selected history row drives export and timeline. Rescan always targets the open game.
    internal sealed class InsightsDialog : Form
    {
        private readonly bool english;
        private readonly string activeId;
        private readonly List<AchievementItem> activeItems;
        private readonly TableLayoutPanel root = new TableLayoutPanel();
        private readonly Label summary = new Label();
        private readonly Label recovery = new Label();
        private readonly Panel recoveryPanel = new Panel();
        private readonly UmiButton clearPending = new UmiButton();
        private readonly List<string> historyIds = new List<string>();
        private readonly ListBox history = new FlatLibraryList();
        private readonly ThemedScrollBar historyScrollbar = new ThemedScrollBar();
        private readonly Label gamesMetric = new Label();
        private readonly Label unlockedMetric = new Label();
        private readonly Label snapshotsMetric = new Label();
        private readonly UmiButton export = new UmiButton { IconKind = Glyph.Download };
        private readonly UmiButton checkUpdate = new UmiButton { IconKind = Glyph.Refresh };
        private readonly UmiButton dismiss = new UmiButton();
        private readonly UmiButton rescan = new UmiButton { IconKind = Glyph.Refresh };
        private readonly UmiButton timeline = new UmiButton { IconKind = Glyph.Chart };
        private readonly ToolTip tips = new ToolTip();
        private readonly Font titleFont = UiTheme.Font(10F, FontStyle.Bold);
        private readonly Font detailFont = UiTheme.Font(9F);

        private string L(string vi, string en) { return english ? en : vi; }
        internal InsightsDialog(string appId, IEnumerable<AchievementItem> current, bool english)
        {
            this.english = english;
            activeId = appId;
            activeItems = (current ?? Enumerable.Empty<AchievementItem>()).ToList();
            Text = L("Thống kê thành tựu", "Achievement insights");
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(674, 478);
            MinimumSize = new Size(650, 476);
            ShowIcon = MinimizeBox = ShowInTaskbar = false;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(9.5F);
            Padding = new Padding(20, 15, 20, 18);
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int h in new[] { 51, 74, 44 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 12) };
            header.Controls.Add(new Label { Dock = DockStyle.Fill, Text = Text, Font = UiTheme.DisplayFont(18F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft });
            checkUpdate.Dock = DockStyle.Right;
            checkUpdate.Width = 152;
            checkUpdate.Text = L("Xem cập nhật", "Check updates");
            UiTheme.StyleButton(checkUpdate, UmiButtonStyle.Ghost);
            checkUpdate.BackColor = UiTheme.Canvas;
            checkUpdate.Click += delegate { using (var update = new AppUpdateDialog(english)) update.ShowDialog(this); };
            header.Controls.Add(checkUpdate);
            root.Controls.Add(header, 0, 0);

            var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < 3; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            metrics.Controls.Add(Metric(L("Game đã quét", "Games tracked"), gamesMetric, 0), 0, 0);
            metrics.Controls.Add(Metric(L("Thành tựu đã mở", "Achievements unlocked"), unlockedMetric, 1), 1, 0);
            metrics.Controls.Add(Metric(L("Bản lưu trên máy", "Local snapshots"), snapshotsMetric, 2), 2, 0);
            root.Controls.Add(metrics, 0, 1);

            var legend = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 5, 0, 0) };
            legend.Controls.Add(new Label { Dock = DockStyle.Fill, Text = L("Lịch sử theo game", "Game history"), Font = titleFont,
                TextAlign = ContentAlignment.MiddleLeft });
            summary.Dock = DockStyle.Right;
            summary.Width = 286;
            summary.TextAlign = ContentAlignment.MiddleRight;
            summary.ForeColor = UiTheme.MutedText;
            summary.Font = detailFont;
            legend.Controls.Add(summary);
            root.Controls.Add(legend, 0, 2);

            var host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Surface };
            history.Dock = DockStyle.Fill;
            history.BackColor = UiTheme.Surface;
            history.ForeColor = UiTheme.Text;
            history.BorderStyle = BorderStyle.None;
            history.DrawMode = DrawMode.OwnerDrawFixed;
            history.ItemHeight = Math.Max(54, Font.Height * 3 + 3);
            history.IntegralHeight = false;
            history.DrawItem += DrawHistoryItem;
            historyScrollbar.Dock = DockStyle.Right;
            historyScrollbar.Width = 12;
            historyScrollbar.Visible = false;
            historyScrollbar.AccessibleName = L("Cuộn lịch sử", "Scroll history");
            historyScrollbar.ValueChanged += delegate {
                if (history.Items.Count > 0 && history.TopIndex != historyScrollbar.Value) history.TopIndex = historyScrollbar.Value;
            };
            history.MouseWheel += delegate { BeginInvoke(new Action(UpdateHistoryScroll)); };
            history.Resize += delegate { UpdateHistoryScroll(); };
            history.SelectedIndexChanged += delegate { UpdateHistoryScroll(); UpdateActions(); };
            history.DoubleClick += delegate { ShowTimeline(); };
            history.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ShowTimeline(); }
            };
            history.AccessibleName = L("Lịch sử trên máy. Nhấn Enter để xem từng lần quét.", "Local history. Press Enter for the scan timeline.");
            host.Controls.Add(history);
            host.Controls.Add(historyScrollbar);
            root.Controls.Add(host, 0, 3);

            recoveryPanel.Dock = DockStyle.Fill;
            recoveryPanel.Margin = new Padding(0, 10, 0, 0);
            recoveryPanel.BackColor = UiTheme.SurfaceMuted;
            recoveryPanel.Padding = new Padding(11, 0, 9, 0);
            recovery.Dock = DockStyle.Fill;
            recovery.TextAlign = ContentAlignment.MiddleLeft;
            recovery.Font = detailFont;
            recovery.ForeColor = UiTheme.Text;
            recovery.AutoEllipsis = true;
            recovery.UseMnemonic = false;
            clearPending.Text = L("Bỏ ghi chú", "Dismiss note");
            UiTheme.StyleButton(clearPending, UmiButtonStyle.Secondary);
            clearPending.Size = new Size(118, 36);
            clearPending.Click += delegate {
                if (string.IsNullOrEmpty(activeId)) return;
                if (MessageBox.Show(this, L("Bỏ ghi chú đối chiếu trên máy? Hồ sơ Steam sẽ được giữ nguyên.",
                    "Dismiss this local review note? Your Steam profile will stay unchanged."), Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try { AchievementHistory.ClearPending(activeId); RefreshData(); }
                catch (Exception error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            var recoveryAction = new Panel { Dock = DockStyle.Right, Width = 122 };
            recoveryAction.Resize += delegate { clearPending.Location = new Point(2, Math.Max(0, (recoveryAction.Height - clearPending.Height) / 2)); };
            recoveryAction.Controls.Add(clearPending);
            recoveryPanel.Controls.Add(recovery);
            recoveryPanel.Controls.Add(recoveryAction);
            root.Controls.Add(recoveryPanel, 0, 4);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = new Padding(0, 15, 0, 0) };
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 127));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            foreach (var b in new[] { timeline, export, rescan, dismiss })
            {
                UiTheme.StyleButton(b, b == dismiss ? UmiButtonStyle.Primary : UmiButtonStyle.Secondary);
                b.Dock = DockStyle.Fill;
                b.Margin = new Padding(0, 0, b == dismiss ? 0 : 7, 0);
            }
            timeline.Text = L("Lịch sử quét", "Timeline");
            export.Text = L("Xuất CSV", "Export CSV");
            rescan.Text = L("Quét lại", "Rescan");
            dismiss.Text = L("Đóng", "Close");
            timeline.Click += delegate { ShowTimeline(); };
            export.Click += ExportCsv;
            rescan.Click += delegate { DialogResult = DialogResult.Retry; Close(); };
            dismiss.DialogResult = DialogResult.Cancel;
            tips.SetToolTip(rescan, L("Chỉ quét lại game đang mở", "Rescan the open game without claiming"));
            bottom.Controls.Add(timeline, 0, 0);
            bottom.Controls.Add(export, 1, 0);
            bottom.Controls.Add(rescan, 3, 0);
            bottom.Controls.Add(dismiss, 4, 0);
            root.Controls.Add(bottom, 0, 5);
            Controls.Add(root);
            CancelButton = dismiss;
            RefreshData();
        }
        private Control Metric(string caption, Label value, int index)
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Padding = new Padding(13, 7, 10, 6),
                Margin = new Padding(index == 0 ? 0 : 4, 0, index == 2 ? 0 : 4, 0) };
            value.Dock = DockStyle.Fill;
            value.Font = UiTheme.DisplayFont(18F, FontStyle.Bold);
            value.TextAlign = ContentAlignment.MiddleLeft;
            value.AutoEllipsis = true;
            value.ForeColor = index == 1 ? UiTheme.Success : index == 2 ? UiTheme.AccentInk : UiTheme.Text;
            panel.Controls.Add(value);
            panel.Controls.Add(new Label { Dock = DockStyle.Top, Height = 22, Font = detailFont,
                TextAlign = ContentAlignment.MiddleLeft, Text = caption, ForeColor = UiTheme.MutedText });
            return panel;
        }
        private string SelectedId
        {
            get { int i = history.SelectedIndex; return i >= 0 && i < historyIds.Count ? historyIds[i] : null; }
        }
        private void UpdateActions()
        {
            export.Enabled = timeline.Enabled = SelectedId != null;
            rescan.Enabled = !string.IsNullOrEmpty(activeId) && (SelectedId == null || SelectedId == activeId);
            tips.SetToolTip(export, SelectedId == null ? L("Chọn một game đã quét", "Select a scanned game")
                : L("Xuất bản lưu gần nhất của AppID ", "Export latest snapshot for AppID ") + SelectedId);
        }
        private string LocalTime(string utc)
        {
            DateTime when;
            return DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out when)
                ? when.ToLocalTime().ToString(english ? "MMM d, yyyy  HH:mm" : "dd/MM/yyyy  HH:mm") : "—";
        }
        private void RefreshData()
        {
            history.BeginUpdate();
            history.Items.Clear();
            historyIds.Clear();
            int total = 0, unlocked = 0, count = 0;
            try
            {
                var games = AchievementHistory.KnownGames().Select(id => new { Id = id, Series = AchievementHistory.Read(id) })
                    .Where(x => x.Series.Count > 0 && x.Series.Last() != null && x.Series.Last().Items != null)
                    .OrderByDescending(x => x.Series.Last().Utc, StringComparer.Ordinal);
                foreach (var game in games)
                {
                    var snapshots = game.Series;
                    AchievementSnapshot last = snapshots.Last();
                    int earned = last.Items.Count(x => x.Unlocked);
                    total += last.Items.Count;
                    unlocked += earned;
                    count += snapshots.Count;
                    var previous = snapshots.Count > 1 ? snapshots[snapshots.Count - 2] : null;
                    string delta = previous == null ? L("Lần đầu quét", "First scan") :
                        "+" + AchievementHistory.Changes(previous, last).Length + L(" mới mở", " newly unlocked");
                    string name = string.IsNullOrWhiteSpace(last.Game) ? game.Id : last.Game;
                    historyIds.Add(game.Id);
                    history.Items.Add(new HistoryRow { Title = name, Score = earned + "/" + last.Items.Count,
                        Detail = "AppID " + game.Id + "     ·     " + LocalTime(last.Utc) + "     ·     " + delta });
                }
                if (historyIds.Count > 0)
                    history.SelectedIndex = Math.Max(0, historyIds.IndexOf(activeId));
                else history.Items.Add(L("Chưa có lịch sử. Chọn game trong thư viện để quét lần đầu.", "No history yet. Choose a game in the library to scan it."));
            }
            finally { history.EndUpdate(); }
            gamesMetric.Text = historyIds.Count.ToString();
            unlockedMetric.Text = unlocked + " / " + total;
            snapshotsMetric.Text = count.ToString();
            summary.Text = (total == 0 ? L("Lưu trên máy sau khi quét", "Saved locally after a scan") :
                unlocked + "/" + total + L(" đã mở  ·  ", " unlocked  ·  ") + (unlocked * 100.0 / total).ToString("0.#") + "%");
            PendingClaim pending = string.IsNullOrEmpty(activeId) ? null : AchievementHistory.ReadPending(activeId);
            recoveryPanel.Visible = clearPending.Visible = pending != null;
            root.RowStyles[4].Height = pending == null ? 0 : Math.Max(91, detailFont.Height * 5 + 11);
            if (pending != null)
            {
                string[] lines = AchievementHistory.RecoverySummary(pending, activeItems, english).Split('\n');
                recovery.Text = L("Đối chiếu lần mở trước", "Review previous claim") + "  ·  AppID " + activeId + Environment.NewLine +
                    string.Join("   ·   ", lines.Skip(1).Take(3)) + Environment.NewLine + lines.Last();
                tips.SetToolTip(recovery, recovery.Text);
            }
            UpdateActions();
            UpdateHistoryScroll();
        }
        private sealed class HistoryRow
        {
            internal string Title, Detail, Score;
            public override string ToString() { return Title + "  " + Score + "  " + Detail; }
        }
        private void DrawHistoryItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= history.Items.Count) return;
            Rectangle b = e.Bounds;
            var row = history.Items[e.Index] as HistoryRow;
            bool selected = row != null && (e.State & DrawItemState.Selected) != 0;
            using (var brush = new SolidBrush(selected ? UiTheme.Mix(UiTheme.Surface, UiTheme.Primary, 12) : UiTheme.Surface))
                e.Graphics.FillRectangle(brush, b);
            var flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            if (row == null)
            {
                TextRenderer.DrawText(e.Graphics, history.Items[e.Index].ToString(), Font,
                    Rectangle.Inflate(b, -12, 0), UiTheme.MutedText, flags | TextFormatFlags.VerticalCenter);
                return;
            }
            int w = Math.Max(1, b.Width - 120);
            int mid = b.Top + b.Height / 2;
            if (selected) using (var brush = new SolidBrush(UiTheme.AccentInk)) e.Graphics.FillRectangle(brush, 0, b.Top + 8, 3, b.Height - 16);
            TextRenderer.DrawText(e.Graphics, row.Title, titleFont, new Rectangle(12, b.Top, w, b.Height / 2 - 1),
                UiTheme.Text, flags | TextFormatFlags.Bottom);
            TextRenderer.DrawText(e.Graphics, row.Detail, detailFont, new Rectangle(12, mid + 2, w, b.Height / 2 - 2),
                UiTheme.MutedText, flags);
            TextRenderer.DrawText(e.Graphics, row.Score, titleFont, new Rectangle(b.Right - 112, b.Top, 98, b.Height),
                UiTheme.Success, flags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            using (var pen = new Pen(UiTheme.Border)) e.Graphics.DrawLine(pen, 12, b.Bottom - 1, b.Right - 12, b.Bottom - 1);
        }

        private void UpdateHistoryScroll()
        {
            if (history.IsDisposed || !history.IsHandleCreated) return;
            int visible = Math.Max(1, history.ClientSize.Height / Math.Max(1, history.ItemHeight));
            historyScrollbar.SetRange(0, Math.Max(0, history.Items.Count - 1), visible, history.TopIndex);
        }

        private void ShowTimeline()
        {
            string id = SelectedId;
            if (id == null) return;
            var series = AchievementHistory.Read(id);
            if (series.Count == 0) return;
            var text = new StringBuilder();
            for (int n = series.Count - 1; n >= 0; n--)
            {
                AchievementSnapshot snap = series[n];
                text.Append(LocalTime(snap.Utc)).Append("     ·     ").Append(snap.Items.Count(x => x.Unlocked))
                    .Append("/").Append(snap.Items.Count).AppendLine(L(" đã mở", " unlocked"));
                if (n > 0)
                    foreach (string name in AchievementHistory.Changes(series[n-1], snap)) text.Append("    +  ").AppendLine(name);
                text.AppendLine();
            }
            using (var details = new Form { StartPosition = FormStartPosition.CenterParent, ShowIcon = false, ShowInTaskbar = false,
                BackColor = UiTheme.Canvas, ForeColor = UiTheme.Text, Font = UiTheme.Font(10F), Padding = new Padding(18),
                Text = L("Lịch sử quét", "Scan timeline") + "  ·  " + series.Last().Game, ClientSize = new Size(545, 366), MinimumSize = new Size(390, 245) })
            {
                var contents = new TextBox { ReadOnly = true, Multiline = true, Dock = DockStyle.Fill, WordWrap = true,
                    ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = UiTheme.Canvas,
                    ForeColor = UiTheme.Text, Text = text.ToString(), AccessibleName = details.Text };
                var footer = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(0, 9, 0, 0) };
                var close = new UmiButton { Text = L("Đóng", "Close"), DialogResult = DialogResult.Cancel, Dock = DockStyle.Right, Width = 105 };
                UiTheme.StyleButton(close, UmiButtonStyle.Secondary);
                footer.Controls.Add(close);
                details.Controls.Add(contents);
                details.Controls.Add(footer);
                details.AcceptButton = details.CancelButton = close;
                details.Shown += delegate { WindowTheme.Apply(details); contents.SelectionLength = 0; close.Focus(); };
                details.ShowDialog(this);
            }
        }
        private void ExportCsv(object sender, EventArgs e)
        {
            string id = SelectedId;
            if (id == null) return;
            var records = AchievementHistory.Read(id);
            if (records.Count == 0) return;
            using (var save = new SaveFileDialog { Title = L("Xuất bản lưu", "Export snapshot") + "  ·  " + records.Last().Game,
                Filter = "CSV (*.csv)|*.csv", FileName = "umi-achievements-" + id + ".csv" })
            {
                if (save.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(save.FileName, AchievementHistory.ExportCsv(records.Last()), new UTF8Encoding(true)); }
                catch (Exception error) { MessageBox.Show(this, error.Message, L("Xuất thất bại", "Export failed")); }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { tips.Dispose(); titleFont.Dispose(); detailFont.Dispose(); }
            base.Dispose(disposing);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.Apply(this); }
    }
}
