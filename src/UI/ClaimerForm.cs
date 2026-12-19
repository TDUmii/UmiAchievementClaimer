using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
// Steam worker orchestration and artwork ownership. The native UI lives in ClaimerForm.Layout.cs.
internal sealed partial class ClaimerForm : Form
{
    private readonly List<AchievementItem> pendingRows = new List<AchievementItem>();
    private Image cachedCover;
    private bool invalidList, workerReportedListSuccess;
    private int expectedRows;
    private readonly System.Windows.Forms.Timer workerTimer = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer updateCheckTimer = new System.Windows.Forms.Timer();
    private readonly Stopwatch workerClock = new Stopwatch();
    private string workerStopReason;
    private int lastVerifiedCount = -1;
    private int lastAcceptedCount;

    private readonly ToolTip informationToolTip = new ToolTip();
    private DetectedGame detectedGame;
    private Process workerProcess;
    private bool detectingGame;
    private string extractedWorker;
    private string extractedSteamApiDirectory;
    private string selectedAchievementFile;
    private string workerOperation;
    private int lastClaimCount;
    private int currentFilter;
    private bool logExpanded;
    private bool detailsExpanded;
    private string statusKey = "ready";
    private SteamArtwork steamArtwork;
    private readonly Dictionary<string, Image> achievementImages = new Dictionary<string, Image>(StringComparer.Ordinal);
    private readonly HashSet<string> pendingArtwork = new HashSet<string>(StringComparer.Ordinal);
    private int artworkGeneration;

    private void ClearArtwork()
    {
        artworkGeneration++;
        gameCover.Image = null;
        gameCover.Visible = false;
        if (steamArtwork != null) { steamArtwork.Dispose(); steamArtwork = null; }
        foreach (Image image in achievementImages.Values) image.Dispose();
        achievementImages.Clear();
        pendingArtwork.Clear();
        if (cachedCover != null) { cachedCover.Dispose(); cachedCover = null; }
        coverFallback.Visible = true;
    }

    private async void LoadGameArtwork(string appId)
    {
        int generation = artworkGeneration;
        SteamArtwork loaded;
        try { loaded = await SteamArtwork.LoadAsync(appId); }
        catch (Exception) { return; }
        if (IsDisposed || Disposing || generation != artworkGeneration) { loaded.Dispose(); return; }
        steamArtwork = loaded;
        gameCover.Image = loaded.Cover ?? cachedCover;
        gameCover.Visible = gameCover.Image != null;
        coverFallback.Visible = gameCover.Image == null;
        QueueVisibleArtwork();
        achievementList.Invalidate();
    }

    private string GetAchievementIconUrl(AchievementItem item)
    {
        if (steamArtwork == null) return null;
        Dictionary<string, string> urls = item.Achieved ? steamArtwork.IconUrls : steamArtwork.LockedIconUrls;
        string url;
        if (!string.IsNullOrEmpty(item.Id) && urls.TryGetValue("id:" + item.Id, out url)) return url;
        if (!string.IsNullOrEmpty(item.Name) && urls.TryGetValue("name:" + item.Name, out url)) return url;
        if (!item.Achieved)
        {
            if (!string.IsNullOrEmpty(item.Id) && steamArtwork.IconUrls.TryGetValue("id:" + item.Id, out url)) return url;
            if (!string.IsNullOrEmpty(item.Name) && steamArtwork.IconUrls.TryGetValue("name:" + item.Name, out url)) return url;
        }
        return null;
    }

    private Image GetAchievementImage(AchievementItem item)
    {
        string url = GetAchievementIconUrl(item);
        Image image;
        return url != null && achievementImages.TryGetValue(url, out image) ? image : null;
    }

    private void QueueVisibleArtwork()
    {
        if (steamArtwork == null || onHome || achievementList.Rows.Count == 0 || IsDisposed || Disposing || resourcesReleased) return;
        int first = Math.Max(0, achievementList.FirstDisplayedScrollingRowIndex);
        int count = Math.Max(1, achievementList.DisplayedRowCount(true));
        for (int index = first; index < Math.Min(achievementList.Rows.Count, first + count + 1); index++)
        {
            AchievementItem item = achievementList.Rows[index].Tag as AchievementItem;
            if (item == null) continue;
            string url = GetAchievementIconUrl(item);
            if (url != null && !achievementImages.ContainsKey(url) && pendingArtwork.Add(url))
                LoadAchievementIcon(url, artworkGeneration);
        }
    }

