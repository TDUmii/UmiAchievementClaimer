using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    internal sealed class AppUpdateDialog : Form
    {
        private readonly bool english;
        private readonly Label status = new Label();
        private readonly UmiButton check = new UmiButton { IconKind = Glyph.Refresh };
        private readonly UmiButton install = new UmiButton { IconKind = Glyph.Download };
        private readonly UmiButton releasePage = new UmiButton();
        private readonly UmiButton close = new UmiButton();
        private readonly ToolTip tips = new ToolTip();
        private AppRelease release;
        private bool downloading;

        internal AppUpdateDialog(bool english) : this(english, true) { }
        internal AppUpdateDialog(bool english, bool checkOnOpen)
        {
            this.english = english;
            Text = L("Cập nhật Umi", "Umi updates");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(516, 260);
            Padding = new Padding(22, 18, 22, 19);
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(9.5F);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 16));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.Controls.Add(new Label { Dock = DockStyle.Fill, Text = Text, Font = UiTheme.DisplayFont(18F, FontStyle.Bold) }, 0, 0);
            root.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = UiTheme.MutedText,
                Text = L("Đang dùng  ", "Installed  ") + AppUpdate.CurrentVersionText() + "     ·     Windows x64" }, 0, 1);
            status.Dock = DockStyle.Fill;
            status.BackColor = UiTheme.Surface;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.Margin = Padding.Empty;
            status.Padding = new Padding(14, 4, 14, 4);
            status.UseMnemonic = false;
            status.AccessibleRole = AccessibleRole.StatusBar;
            root.Controls.Add(status, 0, 2);
            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (var w in new[] { 128, 80, 174 }) actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            int index = 0;
            foreach (var button in new[] { check, releasePage, install, close })
            {
                button.Dock = DockStyle.Fill;
                button.Margin = new Padding(0, 0, button == close ? 0 : 7, 0);
                actions.Controls.Add(button, index++, 0);
            }
            root.Controls.Add(actions, 0, 4);
            Controls.Add(root);
            UiTheme.StyleButton(check, UmiButtonStyle.Secondary);
            UiTheme.StyleButton(install, UmiButtonStyle.Primary);
            UiTheme.StyleButton(releasePage, UmiButtonStyle.Ghost);
            releasePage.BackColor = UiTheme.Canvas;
            UiTheme.StyleButton(close, UmiButtonStyle.Secondary);
            check.Text = L("Kiểm tra lại", "Check again");
            releasePage.Text = "GitHub";
            tips.SetToolTip(releasePage, L("Xem trang phát hành chính thức", "Open the official release page"));
            install.Text = L("Tải và cài đặt", "Download & install");
            install.Enabled = install.Visible = false;
            close.Text = L("Đóng", "Close");
            close.DialogResult = DialogResult.Cancel;
            AcceptButton = CancelButton = close;
            check.Click += async delegate { await CheckForUpdate(); };
            releasePage.Click += delegate {
                try { AppUpdate.OpenReleasePage(release == null ? null : release.ReleaseUrl); }
                catch (Exception error) { ShowError(L("Không mở được GitHub.", "Couldn’t open GitHub."), error); }
            };
            install.Click += async delegate { await DownloadAndInstall(); };
            SetStatus(L("Đang kiểm tra bản mới trên GitHub…", "Checking GitHub for updates…"), UiTheme.MutedText);
            Shown += async delegate { close.Focus(); if (checkOnOpen) await CheckForUpdate(); };
        }

        private string L(string vi, string en) { return english ? en : vi; }
        private void SetStatus(string text, Color color)
        {
            status.Text = status.AccessibleName = text;
            status.ForeColor = color;
            tips.SetToolTip(status, text);
        }
        private void ShowError(string message, Exception error)
        {
            SetStatus(message + L("\nThử lại hoặc xem trang GitHub.", "\nTry again or open the GitHub release page."), UiTheme.Warning);
            tips.SetToolTip(status, error.Message);
        }
        private void DisplayRelease(AppRelease result)
        {
            release = result;
            bool newer = release != null && release.IsNewerThanCurrent;
            bool ready = newer && !string.IsNullOrWhiteSpace(release.DownloadUrl) && !string.IsNullOrWhiteSpace(release.ExpectedSha256);
            install.Enabled = install.Visible = ready;
            if (release == null)
                SetStatus(L("Chưa tìm thấy phiên bản phù hợp trên GitHub.", "No comparable release was found on GitHub."), UiTheme.Warning);
            else if (!newer)
            {
                string latest = L("Bản phát hành mới nhất  ", "Latest release  ") + release.Tag;
                string message = release.Version != null && string.Equals(release.Version.ToString(release.Version.Build < 0 ? 2 : 3), AppUpdate.CurrentVersionText().Substring(1), StringComparison.Ordinal)
                    ? L("Bạn đang dùng bản mới nhất.", "You’re up to date.")
                    : L("Bản trên máy mới hơn bản phát hành.", "The installed build is ahead of this release.");
                SetStatus(message + Environment.NewLine + latest, UiTheme.Success);
            }
            else
                SetStatus(L("Có bản mới  ", "Update available  ") + release.Tag + Environment.NewLine +
                    (ready ? L("Umi sẽ kiểm tra SHA-256 trước khi hỏi bạn có muốn cài đặt.", "Umi will verify SHA-256 before asking you to install.")
                    : L("Thiếu tệp cài đặt hoặc mã kiểm tra. Hãy xem GitHub.", "The file or checksum is missing. Open GitHub for details.")),
                    ready ? UiTheme.AccentInk : UiTheme.Warning);
        }
        private async Task CheckForUpdate()
        {
            if (downloading || !check.Enabled) return;
            check.Enabled = install.Enabled = install.Visible = false;
            release = null;
            SetStatus(L("Đang kiểm tra bản mới trên GitHub…", "Checking GitHub for updates…"), UiTheme.MutedText);
            try
            {
                var result = await AppUpdate.CheckAsync();
                if (!IsDisposed && !Disposing) DisplayRelease(result);
            }
            catch (Exception error)
            {
                if (!IsDisposed && !Disposing)
                    ShowError(L("Chưa kiểm tra được phiên bản.", "Couldn’t check for updates."), error);
            }
            finally { if (!IsDisposed && !Disposing) check.Enabled = true; }
        }

        private async Task DownloadAndInstall()
        {
            if (downloading || !install.Enabled || release == null || !release.IsNewerThanCurrent) return;
            downloading = true;
            check.Enabled = install.Enabled = releasePage.Enabled = false;
            string staged = null;
            bool installing = false;
            SetStatus(L("Đang tải và kiểm tra tệp cài đặt…", "Downloading and verifying the executable…"), UiTheme.MutedText);
            try
            {
                staged = await AppUpdate.DownloadAndStageAsync(release);
                if (IsDisposed || Disposing || !Visible) return;
                if (MessageBox.Show(this,
                    L("Đã xác minh SHA-256. Umi sẽ đóng, thay tệp hiện tại rồi mở lại. Cài đặt ngay?",
                        "SHA-256 verified. Umi will close, replace its executable and reopen. Install now?"),
                    L("Cài Umi ", "Install Umi ") + release.Tag, MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                {
                    SetStatus(L("Đã hủy cài đặt. Phiên bản hiện tại được giữ nguyên.", "Installation cancelled. Your current version is unchanged."), UiTheme.MutedText);
                    return;
                }
                AppUpdate.InstallAfterExit(staged);
                installing = true;
                Close();
                Application.Exit();
            }
            catch (Exception error)
            {
                if (!IsDisposed && !Disposing) ShowError(L("Không cập nhật được ứng dụng.", "Update failed."), error);
            }
            finally
            {
                if (!installing && !string.IsNullOrEmpty(staged)) { try { File.Delete(staged); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                downloading = false;
                if (!installing && !IsDisposed && !Disposing) check.Enabled = install.Enabled = releasePage.Enabled = true;
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.Apply(this); }
    }
}
