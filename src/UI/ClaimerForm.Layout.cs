using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
internal sealed partial class ClaimerForm : Form
{
    private readonly Panel headerPanel = new DoubleBufferedPanel();
    private readonly PictureBox brandLogo = new PictureBox();
    private readonly Label titleLabel = LabelFor(13.5F, true);
    private readonly Label versionLabel = LabelFor(9F, false);
    private readonly Label steamStatusLabel = LabelFor(9F, false);
    private readonly UmiButton languageToggleButton = new UmiButton();
    private readonly UmiButton settingsButton = new UmiButton { IconKind = Glyph.Settings };
    private readonly UmiButton updateButton = new UmiButton { IconKind = Glyph.Download };
    private readonly UmiButton insightsButton = new UmiButton { IconKind = Glyph.Chart };
    private readonly UmiButton cancelWorkerButton = new UmiButton { IconKind = Glyph.Cross };
    private readonly UmiButton preflightButton = new UmiButton { IconKind = Glyph.Shield };
    private readonly LibraryView libraryView;
    private readonly Panel workspace = new DoubleBufferedPanel();
    private readonly Panel informationCard = new DoubleBufferedPanel();
    private readonly Panel technicalPanel = new DoubleBufferedPanel();
    private readonly Panel achievementCard = new DoubleBufferedPanel();
    private readonly Panel toolbar = new DoubleBufferedPanel();
    private readonly Panel footer = new DoubleBufferedPanel();
    private readonly PictureBox gameCover = new PictureBox();
    private readonly Label coverFallback = LabelFor(9F, false);
    private readonly Label gameValue = LabelFor(16F, true);
    private readonly Label gameMeta = LabelFor(9F, false);
    private readonly Label progressLabel = LabelFor(9.5F, false);
    private readonly Label percentLabel = LabelFor(10F, true);
    private readonly Panel achievementProgressTrack = new Panel();
    private readonly Panel achievementProgressFill = new Panel();
    private readonly TextBox pathBox = new TextBox();
    private readonly Label dllValue = LabelFor(9F, false);
    private readonly Label interfaceValue = LabelFor(9F, false);
    private readonly UmiButton libraryButton = new UmiButton { IconKind = Glyph.ArrowLeft };
    private readonly UmiButton scanButton = new UmiButton { IconKind = Glyph.Refresh };
    private readonly UmiButton detailsButton = new UmiButton { IconKind = Glyph.Info };
    private readonly UmiButton browseButton = new UmiButton { IconKind = Glyph.Folder };
    private readonly Label emptyLabel = LabelFor(11F, false);
    private readonly Panel achievementListHost = new DoubleBufferedPanel();
    private readonly AchievementGrid achievementList = new AchievementGrid();
    private readonly ThemedScrollBar achievementScrollBar = new ThemedScrollBar();
    private readonly SearchField search = new SearchField();
    private TextBox searchBox { get { return search.Input; } }
    private readonly UmiButton[] filterButtons = { new UmiButton(), new UmiButton(), new UmiButton(), new UmiButton() };
    private readonly UmiButton sortButton = new UmiButton { IconKind = Glyph.Sort, ShowArrow = true };
    private readonly ContextMenuStrip sortMenu = new ContextMenuStrip();
    private readonly UmiButton selectionMenuButton = new UmiButton { ShowArrow = true };
    private readonly ContextMenuStrip selectionMenu = new ContextMenuStrip();
    private readonly UmiButton clearSelectionButton = new UmiButton { IconKind = Glyph.Cross };
    private readonly UmiButton claimButton = new UmiButton { IconKind = Glyph.Trophy };
    private readonly Label selectedCountLabel = LabelFor(10F, true);
    private readonly Label confirmationHintLabel = LabelFor(9F, false);
    private readonly UmiButton resetFilterButton = new UmiButton { IconKind = Glyph.Cross };
    private readonly UmiButton inspectButton = new UmiButton { IconKind = Glyph.Info };
    private readonly Panel logCard = new DoubleBufferedPanel();
    private readonly Panel logViewport = new DoubleBufferedPanel();
    private readonly TextBox logBox = new TextBox();
    private readonly ThemedScrollBar logScrollBar = new ThemedScrollBar();
    private readonly UmiButton logToggleButton = new UmiButton { IconKind = Glyph.Log };
    private readonly UmiButton copyLogButton = new UmiButton { IconKind = Glyph.Copy };
    private readonly Label statusLabel = LabelFor(9F, false);
    private readonly Label hintLabel = LabelFor(9F, false);
    private readonly Panel progress = new Panel();
    private bool onHome = true;
    private bool initialized, busy, rendering, online, updateAvailable;
    private bool english;
    private bool English { get { return english; } }
    private bool selectionRefreshPending;
    private string rarityAppId, latestTag;
    private bool workerReportedEmptyGame;
    private string pendingTitle;

    private static Label LabelFor(float size, bool bold)
    {
        return new Label { Font = bold ? UiTheme.DisplayFont(size, FontStyle.Bold) : UiTheme.Font(size),
            TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoEllipsis = true, Margin = Padding.Empty };
    }
    private string L(string vietnamese, string en) { return English ? en : vietnamese; }
    private int S(int px) { return (int)Math.Round(px * Math.Max(.9, Font.Height / 17.0)); }

    public ClaimerForm() : this(true) { }
    internal ClaimerForm(bool automatic)
    {
        english = UserPreferences.Read("english", false);
        libraryView = new LibraryView(automatic);
        SuspendLayout();
        Font = UiTheme.Font(9.5F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(860, 570);
        Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(1060, Math.Max(844, screen.Width - 72)),
            Math.Min(716, Math.Max(530, screen.Height - 62)));
        KeyPreview = true;
        DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        BuildHeader();
        BuildWorkspace();
        BuildLogCard();
        Controls.AddRange(new Control[] { headerPanel, libraryView, workspace, logCard, progress });
        libraryView.GameChosen += ChooseGame;
        libraryView.LoadFailed += message => AppendLog(L("Không đọc được thư viện. ", "Couldn’t read the library. ") + message);
        libraryView.BrowseRequested += BrowseForGame;
        libraryView.ResumeRequested += delegate { ShowLibrary(false); };
        workspace.Visible = false;
        progress.Visible = false;
        workerTimer.Interval = 1000;
        workerTimer.Tick += delegate {
            if (workerProcess != null && workerClock.Elapsed.TotalSeconds > (workerOperation == "selected" ? 120 : 90))
                StopWorker(true);
        };
        updateCheckTimer.Interval = 3500;
        updateCheckTimer.Tick += async delegate {
            if (busy) return;
            updateCheckTimer.Stop();
            await RefreshUpdateBadge();
        };
        Shown += delegate {
            if (!automatic) return;
            libraryView.Discover();
            updateCheckTimer.Start();
        };
        Activated += delegate { if (initialized && !busy) RefreshSteam(); };
        initialized = true;
        ApplyTheme();
        UiTheme.Changed += ThemeChanged;
        SetBusy(false);
        AppendLog(L("Sẵn sàng. Chọn game trong thư viện.", "Ready. Choose a game from your library."));
        ResumeLayout(true);
    }