    private async void LoadAchievementIcon(string url, int generation)
    {
        Image image;
        try { image = await SteamArtwork.LoadImageAsync(url); }
        catch (Exception) { return; }
        if (IsDisposed || Disposing || generation != artworkGeneration)
        {
            if (image != null) image.Dispose();
            return;
        }
        // Keep unsuccessful requests in the pending set for this scan, avoiding repeated offline retries.
        if (image == null) return;
        pendingArtwork.Remove(url);
        achievementImages[url] = image;
        achievementList.Invalidate();
    }

    private void OpenInsights(object sender, EventArgs e)
    {
        if (workerProcess != null || detectingGame) return;
        using (InsightsDialog dashboard = new InsightsDialog(
            detectedGame == null ? null : detectedGame.AppId, achievementList.Items, English))
        {
            if (dashboard.ShowDialog(this) == DialogResult.Retry && detectedGame != null && ConfirmDiscard())
            {
                ShowLibrary(false);
                LoadAchievements();
            }
        }
    }

    private async void LoadGlobalRarity(string appId)
    {
        rarityAppId = appId;
        int generation = artworkGeneration;
        Dictionary<string, double> data = await SteamRarity.FetchAsync(appId);
        if (IsDisposed || Disposing || generation != artworkGeneration || rarityAppId != appId || detectedGame == null || detectedGame.AppId != appId) return;
        foreach (AchievementItem item in achievementList.Items)
        {
            double percent;
            item.GlobalPercent = data.TryGetValue(item.Id, out percent) ? percent : -1;
        }
        if (achievementList.SortMode >= 4) ApplyAchievementFilter();
        else achievementList.Invalidate();
        AppendLog(L("Độ hiếm: ", "Rarity: ") + data.Count + L(" mục có dữ liệu công khai.", " public data points."));
    }

