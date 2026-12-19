using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    internal sealed class AppUpdateDialog : Form
    {
        private readonly bool english;
        private readonly Label status = new Label();
        private readonly Button check = new UmiButton();
        private readonly Button install = new UmiButton();
        private readonly Button releasePage = new UmiButton();
        private readonly Button close = new UmiButton();
        private AppRelease release;

        internal AppUpdateDialog(bool english)
        {
            this.english = english;
            Text = english ? "Umi updates" : "Cập nhật Umi";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(520, 294);
            Padding = new Padding(24);
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = UiTheme.Font(10F);

            TableLayoutPanel root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));

            Label heading = new Label { Dock = DockStyle.Fill, Font = UiTheme.DisplayFont(18F, FontStyle.Bold) };
            heading.Text = english ? "Keep Umi current" : "Giữ Umi luôn mới";
            root.Controls.Add(heading, 0, 0);
            Label current = new Label { Dock = DockStyle.Fill, ForeColor = UiTheme.MutedText };
            current.Text = (english ? "Installed version  " : "Phiên bản đang dùng  ") + AppUpdate.CurrentVersionText();
            root.Controls.Add(current, 0, 1);
            status.Dock = DockStyle.Fill;
            status.ForeColor = UiTheme.MutedText;
            status.Text = english ? "Checking the official GitHub release..." : "Đang kiểm tra bản phát hành GitHub chính thức...";
            root.Controls.Add(status, 0, 2);

            TableLayoutPanel actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0, 4, 0, 0) };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 154F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 154F));
            foreach (Button button in new[] { check, releasePage, install })
            {
                button.Dock = DockStyle.Fill;
                button.Margin = new Padding(0, 0, 8, 0);
            }
            UiTheme.StyleButton(check, UmiButtonStyle.Secondary);
            UiTheme.StyleButton(releasePage, UmiButtonStyle.Ghost);
            UiTheme.StyleButton(install, UmiButtonStyle.Primary);
            check.Text = english ? "Check again" : "Kiểm tra lại";
            releasePage.Text = english ? "Release page" : "Trang phát hành";
            install.Text = english ? "Download & install" : "Tải và cài đặt";
            install.Enabled = false;
            releasePage.Enabled = false;
            actions.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 0);
            actions.Controls.Add(releasePage, 1, 0);
            actions.Controls.Add(install, 2, 0);
            root.Controls.Add(actions, 0, 3);

            UiTheme.StyleButton(close, UmiButtonStyle.Secondary);
            close.Text = english ? "Close" : "Đóng";
            close.Dock = DockStyle.Right;
            close.Width = 110;
            close.DialogResult = DialogResult.Cancel;
            root.Controls.Add(close, 0, 4);
            Controls.Add(root);
            AcceptButton = close;
            CancelButton = close;
            check.Click += async delegate { await CheckForUpdate(); };
            releasePage.Click += delegate { AppUpdate.OpenReleasePage(release == null ? null : release.ReleaseUrl); };
            install.Click += async delegate { await DownloadAndInstall(); };
            Shown += async delegate { await CheckForUpdate(); };
        }

        private async Task CheckForUpdate()
        {
            check.Enabled = false;
            install.Enabled = false;
            releasePage.Enabled = false;
            status.Text = english ? "Checking the official GitHub release..." : "Đang kiểm tra bản phát hành GitHub chính thức...";
            try
            {
                release = await AppUpdate.CheckAsync();
                if (IsDisposed || Disposing) return;
                if (release == null)
                    status.Text = english ? "No comparable public release was found." : "Không tìm thấy bản phát hành công khai có thể so sánh.";
                else if (!release.IsNewerThanCurrent)
                    status.Text = (english ? "You are up to date. Latest public release  " : "Bạn đang dùng bản mới nhất. Bản phát hành công khai  ") + release.Tag;
                else
                {
                    status.Text = (english ? "New version available  " : "Có phiên bản mới  ") + release.Tag +
                        (string.IsNullOrEmpty(release.DownloadUrl)
                            ? (english ? ". Open the release page to download it." : ". Mở trang phát hành để tải.")
                            : (english ? ". The executable and checksum are ready." : ". Đã có file chạy và checksum."));
                    releasePage.Enabled = true;
                    install.Enabled = !string.IsNullOrEmpty(release.DownloadUrl) && !string.IsNullOrEmpty(release.ExpectedSha256);
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed && !Disposing)
                    status.Text = (english ? "Update check failed: " : "Kiểm tra cập nhật lỗi: ") + error.Message;
            }
            finally { if (!IsDisposed) check.Enabled = true; }
        }

        private async Task DownloadAndInstall()
        {
            if (release == null) return;
            check.Enabled = install.Enabled = releasePage.Enabled = false;
            status.Text = english ? "Downloading and verifying the official executable..." : "Đang tải và kiểm tra file chạy chính thức...";
            try
            {
                string staged = await AppUpdate.DownloadAndStageAsync(release);
                if (MessageBox.Show(this,
                    english ? "The downloaded file passed its SHA-256 check. Umi will close, replace the current executable and reopen." :
                        "File tải về đã vượt qua kiểm tra SHA-256. Umi sẽ đóng, thay file hiện tại rồi mở lại.",
                    english ? "Install Umi " + release.Tag : "Cài Umi " + release.Tag,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                    return;
                AppUpdate.InstallAfterExit(staged);
                Close();
                Application.Exit();
            }
            catch (Exception error)
            {
                if (!IsDisposed && !Disposing)
                    status.Text = (english ? "Update failed: " : "Cập nhật lỗi: ") + error.Message;
                check.Enabled = true;
                releasePage.Enabled = true;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            WindowTheme.Apply(this);
        }
    }
}