    private void BuildHeader()
    {
        brandLogo.Image = LoadBrandLogo();
        brandLogo.SizeMode = PictureBoxSizeMode.Zoom;
        brandLogo.Padding = new Padding(4);
        brandLogo.Paint += delegate(object sender, PaintEventArgs e) {
            if (brandLogo.Image == null) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(headerPanel.BackColor);
            using (var path = UiTheme.RoundedRectangle(new Rectangle(0, 0, brandLogo.Width - 1, brandLogo.Height - 1), S(8)))
            using (var brush = new SolidBrush(Color.FromArgb(224, 226, 255))) e.Graphics.FillPath(brush, path);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(brandLogo.Image, new Rectangle(S(3), S(3), brandLogo.Width - S(6), brandLogo.Height - S(6)));
        };
        versionLabel.Text = "v" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        titleLabel.Text = "Umi Achievement Claimer";
        Text = titleLabel.Text + "  " + versionLabel.Text;
        steamStatusLabel.Padding = new Padding(16, 0, 0, 0);
        steamStatusLabel.Paint += delegate(object sender, PaintEventArgs e) {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(online ? UiTheme.Success : UiTheme.Warning))
                e.Graphics.FillEllipse(brush, S(2), (steamStatusLabel.Height - S(7)) / 2, S(7), S(7));
        };
        cancelWorkerButton.Visible = updateButton.Visible = false;
        settingsButton.Click += OpenSettings;
        languageToggleButton.Click += delegate { SetLanguage(!English); };
        insightsButton.Click += OpenInsights;
        preflightButton.Click += ShowPreflight;
        cancelWorkerButton.Click += delegate { StopWorker(false); };
        updateButton.Click += delegate { if (!busy) using (var dialog = new AppUpdateDialog(English)) dialog.ShowDialog(this); };
        headerPanel.Controls.AddRange(new Control[] { brandLogo, titleLabel, versionLabel, steamStatusLabel, updateButton,
            cancelWorkerButton, insightsButton, languageToggleButton, settingsButton });
        headerPanel.Paint += delegate(object sender, PaintEventArgs e) { DrawRule(e.Graphics, headerPanel, true); };
    }

    private void BuildWorkspace()
    {
        workspace.Controls.AddRange(new Control[] { informationCard, technicalPanel, achievementCard });
        informationCard.Controls.AddRange(new Control[] { gameCover, coverFallback, gameValue, gameMeta, progressLabel,
            percentLabel, achievementProgressTrack, libraryButton, scanButton, detailsButton });
        gameCover.SizeMode = PictureBoxSizeMode.Zoom;
        gameCover.Visible = false;
        coverFallback.Paint += delegate(object sender, PaintEventArgs e) {
            int size = S(30);
            UiGlyph.Draw(e.Graphics, Glyph.Trophy, new Rectangle((coverFallback.Width - size) / 2, (coverFallback.Height - size) / 2, size, size), UiTheme.AccentInk);
        };
        gameCover.VisibleChanged += delegate { coverFallback.Visible = gameCover.Image == null; };
        achievementProgressTrack.Controls.Add(achievementProgressFill);
        achievementProgressTrack.Resize += delegate { UpdateAchievementProgress(); };
        percentLabel.TextAlign = ContentAlignment.MiddleRight;
        libraryButton.Click += delegate { ShowLibrary(true); };
        browseButton.Click += BrowseForGame;
        scanButton.Click += delegate { DetectSelectedGame(); };
        detailsButton.Click += delegate { detailsExpanded = !detailsExpanded; RefreshDisclosure(); PerformLayout(); };
        pathBox.ReadOnly = true;
        pathBox.BorderStyle = BorderStyle.None;
        pathBox.Font = UiTheme.MonoFont(9.5F);
        technicalPanel.Controls.AddRange(new Control[] { pathBox, dllValue, interfaceValue, preflightButton, browseButton });
        technicalPanel.Visible = false;

        achievementCard.Controls.AddRange(new Control[] { toolbar, achievementListHost, footer });
        toolbar.Controls.AddRange(new Control[] { search, sortButton, selectionMenuButton });
        for (int i = 0; i < filterButtons.Length; i++)
        {
            int index = i;
            filterButtons[i].Click += delegate { SetFilter(index); };
            toolbar.Controls.Add(filterButtons[i]);
        }
        searchBox.TextChanged += delegate { ApplyAchievementFilter(); };
        searchBox.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Down && achievementList.VisibleCount > 0)
            { achievementList.Focus(); e.SuppressKeyPress = true; }
        };
        selectionMenuButton.Click += ShowSelectionMenu;
        sortButton.Click += ShowSortMenu;
        foreach (var menu in new[] { selectionMenu, sortMenu })
        { menu.Renderer = new UmiToolStripRenderer(); menu.ShowImageMargin = false; menu.Font = UiTheme.Font(9.5F); }
        achievementListHost.Controls.AddRange(new Control[] { achievementList, emptyLabel, resetFilterButton, achievementScrollBar });
        achievementList.ArtworkProvider = GetAchievementImage;
        achievementList.ChecksChanged += delegate {
            // Let the native checkbox finish its mouse/keyboard edit before removing its row.
            if (currentFilter != 3 || busy || !IsHandleCreated) { UpdateSelectionSummary(); QueueVisibleArtwork(); return; }
            if (selectionRefreshPending) return;
            selectionRefreshPending = true;
            BeginInvoke(new Action(delegate {
                selectionRefreshPending = false;
                if (!IsDisposed && !Disposing) UpdateClaimButtonState();
            }));
        };
        achievementList.SelectedItemChanged += delegate { UpdateAchievementDescription(); };
        achievementList.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) {
            if (e.RowIndex >= 0 && e.ColumnIndex != 0) ShowInspector();
        };
        achievementList.Scroll += delegate { UpdateAchievementScrollBar(); QueueVisibleArtwork(); };
        achievementScrollBar.MouseWheel += delegate(object sender, MouseEventArgs e) { if (e.Delta != 0) achievementList.ScrollBy(e.Delta); };
        achievementScrollBar.Visible = false;
        achievementScrollBar.ValueChanged += delegate {
            if (achievementList.Rows.Count == 0) return;
            try { achievementList.FirstDisplayedScrollingRowIndex = achievementScrollBar.Value; }
            catch (ArgumentOutOfRangeException) { }
            QueueVisibleArtwork();
        };
        emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
        emptyLabel.AutoEllipsis = false;
        resetFilterButton.Click += delegate { ResetFilters(); searchBox.Focus(); };
        footer.Controls.AddRange(new Control[] { selectedCountLabel, confirmationHintLabel, clearSelectionButton, inspectButton, claimButton });
        clearSelectionButton.Click += delegate { if (!busy) achievementList.ClearChecks(); };
        inspectButton.Click += delegate { ShowInspector(); };
        claimButton.Click += ClaimAchievements;
        footer.Paint += delegate(object sender, PaintEventArgs e) { DrawRule(e.Graphics, footer, false); };
    }

    private static void DrawRule(Graphics g, Control owner, bool bottom)
    {
        int y = bottom ? owner.Height - 1 : 0;
        using (var pen = new Pen(UiTheme.Border)) g.DrawLine(pen, 0, y, owner.Width, y);
    }
    private void BuildLogCard()
    {
        logCard.Controls.AddRange(new Control[] { logToggleButton, hintLabel, statusLabel, copyLogButton, logViewport });
        logToggleButton.Quiet = copyLogButton.Quiet = true;
        logToggleButton.Click += delegate { SetLogExpanded(!logExpanded); };
        copyLogButton.Click += delegate {
            try { if (logBox.TextLength > 0) Clipboard.SetText(logBox.Text); }
            catch (System.Runtime.InteropServices.ExternalException)
            { AppendLog(L("Không thể sao chép. Hãy thử lại.", "Clipboard busy. Try copying again.")); }
        };
        statusLabel.TextAlign = ContentAlignment.MiddleRight;
        logBox.ReadOnly = logBox.Multiline = true;
        logBox.ScrollBars = ScrollBars.None;
        logBox.WordWrap = false;
        logBox.BorderStyle = BorderStyle.None;
        logBox.Font = UiTheme.MonoFont(9.5F);
        logViewport.Padding = new Padding(12, 3, 10, 8);
        logViewport.Visible = false;
        logScrollBar.Visible = false;
        logViewport.Controls.AddRange(new Control[] { logBox, logScrollBar });
        logScrollBar.ValueChanged += delegate {
            if (!logBox.IsHandleCreated || logBox.TextLength == 0) return;
            int line = Math.Max(0, Math.Min(logBox.Lines.Length - 1, logScrollBar.Value));
            int start = logBox.GetFirstCharIndexFromLine(line);
            if (start >= 0) { logBox.SelectionStart = start; logBox.SelectionLength = 0; logBox.ScrollToCaret(); }
        };
        logBox.MouseWheel += delegate(object sender, MouseEventArgs e) { logScrollBar.Value -= Math.Sign(e.Delta) * 3; };
        logCard.Paint += delegate(object sender, PaintEventArgs e) { DrawRule(e.Graphics, logCard, false); };
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!initialized || rendering || ClientSize.Width < 100 || ClientSize.Height < 100) return;
        rendering = true;
        try
        {
            int width = ClientSize.Width, height = ClientSize.Height;
            int side = S(22), head = S(58), foot = S(39), margin = S(8), button = S(35);
            headerPanel.Bounds = new Rectangle(0, 0, width, head);
            brandLogo.Bounds = new Rectangle(side, S(12), S(34), S(34));
            int x = width - side;
            foreach (var b in new[] { settingsButton, languageToggleButton, insightsButton, updateButton, cancelWorkerButton })
            {
                bool show = b == updateButton ? updateAvailable && !busy : b == cancelWorkerButton ? busy && workerProcess != null :
                    b != languageToggleButton || width >= S(940) || (!updateAvailable && !busy);
                b.Visible = show;
                if (!show) continue;
                int w = b == settingsButton ? S(99) : b == languageToggleButton ? S(41) : b == insightsButton ? S(108) : b == updateButton ? S(116) : S(98);
                x -= w;
                b.Bounds = new Rectangle(x, (head - button) / 2, w, button);
                x -= S(5);
            }
            int statusWidth = S(137);
            steamStatusLabel.Bounds = new Rectangle(x - statusWidth - margin, 0, statusWidth, head - 1);
            int left = brandLogo.Right + S(11);
            int titleWidth = TextRenderer.MeasureText(titleLabel.Text, titleLabel.Font).Width + 4;
            titleLabel.Bounds = new Rectangle(left, 0, Math.Min(titleWidth, Math.Max(1, steamStatusLabel.Left - left - margin)), head - 1);
            versionLabel.Bounds = new Rectangle(titleLabel.Right + S(3), S(2), S(73), head - S(4));
            versionLabel.Visible = versionLabel.Right < steamStatusLabel.Left;
            progress.Bounds = new Rectangle(0, head - S(2), width, S(2));
            progress.BringToFront();

            int infoHeight = S(104);
            int detailsHeight = detailsExpanded ? S(75) : 0;
            int logRoom = Math.Max(S(48), height - head - foot - (onHome ? S(195) : infoHeight + detailsHeight + S(140) + achievementList.RowTemplate.Height));
            int logHeight = foot + (logExpanded ? Math.Min(logRoom, Math.Max(S(72), height / 5)) : 0);
            logCard.Bounds = new Rectangle(0, height - logHeight, width, logHeight);
            logToggleButton.Bounds = new Rectangle(side - S(6), S(3), S(118), foot - S(6));
            copyLogButton.Visible = logExpanded;
            copyLogButton.Bounds = new Rectangle(width - side - S(120), S(3), S(124), foot - S(6));
            int statusRight = logExpanded ? copyLogButton.Left - margin : width - side;
            statusLabel.Bounds = new Rectangle(statusRight - S(230), 1, S(230), foot - 1);
            hintLabel.Bounds = new Rectangle(logToggleButton.Right + margin, 1,
                Math.Max(1, statusLabel.Left - logToggleButton.Right - margin * 2), foot - 1);
            logViewport.Bounds = new Rectangle(side - S(10), foot, width - 2 * (side - S(10)), Math.Max(1, logHeight - foot));
            if (logExpanded) LayoutLog();

            int bodyHeight = Math.Max(1, height - logHeight - head);
            if (onHome)
            {
                libraryView.Bounds = new Rectangle(side, head, width - side * 2, bodyHeight);
                return;
            }
            workspace.Bounds = new Rectangle(side, head, width - side * 2, bodyHeight);
            int inner = workspace.Width;
            informationCard.Bounds = new Rectangle(0, 0, inner, infoHeight);
            gameCover.Bounds = coverFallback.Bounds = new Rectangle(0, S(16), S(151), S(71));
            x = inner;
            foreach (var b in new[] { detailsButton, scanButton, libraryButton })
            {
                int w = b == detailsButton ? S(38) : b == scanButton ? S(104) : S(116);
                x -= w;
                b.Bounds = new Rectangle(x, (infoHeight - S(38)) / 2, w, S(38));
                x -= margin;
            }
            left = gameCover.Right + S(16);
            int room = Math.Max(1, x - left - margin);
            gameValue.Bounds = new Rectangle(left, S(12), room, S(31));
            gameMeta.Bounds = new Rectangle(left + 1, S(44), room, S(21));
            int progressWidth = Math.Max(S(38), Math.Min(room - S(211), S(230)));
            achievementProgressTrack.Bounds = new Rectangle(left + 2, S(77), progressWidth, S(5));
            percentLabel.Bounds = new Rectangle(achievementProgressTrack.Right + S(5), S(67), S(48), S(24));
            progressLabel.Bounds = new Rectangle(percentLabel.Right + S(8), S(67), Math.Max(1, room - progressWidth - S(65)), S(24));
            technicalPanel.Bounds = new Rectangle(0, infoHeight, inner, Math.Max(1, detailsHeight));
            preflightButton.Bounds = new Rectangle(inner - S(128), S(5), S(122), S(31));
            browseButton.Bounds = new Rectangle(inner - S(128), S(38), S(122), S(31));
            pathBox.Bounds = new Rectangle(S(12), S(7), Math.Max(1, preflightButton.Left - S(23)), pathBox.PreferredHeight);
            dllValue.Bounds = new Rectangle(S(10), S(27), pathBox.Width, S(20));
            interfaceValue.Bounds = new Rectangle(S(10), S(47), pathBox.Width, S(21));

            int top = infoHeight + detailsHeight;
            achievementCard.Bounds = new Rectangle(0, top, inner, Math.Max(1, bodyHeight - top));
            toolbar.Bounds = new Rectangle(0, 0, inner, S(56));
            x = inner;
            foreach (var b in new[] { selectionMenuButton, sortButton })
            {
                int w = b == selectionMenuButton ? S(126) : S(141);
                x -= w;
                b.Bounds = new Rectangle(x, S(7), w, S(38));
                x -= margin;
            }
            bool narrow = inner < S(940);
            for (int i = filterButtons.Length - 1; i >= 0; i--)
            {
                int w = S(i == 0 ? 62 : i == 3 ? (narrow ? 87 : 110) : i == 2 ? 82 : 91);
                x -= w;
                filterButtons[i].Bounds = new Rectangle(x, S(7), w, S(38));
                x -= 1;
            }
            search.Bounds = new Rectangle(0, S(7), Math.Max(S(112), x - margin), S(38));
            int availableRows = Math.Max(1, achievementCard.Height - toolbar.Bottom - S(59));
            int rowHeight = Math.Max(1, achievementList.RowTemplate.Height);
            int spare = availableRows % rowHeight;
            int footerHeight = S(59) + (spare < S(28) ? spare : 0);
            footer.Bounds = new Rectangle(0, achievementCard.Height - footerHeight, inner, footerHeight);
            claimButton.Bounds = new Rectangle(inner - S(196), S(11), S(196), S(43));
            inspectButton.Bounds = new Rectangle(claimButton.Left - S(116), S(13), S(108), S(39));
            clearSelectionButton.Bounds = new Rectangle(inspectButton.Left - S(121), S(13), S(113), S(39));
            int textSpace = Math.Max(1, clearSelectionButton.Left - S(10));
            selectedCountLabel.Bounds = new Rectangle(0, S(9), textSpace, S(23));
            confirmationHintLabel.Bounds = new Rectangle(0, S(31), textSpace, S(23));
            achievementListHost.Bounds = new Rectangle(0, toolbar.Bottom, inner, Math.Max(1, footer.Top - toolbar.Bottom));
            UpdateAchievementScrollBar();
            QueueVisibleArtwork();
        }
        finally { rendering = false; }
    }

    private void UpdateAchievementScrollBar()
    {
        int total = achievementList.Rows.Count;
        int height = Math.Max(1, achievementListHost.ClientSize.Height);
        int width = Math.Max(1, achievementListHost.ClientSize.Width);
        int rowHeight = Math.Max(1, achievementList.RowTemplate.Height);
        int visible = Math.Max(1, height / rowHeight);
        int first = total == 0 ? 0 : Math.Max(0, achievementList.FirstDisplayedScrollingRowIndex);
        achievementScrollBar.SetRange(0, Math.Max(0, total - 1), visible, first);
        int scrollWidth = total > visible ? S(12) : 0;
        achievementScrollBar.Bounds = new Rectangle(width - scrollWidth, 0, scrollWidth, height);
        achievementList.Bounds = new Rectangle(0, 0, Math.Max(1, width - scrollWidth),
            total > visible ? Math.Min(height, visible * rowHeight) : height);
        bool reset = total == 0 && achievementList.Items.Count > 0 && !busy;
        bool separate = height >= S(93);
        emptyLabel.Bounds = new Rectangle(0, 0, reset && !separate ? Math.Max(1, width - S(175)) : width,
            Math.Max(1, height - (reset && separate ? S(41) : 0)));
        resetFilterButton.Bounds = new Rectangle(separate ? (width - S(157)) / 2 : width - S(163),
            separate ? height / 2 + S(12) : Math.Max(0, (height - S(34)) / 2), S(157), S(34));
        resetFilterButton.Visible = reset;
        if (reset) resetFilterButton.BringToFront();
    }
    private void SetLogExpanded(bool expanded)
    {
        logExpanded = expanded;
        logViewport.Visible = expanded;
        RefreshDisclosure();
        PerformLayout();
    }
    private void RefreshDisclosure()
    {
        technicalPanel.Visible = detailsExpanded;
        detailsButton.IconKind = detailsExpanded ? Glyph.Up : Glyph.Info;
        detailsButton.AccessibleName = detailsExpanded ? L("Ẩn thông tin kỹ thuật", "Hide technical details") :
            L("Thông tin kỹ thuật và kiểm tra Steam", "Technical details and Steam preflight");
        informationToolTip.SetToolTip(detailsButton, detailsButton.AccessibleName);
        logToggleButton.IconKind = logExpanded ? Glyph.Down : Glyph.Log;
        logToggleButton.Text = logExpanded ? L("Ẩn nhật ký", "Hide log") : L("Nhật ký", "Activity log");
        hintLabel.Text = onHome ? L("Ctrl+F  Tìm game      F5  Làm mới", "Ctrl+F  Find game      F5  Refresh") :
            L("Ctrl+L  Thư viện      Ctrl+F  Tìm kiếm      F5  Quét lại", "Ctrl+L  Library      Ctrl+F  Search      F5  Rescan");
    }
    private void LayoutLog()
    {
        int width = Math.Max(1, logViewport.ClientSize.Width - logViewport.Padding.Horizontal);
        int height = Math.Max(1, logViewport.ClientSize.Height - logViewport.Padding.Vertical);
        int lines = Math.Max(0, logBox.Lines.Length);
        int visible = Math.Max(1, height / Math.Max(1, logBox.Font.Height));
        logScrollBar.SetRange(0, Math.Max(0, lines - 1), visible, Math.Min(logScrollBar.Value, Math.Max(0, lines - visible)));
        int bar = logScrollBar.Visible ? 12 : 0;
        logBox.Bounds = new Rectangle(logViewport.Padding.Left, logViewport.Padding.Top, Math.Max(1, width - bar - 4), height);
        logScrollBar.Bounds = new Rectangle(logViewport.Padding.Left + width - bar, logViewport.Padding.Top, bar, height);
        logScrollBar.BringToFront();
    }

    private static Image LoadBrandLogo()
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("UmiBrandLogo"))
        {
            if (stream == null) return null;
            using (Image image = Image.FromStream(stream)) return new Bitmap(image);
        }
    }


    private void ShowLibrary(bool home)
    {
        if (busy && home) return;
        onHome = home;
        workspace.Visible = !home;
        libraryView.Visible = home;
        if (home)
        {
            libraryView.AllowResume(!string.IsNullOrEmpty(pathBox.Text));
            libraryView.RestoreGame(detectedGame == null ? null : detectedGame.AppId);
        }
        RefreshDisclosure();
        UpdateStatus(statusKey);
        PerformLayout();
        if (!home && achievementList.VisibleCount > 0) achievementList.Focus();
    }
    private bool ConfirmDiscard()
    {
        if (achievementList.CheckedCount == 0) return true;
        return MessageBox.Show(this, L("Quét lại sẽ bỏ các mục đã chọn. Tiếp tục?", "Scanning will clear the current selection. Continue?"),
            L("Đang có mục đã chọn", "Unsubmitted selection"), MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
    private void ChooseGame(SteamInstalledGame game)
    {
        if (busy || game == null) return;
        if (detectedGame != null && string.Equals(pathBox.Text, game.Folder, StringComparison.OrdinalIgnoreCase)
            && (achievementList.Items.Count > 0 || statusKey == "empty-game"))
        { ShowLibrary(false); return; }
        if (!ConfirmDiscard()) return;
        if (!Directory.Exists(game.Folder))
        {
            MessageBox.Show(this, L("Thư mục game không còn tồn tại. Hãy làm mới thư viện.", "This game folder is missing. Refresh your library."),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        GameLibraryPreferences.MarkRecent(game.AppId);
        pathBox.Text = game.Folder;
        pendingTitle = game.Name;
        DetectSelectedGameCore();
    }
    private void DetectSelectedGame()
    {
        if (busy || !ConfirmDiscard()) return;
        pendingTitle = detectedGame == null ? Path.GetFileName(pathBox.Text) : detectedGame.Name;
        DetectSelectedGameCore();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F) && !busy)
        {
            if (onHome) libraryView.FocusSearch(); else { searchBox.Focus(); searchBox.SelectAll(); }
            return true;
        }
        if (keyData == (Keys.Control | Keys.L) && !busy)
        { ShowLibrary(true); libraryView.FocusSearch(); return true; }
        if (keyData == Keys.F5 && !busy)
        {
            if (onHome) libraryView.Discover();
            else if (scanButton.Enabled) DetectSelectedGame();
            return true;
        }
        if (!busy && keyData == Keys.Escape)
        {
            if (onHome && libraryView.Search.Input.TextLength != 0) libraryView.Search.Input.Clear();
            else if (onHome && !string.IsNullOrWhiteSpace(pathBox.Text)) ShowLibrary(false);
            else if (!onHome && (searchBox.TextLength > 0 || currentFilter != 0)) ResetFilters();
            else if (logExpanded) SetLogExpanded(false);
            else if (detailsExpanded && !onHome) { detailsExpanded = false; RefreshDisclosure(); PerformLayout(); }
            else if (!onHome) ShowLibrary(true);
            else return base.ProcessCmdKey(ref msg, keyData);
            return true;
        }
        if (!onHome && keyData == Keys.Enter && achievementList.ContainsFocus && !busy)
        { ShowInspector(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void OpenSettings(object sender, EventArgs e)
    {
        if (busy) return;
        using (SettingsDialog dialog = new SettingsDialog(English, SetLanguage)) dialog.ShowDialog(this);
    }
    private void SetLanguage(bool value)
    {
        english = value;
        UserPreferences.Save("english", value);
        ApplyLanguage();
    }
    private void ApplyLanguage()
    {
        libraryView.SetLanguage(English);
        languageToggleButton.Text = English ? "VI" : "EN";
        languageToggleButton.AccessibleName = L("Switch to English", "Chuyển sang tiếng Việt");
        informationToolTip.SetToolTip(languageToggleButton, languageToggleButton.AccessibleName);
        insightsButton.Text = L("Thống kê", "Insights");
        settingsButton.Text = L("Cài đặt", "Settings");
        cancelWorkerButton.Text = L("Dừng", "Cancel");
        updateButton.Text = L("Bản mới", "Update");
        informationToolTip.SetToolTip(updateButton, L("Cập nhật lên ", "Update to ") + latestTag);
        libraryButton.Text = L("Thư viện", "Library");
        informationToolTip.SetToolTip(libraryButton, L("Đổi game (Ctrl+L)", "Switch games (Ctrl+L)"));
        scanButton.Text = L("Quét lại", "Rescan");
        browseButton.Text = L("Thư mục", "Browse");
        preflightButton.Text = L("Kiểm tra", "Preflight");
        pathBox.AccessibleName = L("Thư mục cài game", "Game folder");
        selectionMenuButton.Text = L("Chọn nhanh", "Quick select");
        filterButtons[0].Text = L("Tất cả", "All");
        filterButtons[1].Text = L("Chưa mở", "Locked");
        filterButtons[2].Text = L("Đã mở", "Unlocked");
        search.SetCue(L("Tìm thành tựu", "Find achievements"), L("Xóa tìm kiếm", "Clear search"));
        informationToolTip.SetToolTip(searchBox, L("Tìm tên, mô tả hoặc API ID (Ctrl+F)", "Search name, description or API ID (Ctrl+F)"));
        resetFilterButton.Text = L("Xóa bộ lọc", "Reset filters");
        clearSelectionButton.Text = L("Bỏ chọn", "Clear all");
        inspectButton.Text = L("Chi tiết", "Details");
        copyLogButton.Text = L("Sao chép", "Copy log");
        logBox.AccessibleName = L("Nhật ký hoạt động", "Activity log");
        logScrollBar.AccessibleName = L("Cuộn nhật ký", "Activity log scrollbar");
        achievementScrollBar.AccessibleName = L("Cuộn thành tựu", "Achievement scrollbar");
        achievementList.English = English;
        foreach (var item in achievementList.Items) item.English = English;
        UpdateSortButton();
        RefreshDisclosure();
        SetInformation(detectedGame);
        ApplyAchievementFilter();
        RefreshSteam();
        UpdateStatus(statusKey);
        PerformLayout();
    }
    private void ThemeChanged(object sender, EventArgs e)
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { BeginInvoke(new Action(ApplyTheme)); return; }
        ApplyTheme();
    }
    private void ApplyTheme()
    {
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        versionLabel.ForeColor = gameMeta.ForeColor = progressLabel.ForeColor = confirmationHintLabel.ForeColor =
            dllValue.ForeColor = interfaceValue.ForeColor = emptyLabel.ForeColor = hintLabel.ForeColor = UiTheme.MutedText;
        percentLabel.ForeColor = UiTheme.Success;
        technicalPanel.BackColor = pathBox.BackColor = gameCover.BackColor = coverFallback.BackColor = UiTheme.SurfaceMuted;
        pathBox.ForeColor = logBox.ForeColor = UiTheme.Text;
        achievementProgressTrack.BackColor = UiTheme.Border;
        achievementProgressFill.BackColor = UiTheme.Success;
        progress.BackColor = UiTheme.Primary;
        achievementListHost.BackColor = emptyLabel.BackColor = UiTheme.Surface;
        foreach (var b in new[] { settingsButton, insightsButton, languageToggleButton, logToggleButton, copyLogButton,
            clearSelectionButton, inspectButton, sortButton })
        {
            UiTheme.StyleButton(b, UmiButtonStyle.Ghost);
            b.BackColor = UiTheme.Canvas;
            b.ForeColor = b == logToggleButton || b == copyLogButton ? UiTheme.MutedText : UiTheme.Text;
        }
        logCard.BackColor = logBox.BackColor = logViewport.BackColor = UiTheme.Canvas;
        foreach (var b in new[] { logToggleButton, copyLogButton })
            b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = UiTheme.Canvas;
        foreach (var b in new[] { libraryButton, scanButton, detailsButton, browseButton, preflightButton,
            cancelWorkerButton, selectionMenuButton, resetFilterButton })
            UiTheme.StyleButton(b, UmiButtonStyle.Secondary);
        UiTheme.StyleButton(claimButton, UmiButtonStyle.Primary);
        UiTheme.StyleButton(updateButton, UmiButtonStyle.Accent);
        foreach (var b in filterButtons) UiTheme.StyleButton(b, UmiButtonStyle.Ghost);
        achievementList.RefreshTheme();
        achievementScrollBar.RefreshTheme();
        logScrollBar.RefreshTheme();
        libraryView.RefreshTheme();
        search.RefreshTheme();
        ApplyLanguage();
        Invalidate(true);
    }
    private void RefreshSteam()
    {
        var processes = Process.GetProcessesByName("steam");
        online = processes.Length != 0;
        foreach (var p in processes) p.Dispose();
        steamStatusLabel.Text = online ? L("Steam đang chạy", "Steam running") : L("Steam chưa mở", "Steam not running");
        steamStatusLabel.ForeColor = online ? UiTheme.Success : UiTheme.Warning;
    }
    private async Task RefreshUpdateBadge()
    {
        try
        {
            AppRelease release = await AppUpdate.CheckAsync();
            if (IsDisposed || Disposing || release == null || !release.IsNewerThanCurrent) return;
            latestTag = release.Tag;
            updateAvailable = true;
            informationToolTip.SetToolTip(updateButton, L("Cập nhật lên ", "Update to ") + latestTag);
            PerformLayout();
            AppendLog(L("Có bản cập nhật ", "Update available ") + latestTag);
        }
        catch (Exception error)
        {
            if (!IsDisposed && !Disposing) AppendLog(L("Chưa thể kiểm tra cập nhật. ", "Update unavailable. ") + error.Message);
        }
    }
    private void ShowPreflight(object sender, EventArgs e)
    {
        RefreshSteam();
        var details = SteamPreflight.Inspect(detectedGame, online, English);
        MessageBox.Show(this, string.Join(Environment.NewLine + Environment.NewLine, details),
            L("Kiểm tra Steam", "Steam preflight"), MessageBoxButtons.OK,
            details.Any(line => line.StartsWith("[!]")) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }
    private void ShowInspector()
    {
        AchievementItem item = achievementList.SelectedItem;
        if (busy || item == null || !achievementList.Enabled) return;
        using (var details = new AchievementInspector(item, GetAchievementImage(item), English)) details.ShowDialog(this);
    }
    private void SetInformation(DetectedGame game)
    {
        gameValue.Text = game == null ? (pendingTitle ?? L("Chọn game", "Choose a game")) : game.Name;
        gameMeta.Text = game == null ? (busy ? L("Đang nhận diện game…", "Detecting game…") :
            L("Chưa có thông tin game", "Game information unavailable")) :
            "AppID " + game.AppId + "   ·   " + game.Architecture + (game.UsesCompatibilityProvider ? L("   ·   Chế độ tương thích", "   ·   Compatibility mode") : "");
        dllValue.Text = game == null ? "" : "Steam API   " + game.SteamApiPath + (string.IsNullOrEmpty(game.SteamApiArchiveEntry) ? "" : "  /  " + game.SteamApiArchiveEntry);
        interfaceValue.Text = game == null ? "" : "User Stats   " + game.InterfaceVersion;
        informationToolTip.SetToolTip(pathBox, pathBox.Text);
        foreach (var b in new[] { gameValue, gameMeta, dllValue, interfaceValue }) informationToolTip.SetToolTip(b, b.Text);
    }

    private void ShowSelectionMenu(object sender, EventArgs e)
    {
        selectionMenu.Items.Clear();
        int n = achievementList.VisibleLockedCount;
        ToolStripItem pick = selectionMenu.Items.Add(L("Chọn mục chưa mở đang hiện", "Select visible locked") + " (" + n + ")");
        pick.Enabled = n > 0;
        pick.Click += delegate { if (!busy) achievementList.SetChecks(i => !i.Achieved); };
        ToolStripItem dismiss = selectionMenu.Items.Add(L("Bỏ chọn các mục đang hiện", "Deselect visible"));
        dismiss.Enabled = achievementList.VisibleCheckedCount > 0;
        dismiss.Click += delegate { if (!busy) achievementList.SetChecks(i => false); };
        ToolStripItem all = selectionMenu.Items.Add(L("Bỏ chọn tất cả", "Clear all"));
        all.Enabled = achievementList.CheckedCount != 0;
        all.Click += delegate { if (!busy) achievementList.ClearChecks(); };
        selectionMenu.Show(selectionMenuButton, new Point(0, selectionMenuButton.Height));
    }
    private string[] SortNames()
    {
        return English ? new[] { "Default", "Name A–Z", "Locked first", "Unlocked first", "Rarest first", "Common first" } :
            new[] { "Mặc định", "Tên A–Z", "Chưa mở", "Đã mở", "Hiếm nhất", "Phổ biến" };
    }
    private void ShowSortMenu(object sender, EventArgs e)
    {
        sortMenu.Items.Clear();
        string[] names = SortNames();
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(names[i]) { Checked = i == achievementList.SortMode };
            item.Click += delegate {
                if (busy) return;
                achievementList.SortMode = index;
                UpdateSortButton();
                UpdateSelectionSummary();
                QueueVisibleArtwork();
            };
            sortMenu.Items.Add(item);
        }
        sortMenu.Show(sortButton, new Point(0, sortButton.Height));
    }
    private void UpdateSortButton()
    {
        sortButton.Text = SortNames()[achievementList.SortMode];
        sortButton.AccessibleName = L("Sắp xếp theo ", "Sort by ") + sortButton.Text;
        informationToolTip.SetToolTip(sortButton, sortButton.AccessibleName);
    }
    private void SetFilter(int filter)
    {
        if (busy) return;
        // "Selected" must show even the checks hidden by the previous search.
        currentFilter = filter;
        if (filter == 3 && searchBox.TextLength > 0) searchBox.Clear();
        else ApplyAchievementFilter();
    }
    private void ResetFilters()
    {
        currentFilter = 0;
        if (searchBox.TextLength > 0) searchBox.Clear(); else ApplyAchievementFilter();
    }
    private void ApplyAchievementFilter()
    {
        achievementList.ApplyFilter(searchBox.Text, currentFilter);
        for (int i = 0; i < filterButtons.Length; i++)
        {
            bool active = i == currentFilter;
            filterButtons[i].BackColor = active ? UiTheme.Mix(UiTheme.SurfaceMuted, UiTheme.Primary, 17) : UiTheme.Canvas;
            filterButtons[i].ForeColor = active ? UiTheme.AccentInk : UiTheme.MutedText;
            filterButtons[i].FlatAppearance.MouseOverBackColor = active ? UiTheme.Mix(UiTheme.SurfaceMuted, UiTheme.Primary, 24) : UiTheme.Surface;
            filterButtons[i].AccessibleDescription = active ? L("Đang dùng", "Active filter") : "";
        }
        UpdateSelectionSummary();
        UpdateAchievementDescription();
        QueueVisibleArtwork();
    }
    private void UpdateStatus(string key)
    {
        statusKey = key;
        statusLabel.Text = onHome ? L("Chỉ đọc khi quét", "Read-only scans") :
            key == "scanning" ? L("Đang quét…", "Scanning…") :
            key == "claiming" ? L("Đang mở thành tựu…", "Claiming…") :
            key == "complete" ? L("Đã quét xong", "Scan complete") :
            key == "empty-game" ? L("Không có thành tựu", "No achievements") :
            key == "interrupted" ? L("Đã dừng. Hãy quét lại", "Stopped. Rescan to verify") :
            key == "failed" ? L("Có lỗi. Xem nhật ký", "Failed. Check activity log") : L("Sẵn sàng", "Ready");
        statusLabel.ForeColor = onHome ? UiTheme.MutedText : key == "failed" || key == "interrupted" ? UiTheme.Warning :
            key == "scanning" || key == "claiming" ? UiTheme.Cyan : UiTheme.Success;
        UpdateSelectionSummary();
    }
    private void SetBusy(bool value)
    {
        busy = value;
        progress.Visible = busy;
        libraryView.Enabled = !busy;
        foreach (var c in new Control[] { browseButton, libraryButton, pathBox, languageToggleButton,
            settingsButton, preflightButton, insightsButton, updateButton, detailsButton }) c.Enabled = !busy;
        cancelWorkerButton.Enabled = workerProcess != null && string.IsNullOrEmpty(workerStopReason);
        scanButton.Enabled = !busy && Directory.Exists(pathBox.Text);
        SetAchievementControlsEnabled(!busy && achievementList.Items.Count > 0);
        UpdateClaimButtonState();
        PerformLayout();
    }
    private void SetAchievementControlsEnabled(bool enabled)
    {
        enabled = enabled && !busy;
        achievementList.Enabled = achievementScrollBar.Enabled = selectionMenuButton.Enabled =
            sortButton.Enabled = searchBox.Enabled = clearSelectionButton.Enabled = enabled;
        search.Enabled = enabled;
        foreach (var b in filterButtons) b.Enabled = enabled;
        UpdateAchievementDescription();
    }
    private void UpdateClaimButtonState()
    {
        if (currentFilter == 3 && !busy) achievementList.ApplyFilter(searchBox.Text, 3);
        UpdateSelectionSummary();
        QueueVisibleArtwork();
    }
    private void UpdateSelectionSummary()
    {
        int total = achievementList.Items.Count;
        int unlocked = achievementList.UnlockedCount;
        int selected = achievementList.CheckedCount;
        int hidden = selected - achievementList.VisibleCheckedCount;
        int remaining = total - unlocked;
        bool valid = total > 0 && detectedGame != null;
        bool actionable = valid && !busy && workerProcess == null && !detectingGame && achievementList.Enabled;
        bool canClaim = actionable && selected > 0;
        claimButton.Enabled = canClaim;
        clearSelectionButton.Visible = selected > 0;
        clearSelectionButton.Enabled = actionable && selected > 0;
        inspectButton.Enabled = actionable && achievementList.SelectedItem != null;
        filterButtons[3].Text = L("Đã chọn", "Selected") + (selected > 0 && selected < 100 ? " " + selected : "");
        filterButtons[3].AccessibleName = L("Đã chọn ", "Selected ") + selected;
        selectedCountLabel.Text = selected > 0 ?
            selected + L(" đã chọn", " selected") + (hidden > 0 ? "  ·  " + hidden + L(" đang ẩn", " hidden") : "") :
            total > 0 ? (achievementList.VisibleCount + "/" + total + L(" thành tựu", " achievements")) : L("Thành tựu", "Achievements");
        confirmationHintLabel.Text = busy ? statusLabel.Text :
            hidden > 0 ? L("Bấm Đã chọn để xem cả các mục đang ẩn.", "Use Selected to review hidden items.") :
            selected > 0 ? L("Bạn sẽ xem lại danh sách trước khi xác nhận.", "Review the list before confirming.") :
            remaining > 0 ? L("Đánh dấu các thành tựu bạn muốn mở.", "Check the achievements you want to unlock.") :
            total > 0 ? L("Bạn đã mở hết thành tựu của game này.", "All achievements are unlocked.") :
            L("Quét game không thay đổi hồ sơ Steam.", "Scanning leaves your Steam profile unchanged.");
        claimButton.Text = selected > 0 ? (selected >= 1000 ? L("Xem lại", "Review") : L("Xem lại và mở", "Review & claim")) + " (" + selected + ")" :
            L("Mở thành tựu", "Claim selected");
        percentLabel.Text = total > 0 ? (unlocked * 100.0 / total).ToString("0.#") + "%" : "";
        progressLabel.Text = total > 0 ? unlocked + "/" + total + L(" đã mở", " unlocked") : "";
        achievementProgressTrack.Visible = valid;
        UpdateAchievementProgress();
        bool isEmpty = achievementList.VisibleCount == 0;
        emptyLabel.Visible = isEmpty;
        achievementList.Visible = !isEmpty;
        emptyLabel.Text = statusKey == "scanning" ? L("Đang đọc thành tựu từ Steam…", "Reading achievements from Steam…") :
            total > 0 && currentFilter == 3 && selected == 0 ? L("Bạn chưa chọn thành tựu nào.", "No achievements selected.") :
            total > 0 ? L("Không có thành tựu phù hợp.", "No matching achievements.") :
            statusKey == "empty-game" ? L("Steam báo game này không có thành tựu.\nVề Thư viện để chọn game khác.", "Steam reports no achievements for this game.\nReturn to the library to choose another game.") :
            statusKey == "failed" ? L("Không tải được thành tựu.\nXem Nhật ký rồi thử Quét lại.", "Couldn’t load achievements.\nCheck the activity log and rescan.") :
            statusKey == "interrupted" ? L("Đã dừng quét. Bấm Quét lại để tiếp tục.", "Scan stopped. Rescan to start again.") : "";
        achievementList.AccessibleDescription = isEmpty ? emptyLabel.Text : selectedCountLabel.Text;
        UpdateAchievementScrollBar();
    }
    private void UpdateAchievementProgress()
    {
        int total = achievementList.Items.Count;
        int width = achievementProgressTrack.ClientSize.Width;
        int filled = total == 0 ? 0 : (int)Math.Round(width * achievementList.UnlockedCount / (double)total);
        achievementProgressFill.Bounds = new Rectangle(0, 0, Math.Max(0, Math.Min(width, filled)), achievementProgressTrack.ClientSize.Height);
    }
    private void UpdateAchievementDescription()
    {
        var item = achievementList.SelectedItem;
        inspectButton.Enabled = !busy && achievementList.Enabled && item != null;
        informationToolTip.SetToolTip(inspectButton, item == null ? L("Chọn một dòng để xem chi tiết", "Select a row to inspect it") :
            item.Name + "  ·  " + item.Id + "  (Enter)");
    }
}
}