    private void BrowseForGame(object sender, EventArgs e)
    {
        if (busy || workerProcess != null) return;
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = L("Chọn thư mục cài đặt của game Steam", "Select the Steam game installation folder");
            dialog.ShowNewFolderButton = false;
            if (Directory.Exists(pathBox.Text))
                dialog.SelectedPath = pathBox.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK && ConfirmDiscard())
            {
                pathBox.Text = dialog.SelectedPath;
                pendingTitle = Path.GetFileName(dialog.SelectedPath);
                DetectSelectedGameCore();
            }
        }
    }

    private async void DetectSelectedGameCore()
    {
        if (workerProcess != null) return;
        if (detectingGame) return;
        detectingGame = true;
        detailsExpanded = false;
        ShowLibrary(false);
        ResetFilters();
        string scanPath = pathBox.Text;
        bool scanEnglish = English;
        SetBusy(true);
        UpdateStatus("scanning");
        claimButton.Enabled = false;
        ClearArtwork();
        rarityAppId = null;
        achievementList.ClearItems();
        SetAchievementControlsEnabled(false);
        detectedGame = null;
        SetInformation(null);
        AppendLog(L("Đang quét: ", "Scanning: ") + pathBox.Text);
        try
        {
            detectedGame = await Task.Run(() => SteamGameDetector.Detect(scanPath, scanEnglish));
            if (IsDisposed || Disposing) return;
            detectingGame = false;
            SetInformation(detectedGame);
            Image local = libraryView.FindCover(detectedGame.AppId);
            if (local != null)
            {
                cachedCover = new Bitmap(local);
                gameCover.Image = cachedCover;
                gameCover.Visible = true;
                coverFallback.Visible = false;
            }
            LoadGameArtwork(detectedGame.AppId);
            AppendLog(L("Nhận diện thành công: ", "Detected successfully: ") + detectedGame.Name + " (AppID " + detectedGame.AppId + ", " + detectedGame.Architecture + ")");
            if (detectedGame.UsesCompatibilityProvider)
                AppendLog(L("Đang dùng Steam API compatibility provider: ", "Using Steam API compatibility provider: ") + detectedGame.SteamApiPath);
            LoadAchievements();
        }
        catch (Exception error)
        {
            if (IsDisposed || Disposing) return;
            detectingGame = false;
            SetBusy(false);
            UpdateStatus("failed");
            AppendLog(L("LỖI NHẬN DIỆN: ", "DETECTION ERROR: ") + error.Message);
            SetInformation(null);
            SetLogExpanded(true);
        }
    }

    private void LoadAchievements()
    {
        if (detectedGame == null || workerProcess != null)
            return;
        RefreshSteam();
        if (!online)
        {
            SetBusy(false);
            UpdateStatus("failed");
            AppendLog(L("Không thể tải thành tựu vì Steam chưa chạy.", "Cannot load achievements because Steam is not running."));
            MessageBox.Show(
                L("Hãy mở Steam ở chế độ trực tuyến rồi bấm Quét lại để tải danh sách thành tựu.", "Start Steam in Online mode, then click Scan again to load the achievement list."),
                L("Steam chưa mở", "Steam is not running"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        achievementList.ClearItems();
        if (currentFilter == 3) ResetFilters();
        SetAchievementControlsEnabled(false);
        AppendLog(L("Đang tải danh sách achievement - thao tác này chỉ đọc, không unlock.", "Loading achievements - this is read-only and does not unlock anything."));
        StartWorker("list", null);
    }

    private void StartWorker(string operation, string selectionPath)
    {
        bool workerStarted = false;
        workerStopReason = null;
        workerReportedListSuccess = workerReportedEmptyGame = false;
        pendingRows.Clear();
        expectedRows = -1;
        invalidList = false;
        lastVerifiedCount = -1;
        lastAcceptedCount = 0;
        try
        {
            extractedWorker = ExtractWorker(detectedGame.Architecture);
            string workerSteamApiPath = PrepareSteamApi(detectedGame);
            string arguments = Quote(detectedGame.AppId) + " " + Quote(detectedGame.Name) + " "
                + Quote(workerSteamApiPath) + " " + Quote(detectedGame.InterfaceVersion) + " "
                + Quote(detectedGame.RootDirectory) + " " + Quote(English ? "en" : "vi") + " " + Quote(operation);
            if (!string.IsNullOrEmpty(selectionPath))
                arguments += " " + Quote(selectionPath);

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = extractedWorker,
                Arguments = arguments,
                WorkingDirectory = detectedGame.RootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            workerOperation = operation;
            workerProcess = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            workerProcess.OutputDataReceived += WorkerOutput;
            workerProcess.ErrorDataReceived += WorkerOutput;
            workerProcess.Exited += WorkerExited;
            SetBusy(true);
            UpdateStatus(operation == "list" ? "scanning" : "claiming");
            progress.BackColor = UiTheme.Cyan;
            workerStarted = workerProcess.Start();
            if (!workerStarted) throw new InvalidOperationException("Worker did not start.");
            workerProcess.BeginOutputReadLine();
            workerProcess.BeginErrorReadLine();
            workerClock.Restart();
            workerTimer.Start();
            cancelWorkerButton.Visible = true;
        }
        catch (Exception error)
        {
            AppendLog(L("LỖI KHỞI CHẠY WORKER: ", "WORKER START ERROR: ") + error.Message);
            // A started worker retains its context until WorkerExited completes on the UI thread.
            if (workerStarted) return;
            progress.BackColor = UiTheme.Cyan;
            if (workerProcess != null) workerProcess.Dispose();
            workerProcess = null;
            workerTimer.Stop();
            workerClock.Reset();
            SetBusy(false);
            UpdateStatus("failed");
            CleanupWorker();
            SetAchievementControlsEnabled(achievementList.Items.Count > 0);
            UpdateClaimButtonState();
        }
    }

    private void StopWorker(bool timeout)
    {
        if (workerProcess == null || !string.IsNullOrEmpty(workerStopReason)) return;
        try
        {
            if (workerProcess.HasExited) return;
            workerStopReason = timeout ? "timeout" : "cancelled";
            cancelWorkerButton.Enabled = false;
            AppendLog(timeout
                ? L("Worker quá thời gian cho phép, đang dừng. Nếu đang Claim, kết quả chưa chắc chắn.",
                    "Worker timed out and is stopping. Any in-progress claim may have an uncertain outcome.")
                : L("Đã yêu cầu hủy worker. Nếu đang Claim, hãy kiểm tra lại trạng thái trong Steam.",
                    "Worker cancellation requested. If claiming, verify the state again in Steam."));
            workerProcess.Kill();
        }
        catch (InvalidOperationException) { workerStopReason = null; }
        catch (Exception error) { AppendLog(error.Message); }
    }

    private AchievementItem ParseAchievement(string line)
    {
        string[] fields = line.Substring("ACHIEVEMENT=".Length).Split('|');
        if ((fields.Length != 5 && fields.Length != 6) || (fields[1] != "0" && fields[1] != "1"))
            throw new FormatException(L("Dòng achievement không hợp lệ.", "Invalid achievement row."));
        return new AchievementItem
        {
            Achieved = fields[1] == "1",
            Id = Encoding.UTF8.GetString(Convert.FromBase64String(fields[2])),
            Name = Encoding.UTF8.GetString(Convert.FromBase64String(fields[3])),
            Description = Encoding.UTF8.GetString(Convert.FromBase64String(fields[4])),
            English = English,
            UnlockUnix = fields.Length == 6 ? ParseUnlockTime(fields[5]) : 0
        };
    }

    private static long ParseUnlockTime(string raw)
    {
        long result;
        return long.TryParse(raw, out result) && result >= 0 && result < 4102444800L ? result : 0;
    }

    private string CreateSelectionFile(IEnumerable<AchievementItem> selected)
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "UmiAchievementClaimer");
        Directory.CreateDirectory(tempDirectory);
        selectedAchievementFile = Path.Combine(tempDirectory, "selected_" + Process.GetCurrentProcess().Id + "_" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllLines(
            selectedAchievementFile,
            selected.Select(item => Convert.ToBase64String(Encoding.UTF8.GetBytes(item.Id))),
            new UTF8Encoding(false));
        return selectedAchievementFile;
    }

    private void ClaimAchievements(object sender, EventArgs e)
    {
        if (detectedGame == null || workerProcess != null)
            return;
        if (busy || onHome || !achievementList.Enabled) return;
        List<AchievementItem> selected = achievementList.CheckedItems.Where(item => !item.Achieved).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(
                L("Hãy tick ít nhất một achievement cần claim.", "Select at least one achievement to claim."),
                L("Chưa chọn achievement", "No achievements selected"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        RefreshSteam();
        if (!online)
        {
            MessageBox.Show(
                L("Steam chưa chạy. Hãy mở Steam Online rồi thử lại.", "Steam is not running. Start Steam in Online mode and try again."),
                L("Steam chưa mở", "Steam is not running"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        using (ClaimConfirmationDialog confirmation = new ClaimConfirmationDialog(detectedGame, selected, achievementList.Items.Count, selected.Count - achievementList.VisibleCheckedCount, English))
        {
            if (confirmation.ShowDialog(this) != DialogResult.OK) return;
        }

        try
        {
            lastClaimCount = selected.Count;
            try
            {
                AchievementHistory.SavePending(detectedGame.AppId, achievementList.Items, selected);
                AppendLog(L("Đã lưu dấu mốc trước Claim để đối chiếu chỉ đọc.", "Saved pre-claim state for read-only recovery."));
            }
            catch (Exception historyError)
            {
                AppendLog(L("Không lưu được dấu mốc: ", "Pre-claim snapshot unavailable: ") + historyError.Message);
            }
            string selectionPath = CreateSelectionFile(selected);
            AppendLog(L("Bắt đầu claim ", "Starting claim for ") + selected.Count + L(" achievement đã chọn...", " selected achievement(s)..."));
            StartWorker("selected", selectionPath);
        }
        catch (Exception error)
        {
            AppendLog(L("LỖI KHỞI CHẠY WORKER: ", "WORKER START ERROR: ") + error.Message);
            UpdateStatus("failed");
            progress.BackColor = UiTheme.Cyan;
            CleanupWorker();
            UpdateClaimButtonState();
        }
    }

    private void WorkerOutput(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Data))
            return;

        if (e.Data.StartsWith("ACHIEVEMENT=", StringComparison.Ordinal))
        {
            try
            {
                AchievementItem item = ParseAchievement(e.Data);
                // Buffer the list off the UI thread. Publish one complete, sorted set after both pipes close.
                lock (pendingRows) pendingRows.Add(item);
            }
            catch (Exception error)
            {
                invalidList = true;
                BeginInvoke(new Action<string>(AppendLog), L("Không đọc được achievement: ", "Could not parse achievement: ") + error.Message);
            }
            return;
        }

        if (e.Data.StartsWith("DISCOVERED_COUNT=", StringComparison.Ordinal))
        {
            int count;
            if (int.TryParse(e.Data.Substring("DISCOVERED_COUNT=".Length), out count) && count >= 0 && count <= 10000) expectedRows = count;
            else invalidList = true;
        }
        if (e.Data == "RESULT=LIST_SUCCESS") workerReportedListSuccess = true;
        if (e.Data == "RESULT=LIST_EMPTY")
            workerReportedEmptyGame = true;
        if (e.Data.StartsWith("VERIFIED_COUNT=", StringComparison.Ordinal))
        {
            int count;
            if (int.TryParse(e.Data.Substring("VERIFIED_COUNT=".Length), out count))
                System.Threading.Interlocked.Exchange(ref lastVerifiedCount, count);
        }
        if (e.Data.StartsWith("[OK]", StringComparison.Ordinal))
            System.Threading.Interlocked.Increment(ref lastAcceptedCount);
        BeginInvoke(new Action<string>(AppendLog), e.Data);
    }

    private bool IsCompleteList(int exitCode, string interrupted)
    {
        if (exitCode != 0 || !string.IsNullOrEmpty(interrupted) || invalidList || expectedRows != pendingRows.Count)
            return false;
        if (expectedRows == 0) return workerReportedEmptyGame && !workerReportedListSuccess;
        if (!workerReportedListSuccess || workerReportedEmptyGame) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return pendingRows.All(item => !string.IsNullOrWhiteSpace(item.Id) && ids.Add(item.Id));
    }

    private void WorkerExited(object sender, EventArgs e)
    {
        Process completedProcess = (Process)sender;
        completedProcess.WaitForExit();
        int exitCode = completedProcess.ExitCode;
        string completedOperation = workerOperation;
        BeginInvoke(new Action(delegate
        {
            workerTimer.Stop();
            workerClock.Reset();
            string interrupted = workerStopReason;
            workerStopReason = null;
            AppendLog(L("Worker kết thúc với exit code ", "Worker finished with exit code ") + exitCode + ".");
            progress.BackColor = UiTheme.Cyan;
            completedProcess.Dispose();
            workerProcess = null;
            workerOperation = null;
            SetBusy(false);
            UpdateStatus(!string.IsNullOrEmpty(interrupted) ? "interrupted" : exitCode == 0 ? "complete" : "failed");
            CleanupWorker();

            if (completedOperation == "list")
            {
                bool loaded = IsCompleteList(exitCode, interrupted);
                bool emptyGame = loaded && expectedRows == 0;
                if (loaded) achievementList.ReplaceItems(pendingRows);
                pendingRows.Clear();
                SetAchievementControlsEnabled(loaded && !emptyGame);
                UpdateClaimButtonState();
                UpdateStatus(!string.IsNullOrEmpty(interrupted) ? "interrupted"
                    : emptyGame ? "empty-game" : loaded ? "complete" : "failed");
                if (loaded && detectedGame != null)
                {
                    try
                    {
                        bool changed = AchievementHistory.Save(
                            AchievementHistory.Create(detectedGame.AppId, detectedGame.Name, achievementList.Items));
                        AppendLog(changed ? L("Đã lưu snapshot mới trên máy.", "New local snapshot saved.")
                            : L("Snapshot trùng trạng thái trước; không lưu lại.", "Snapshot unchanged; duplicate skipped."));
                    }
                    catch (Exception historyError)
                    { AppendLog(L("Không lưu được snapshot: ", "Snapshot not saved: ") + historyError.Message); }
                    if (!emptyGame) LoadGlobalRarity(detectedGame.AppId);
                }
                if (!loaded && string.IsNullOrEmpty(interrupted)) SetLogExpanded(true);
                AppendLog(emptyGame
                    ? L("Steam trả về 0 achievement. Đây là kết quả hợp lệ, không phải lỗi.",
                        "Steam returned zero achievements. This is a valid empty game, not a scan failure.")
                    : loaded
                    ? L("Đã tải ", "Loaded ") + achievementList.Items.Count + L(" achievement. Mặc định chưa chọn mục nào.", " achievements. Nothing is selected by default.")
                    : L("Không tải được danh sách achievement. Xem log phía trên.", "Could not load the achievement list. Check the log above."));
                return;
            }

            achievementList.ClearChecks();
            SetAchievementControlsEnabled(false);
            UpdateClaimButtonState();
            int verified = System.Threading.Interlocked.CompareExchange(ref lastVerifiedCount, 0, 0);
            int accepted = System.Threading.Interlocked.CompareExchange(ref lastAcceptedCount, 0, 0);
            bool verifiedAll = string.IsNullOrEmpty(interrupted) && exitCode == 0 &&
                verified >= lastClaimCount && lastClaimCount > 0;
            string details = !string.IsNullOrEmpty(interrupted)
                ? L("Worker bị hủy hoặc quá thời gian. Trạng thái achievement có thể đã thay đổi một phần.",
                    "Worker cancelled or timed out. Achievement state may have changed partially.")
                : L("Steam API xác nhận cục bộ ", "Steam API locally verified ") +
                    Math.Max(0, verified) + "/" + lastClaimCount +
                    L(" achievement. Đã chấp nhận: ", " achievement(s). Accepted: ") + accepted + "/" + lastClaimCount + ".";
            AppendLog(details);
            MessageBox.Show(this,
                details + Environment.NewLine + Environment.NewLine +
                L("Đây là kết quả đọc lại qua Steam API, chưa xác minh đồng bộ máy chủ.",
                  "This is a Steam API readback, not independent confirmation of server synchronization."),
                verifiedAll ? L("Đã xác minh cục bộ", "Locally verified") : L("Cần kiểm tra lại", "Review required"),
                MessageBoxButtons.OK, verifiedAll ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            RefreshSteam();
            if (string.IsNullOrEmpty(interrupted) && online)
                LoadAchievements();
            else
            {
                achievementList.ClearItems();
                UpdateStatus("interrupted");
            }
        }));
    }

    private string ExtractWorker(string architecture)
    {
        string resourceName = architecture == "x64" ? "AchievementWorker64" : "AchievementWorker32";
        string tempDirectory = Path.Combine(Path.GetTempPath(), "UmiAchievementClaimer");
        Directory.CreateDirectory(tempDirectory);
        string path = Path.Combine(tempDirectory, "worker_" + architecture + "_" + Process.GetCurrentProcess().Id + ".exe");
        using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
        {
            if (source == null)
                throw new InvalidOperationException(L("Thiếu worker nhúng: ", "Missing embedded worker: ") + resourceName);
            using (FileStream destination = File.Create(path))
                source.CopyTo(destination);
        }
        return path;
    }

    private string PrepareSteamApi(DetectedGame game)
    {
        if (string.IsNullOrEmpty(game.SteamApiArchiveEntry))
            return game.SteamApiPath;

        string tempRoot = Path.Combine(Path.GetTempPath(), "UmiAchievementClaimer");
        extractedSteamApiDirectory = Path.Combine(tempRoot, "api_" + Process.GetCurrentProcess().Id + "_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extractedSteamApiDirectory);
        string destinationPath = Path.Combine(extractedSteamApiDirectory, Path.GetFileName(game.SteamApiArchiveEntry));
        if (string.Equals(game.SteamApiArchiveFormat, "cab", StringComparison.OrdinalIgnoreCase))
        {
            string cabinetPath = Path.Combine(extractedSteamApiDirectory, "embedded-steam-api.cab");
            CopyFileRange(game.SteamApiPath, cabinetPath, game.SteamApiArchiveOffset, game.SteamApiArchiveLength);
            string expand = Path.Combine(Environment.SystemDirectory, "expand.exe");
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = expand,
                Arguments = "-F:" + Quote(Path.GetFileName(game.SteamApiArchiveEntry)) + " " + Quote(cabinetPath) + " " + Quote(extractedSteamApiDirectory),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (Process process = Process.Start(startInfo))
            {
                if (!process.WaitForExit(60000))
                {
                    try { process.Kill(); }
                    catch { }
                    throw new InvalidOperationException(L("Quá thời gian tách Steam API từ CAB.", "Timed out extracting Steam API from CAB."));
                }
                if (process.ExitCode != 0 || !File.Exists(destinationPath))
                {
                    string detail = process.StandardError.ReadToEnd();
                    throw new InvalidOperationException(L("Không thể tách Steam API từ CAB. ", "Could not extract Steam API from CAB. ") + detail);
                }
            }
            return destinationPath;
        }

        using (ZipArchive archive = ZipFile.OpenRead(game.SteamApiPath))
        {
            ZipArchiveEntry entry = archive.Entries.FirstOrDefault(item =>
                string.Equals(item.FullName, game.SteamApiArchiveEntry, StringComparison.OrdinalIgnoreCase));
            if (entry == null)
                throw new InvalidOperationException(L("Không tìm thấy Steam API entry trong archive: ", "Steam API entry is missing from the archive: ") + game.SteamApiArchiveEntry);
            using (Stream source = entry.Open())
            using (FileStream destination = File.Create(destinationPath))
                source.CopyTo(destination);
        }
        return destinationPath;
    }

    private static void CopyFileRange(string sourcePath, string destinationPath, long offset, long length)
    {
        if (offset < 0 || length <= 0)
            throw new InvalidOperationException("Invalid embedded archive range.");
        using (FileStream source = File.OpenRead(sourcePath))
        using (FileStream destination = File.Create(destinationPath))
        {
            if (offset + length > source.Length)
                throw new InvalidOperationException("Embedded archive range exceeds source file length.");
            source.Seek(offset, SeekOrigin.Begin);
            byte[] buffer = new byte[1024 * 1024];
            long remaining = length;
            while (remaining > 0)
            {
                int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read <= 0)
                    throw new EndOfStreamException("Unexpected end of embedded archive.");
                destination.Write(buffer, 0, read);
                remaining -= read;
            }
        }
    }

    private void CleanupWorker()
    {
        if (!string.IsNullOrEmpty(extractedWorker))
        {
            try { File.Delete(extractedWorker); }
            catch { }
            extractedWorker = null;
        }
        if (!string.IsNullOrEmpty(extractedSteamApiDirectory))
        {
            try { Directory.Delete(extractedSteamApiDirectory, true); }
            catch { }
            extractedSteamApiDirectory = null;
        }
        if (!string.IsNullOrEmpty(selectedAchievementFile))
        {
            try { File.Delete(selectedAchievementFile); }
            catch { }
            selectedAchievementFile = null;
        }
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    private void AppendLog(string text)
    {
        if (resourcesReleased || IsDisposed || Disposing) return;
        logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + Environment.NewLine);
        logBox.SelectionStart = logBox.TextLength;
        logBox.ScrollToCaret();
        if (logViewport.Visible && IsHandleCreated)
        {
            LayoutLog();
            logScrollBar.Value = Math.Max(0, logBox.Lines.Length - logScrollBar.LargeChange);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.Apply(this);
    }

    private bool resourcesReleased;
    protected override void Dispose(bool disposing)
    {
        if (disposing && !resourcesReleased)
        {
            resourcesReleased = true;
            ReleaseUiResources();
        }
        base.Dispose(disposing);
    }

    private void ReleaseUiResources()
    {
        UiTheme.Changed -= ThemeChanged;
        rarityAppId = null;
        ClearArtwork();
        workerTimer.Stop();
        workerTimer.Dispose();
        updateCheckTimer.Stop();
        updateCheckTimer.Dispose();
        sortMenu.Dispose();
        selectionMenu.Dispose();
        if (brandLogo.Image != null) brandLogo.Image.Dispose();
        informationToolTip.Dispose();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (workerProcess != null)
        {
            MessageBox.Show(
                L("Worker đang tải hoặc claim achievement. Hãy chờ hoàn tất trước khi đóng app.", "The worker is loading or claiming achievements. Wait for it to finish before closing the app."),
                L("Đang xử lý", "Operation in progress"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            e.Cancel = true;
            return;
        }
        CleanupWorker();
        base.OnFormClosing(e);
    }
}
}
