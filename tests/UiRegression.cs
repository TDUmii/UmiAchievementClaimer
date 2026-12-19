using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Exercises the compiled UI with synthetic data only. Never invokes detection,
// ClaimAchievements, StartWorker, or a Steam API. No desktop capture or input.
internal static class UiRegression
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static Assembly application;
    private static string output, sandboxPath;
    private static int passed;
    private static int failed;

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    private static object Field(object target, string name) { var f = target.GetType().GetField(name, Members); return f == null ? Property(target, name) : f.GetValue(target); }
    private static void Set(object target, string name, object value) { target.GetType().GetField(name, Members).SetValue(target, value); }
    private static void SetProperty(object target, string name, object value) { target.GetType().GetProperty(name, Members).SetValue(target, value, null); }
    private static object Property(object target, string name) { return target.GetType().GetProperty(name, Members).GetValue(target, null); }
    private static object Call(object target, string name, params object[] args) { return target.GetType().GetMethod(name, Members).Invoke(target, args); }
    private static Control Control(object target, string name) { return (Control)Field(target, name); }
    private static object[] Checked(object grid) { return ((IEnumerable)Property(grid, "CheckedItems")).Cast<object>().ToArray(); }
    private static int Visible(object grid) { return (int)Property(grid, "VisibleCount"); }
    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (condition) passed++; else failed++;
    }

    private static object New(string name) { return Activator.CreateInstance(application.GetType("UmiAchievementClaimer." + name), true); }
    private static object Item(string id, string name, string description, bool achieved)
    {
        object item = New("AchievementItem");
        Set(item, "Id", id); Set(item, "Name", name); Set(item, "Description", description); Set(item, "Achieved", achieved);
        return item;
    }

    private static Form MainForm()
    {
        return (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.ClaimerForm"),
            Members, null, new object[] { false }, null);
    }

    private static Array Typed(object[] items)
    {
        var data = Array.CreateInstance(items[0].GetType(), items.Length);
        for (int i = 0; i < items.Length; i++) data.SetValue(items[i], i);
        return data;
    }
    private static void Key(Form form, Keys key)
    {
        Call(form, "ProcessCmdKey", new object[] { new Message(), key });
        Application.DoEvents();
    }
    private static bool NoOverlap(object parent, params string[] names)
    {
        Control[] visible = names.Select(n => Control(parent, n)).Where(c => c.Visible).ToArray();
        return visible.All(FitsParent) && visible.All(a => visible.All(b => ReferenceEquals(a, b) || !a.Bounds.IntersectsWith(b.Bounds)));
    }
    private static bool FitsButtons(Control root)
    {
        bool ok = true;
        foreach (var b in Descendants(root).OfType<Button>().Where(c => c.Visible && c.GetType().Name == "UmiButton" && c.Text.Length > 0))
        {
            int d = Math.Min(b.Height - 4, Math.Max(15, b.Font.Height));
            int icon = Convert.ToString(Property(b, "IconKind")) == "None" ? 0 : d + Math.Max(4, d / 3);
            int arrow = (bool)Property(b, "ShowArrow") ? d : 0;
            int width = TextRenderer.MeasureText(b.Text, b.Font, new Size(32767,32767),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            if (b.Width - icon - arrow - b.Padding.Horizontal < width || b.Height < b.Font.Height || !FitsParent(b))
            {
                Console.WriteLine("CLIPPED " + b.Text + " in " + root.Name + " " + b.Bounds + " need " + (icon + arrow + b.Padding.Horizontal + width));
                ok = false;
            }
        }
        return ok;
    }

    private static void Prepare(Form form)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-30000, -30000);
        form.ShowInTaskbar = false;
        form.Text += " - UI TEST (synthetic data)";
        form.Show();
        form.PerformLayout();
        Application.DoEvents();
    }

    private static void Capture(Form form, string name)
    {
        form.PerformLayout();
        Application.DoEvents();
        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(output, name), ImageFormat.Png);
        }
        Console.WriteLine("RENDER " + name + " " + form.Width + "x" + form.Height);
    }

    private static void CaptureClient(Form form, string name)
    {
        form.PerformLayout();
        Application.DoEvents();
        Point clientOrigin = form.PointToScreen(Point.Empty);
        Rectangle clientBounds = new Rectangle(clientOrigin.X - form.Left, clientOrigin.Y - form.Top,
            form.ClientSize.Width, form.ClientSize.Height);
        using (Bitmap window = new Bitmap(form.Width, form.Height))
        {
            if (!new Rectangle(Point.Empty, window.Size).Contains(clientBounds))
                throw new InvalidOperationException("Capture bounds for " + name + " exceed the window: " + clientBounds + " vs " + window.Size);
            form.DrawToBitmap(window, new Rectangle(Point.Empty, window.Size));
            using (Bitmap client = window.Clone(clientBounds, PixelFormat.Format32bppArgb))
                client.Save(Path.Combine(output, name), ImageFormat.Png);
        }
        Console.WriteLine("RENDER_CLIENT " + name + " " + form.ClientSize.Width + "x" + form.ClientSize.Height);
    }

    private static void CheckWindowTheme(Form form, string name)
    {
        Type theme = application.GetType("UmiAchievementClaimer.WindowTheme");
        bool accepted = (bool)theme.GetMethod("Apply", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { form });
        int build;
        string buildNumber = Convert.ToString(Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null));
        if (accepted || int.TryParse(buildNumber, out build) && build >= 22000)
            Check(accepted, name + " Windows accepts the requested dark caption, hidden/compatible border and light caption text");
        else
            Console.WriteLine("SKIP " + name + " explicit frame-color attributes unsupported by this Windows build");

        try
        {
            int value;
            int result = DwmGetWindowAttribute(form.Handle, 20, out value, sizeof(int));
            if (result < 0)
                Console.WriteLine("SKIP " + name + " DWM immersive dark-mode readback unsupported (HRESULT 0x" + result.ToString("X8") + ")");
            else
                Check(value == 1, name + " DWM immersive dark mode is enabled");
        }
        catch (DllNotFoundException) { Console.WriteLine("SKIP " + name + " DWM unavailable on this system"); }
        catch (EntryPointNotFoundException) { Console.WriteLine("SKIP " + name + " DWM readback unavailable on this system"); }
    }

    private static void EnsureOfflineArtwork(string path, Color color, int width, int height)
    {
        if (File.Exists(path)) return;
        using (Bitmap bitmap = new Bitmap(width, height))
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(color);
            using (SolidBrush accent = new SolidBrush(Color.FromArgb(165, 154, 232)))
                graphics.FillEllipse(accent, width / 4, height / 4, width / 2, height / 2);
            bitmap.Save(path, ImageFormat.Png);
        }
    }

    private static void CheckArtworkFixture()
    {
        string coverPath = Path.Combine(output, "portal2-cover.png");
        string unlockedPath = Path.Combine(output, "portal2-icon-unlocked.png");
        string lockedPath = Path.Combine(output, "portal2-icon-locked.png");
        // Prefer existing Steam artwork; CI uses generated synthetic artwork offline.
        EnsureOfflineArtwork(coverPath, Color.FromArgb(26, 50, 77), 256, 160);
        EnsureOfflineArtwork(unlockedPath, Color.FromArgb(20, 89, 79), 64, 64);
        EnsureOfflineArtwork(lockedPath, Color.FromArgb(77, 45, 51), 64, 64);

        using (Form form = MainForm())
        {
            Prepare(form);
            object grid = Field(form, "achievementList");
            object game = New("DetectedGame");
            Set(game, "Name", "Portal 2 (synthetic UI state)");
            Set(game, "AppId", "620");
            Set(game, "RootDirectory", @"D:\Synthetic Steam Library\Portal 2");
            Set(game, "SteamApiPath", @"D:\Synthetic Steam Library\Portal 2\bin\win64\steam_api64.dll");
            Set(game, "Architecture", "x64");
            Set(game, "InterfaceVersion", "STEAMUSERSTATS_INTERFACE_VERSION012");
            Set(form, "detectedGame", game);
            Call(form, "SetInformation", game);
            Call(form, "ShowLibrary", false);
            Control(form, "pathBox").Text = (string)Field(game, "RootDirectory");

            object[] items = {
                Item("ACH.SURVIVE_CONTAINER_RIDE", "Wake Up Call", "Synthetic locked state for UI verification.", false),
                Item("UI_SAMPLE_UNLOCKED", "Unlocked artwork sample", "Synthetic achievement used only to inspect icon rendering.", true),
                Item("UI_SAMPLE_LOCKED", "Locked artwork sample", "Synthetic achievement used only to inspect icon rendering.", false)
            };
            foreach (object item in items) Call(grid, "AddItem", item);

            object artwork = New("SteamArtwork");
            Image cover;
            using (Image source = Image.FromFile(coverPath)) cover = new Bitmap(source);
            Set(artwork, "Cover", cover);
            IDictionary icons = (IDictionary)Field(artwork, "IconUrls");
            IDictionary lockedIcons = (IDictionary)Field(artwork, "LockedIconUrls");
            IDictionary images = (IDictionary)Field(form, "achievementImages");
            const string unlockedKey = "fixture:portal2-unlocked";
            const string lockedKey = "fixture:portal2-locked";
            using (Image source = Image.FromFile(unlockedPath)) images.Add(unlockedKey, new Bitmap(source));
            using (Image source = Image.FromFile(lockedPath)) images.Add(lockedKey, new Bitmap(source));
            foreach (object item in items)
            {
                string id = "id:" + (string)Field(item, "Id");
                icons[id] = unlockedKey;
                lockedIcons[id] = lockedKey;
            }
            Set(form, "steamArtwork", artwork);
            PictureBox coverView = (PictureBox)Field(form, "gameCover");
            coverView.Image = cover;
            coverView.Visible = true;
            Call(form, "SetAchievementControlsEnabled", true);
            Call(form, "UpdateClaimButtonState");
            Check(coverView.Visible && ReferenceEquals(coverView.Image, cover), "fixture cover is assigned to the game summary");
            Check(ReferenceEquals(Call(form, "GetAchievementImage", items[0]), images[lockedKey])
                && ReferenceEquals(Call(form, "GetAchievementImage", items[1]), images[unlockedKey]),
                "locked and unlocked rows resolve the corresponding cached icon");
            Check(Checked(grid).Length == 0 && !Control(form, "claimButton").Enabled, "artwork injection never selects achievements");
            Call(form, "AppendLog", "ARTWORK UI TEST: public Portal 2 images, synthetic status rows; no Steam scan or claim.");
            CaptureClient(form, "artwork-client.png");

            form.Size = form.MinimumSize;
            ((Button)Field(form, "detailsButton")).PerformClick();
            ((Button)Field(form, "logToggleButton")).PerformClick();
            form.PerformLayout();
            Application.DoEvents();
            Check(Control(form, "technicalPanel").Visible && Control(form, "logBox").Visible,
                "minimum artwork layout opens technical details and activity log together");
            Check(Inside(form, Control(form, "gameMeta")) && Control(form, "gameMeta").Text.Contains("620") &&
                Control(form, "gameMeta").Text.Contains("x64") && Inside(form, Control(form, "dllValue")) &&
                Inside(form, Control(form, "interfaceValue")), "game and technical metadata stay readable at minimum size");
            Check(!Control(form, "dllValue").Bounds.IntersectsWith(Control(form, "interfaceValue").Bounds),
                "technical values do not overlap at minimum size");
            Check(Inside(form, Control(form, "claimButton")) && Inside(form, Control(form, "searchBox")),
                "minimum artwork layout keeps Claim and search inside the client");
            DataGridView minGrid = (DataGridView)Field(form, "achievementList");
            Check(minGrid.Height >= minGrid.RowTemplate.Height, "minimum artwork layout preserves a full achievement row with log expanded");
            CaptureClient(form, "artwork-minimum-details-log-client.png");
            Call(form, "ClearArtwork");
            Check(Field(form, "steamArtwork") == null && images.Count == 0 && coverView.Image == null,
                "changing games clears fixture cover and cached achievement images");
            Check(Field(form, "workerProcess") == null, "artwork fixture never starts a worker");
        }
    }

    private static void Report(string name, Control control)
    {
        Console.WriteLine("LAYOUT " + name + " bounds=" + control.Bounds + " parent=" + control.Parent.ClientSize);
    }

    private static bool FitsParent(Control control)
    {
        return control.Parent.ClientRectangle.Contains(control.Bounds);
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        yield return control;
        foreach (Control child in control.Controls)
            foreach (Control descendant in Descendants(child))
                yield return descendant;
    }

    private static bool SingleRowsFit(Form form)
    {
        return Descendants(form).OfType<TableLayoutPanel>().Where(layout => layout.RowCount == 1 && layout.Visible)
            .All(layout => layout.Controls.Cast<Control>().Where(control => control.Visible).All(FitsParent));
    }

    private static bool Inside(Form form, Control control)
    {
        Rectangle bounds = form.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
        return control.Visible && bounds.Width > 0 && bounds.Height > 0 && form.ClientRectangle.Contains(bounds);
    }

    private static void CheckSteamLibrary()
    {
        string root = Path.Combine(Path.GetTempPath(), "UmiCatalogTest_" + Guid.NewGuid().ToString("N"));
        string steamapps = Path.Combine(root, "steamapps");
        string common = Path.Combine(steamapps, "common");
        try
        {
            Directory.CreateDirectory(Path.Combine(common, "Portal 2"));
            Directory.CreateDirectory(Path.Combine(common, "Game Việt"));
            Directory.CreateDirectory(Path.Combine(root, "elsewhere"));
            File.WriteAllText(Path.Combine(steamapps, "appmanifest_620.acf"),
                "\"AppState\"\n{\n\"appid\" \"620\"\n\"name\" \"Portal 2\"\n\"installdir\" \"Portal 2\"\n}", Encoding.UTF8);
            File.WriteAllText(Path.Combine(steamapps, "appmanifest_900.acf"),
                "\"AppState\"\n{\n\"appid\" \"900\"\n\"name\" \"Trò chơi Việt\"\n\"installdir\" \"Game Việt\"\n}", Encoding.UTF8);
            File.WriteAllText(Path.Combine(steamapps, "appmanifest_901.acf"),
                "\"AppState\"\n{\n\"appid\" \"901\"\n\"name\" \"Outside\"\n\"installdir\" \"..\\\\..\\\\elsewhere\"\n}", Encoding.UTF8);
            File.WriteAllText(Path.Combine(steamapps, "appmanifest_bad.acf"),
                "\"AppState\" { \"appid\" \"NOT_NUMERIC\" \"installdir\" \"Missing\" }", Encoding.UTF8);

            Type catalogType = application.GetType("UmiAchievementClaimer.SteamLibraryCatalog");
            AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestLibraryPath",
                Path.Combine(root, "synthetic-library-preferences.txt"));
            Type preflightType = application.GetType("UmiAchievementClaimer.SteamPreflight");
            object preflight = preflightType.GetMethod("Inspect", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(null, new object[] { null, false, true });
            Check(((IEnumerable)preflight).Cast<string>().Count() == 2,
                "read-only preflight explains missing Steam and missing game");

            object result = catalogType.GetMethod("FromLibraries", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(null, new object[] { new string[] { root, root, Path.Combine(root, "missing") } });
            object[] found = ((IEnumerable)result).Cast<object>().ToArray();
            Check(found.Length == 2, "Steam library inventories only installed valid manifest games");
            Check(found.Any(x => (string)Field(x, "AppId") == "620") &&
                  found.Any(x => (string)Field(x, "Name") == "Trò chơi Việt"), "Steam library preserves app IDs and Unicode game names");
            Check(found.All(x => ((string)Field(x, "Folder")).StartsWith(common + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)),
                "Steam library ignores folders outside steamapps/common");

            using (Form form = MainForm())
            {
                Prepare(form);
                object library = Field(form, "libraryView");
                Type gameType = application.GetType("UmiAchievementClaimer.SteamInstalledGame");
                Array typedGames = Typed(found);
                Call(library, "Populate", (object)typedGames);
                object field = Field(library, "Search");
                TextBox query = (TextBox)Field(field, "Input");
                Func<int> count = () => (int)Property(library, "ResultCount");
                Button favorite = (Button)Field(library, "favorites");
                var pool = (IList)Field(library, "tiles");
                Check(count() == 2 && pool.Count == 2 && Control(form, "libraryView").Visible,
                    "home uses inline library with the two installed fixture games");
                Check((string)Field(Property(pool[0], "Game"), "AppId") == "620", "library alphabetical order");
                ((Button)Field(pool[0], "star")).PerformClick();
                favorite.PerformClick();
                Check(count() == 1 && (string)Field(Property(pool[0], "Game"), "AppId") == "620",
                    "favorites filter contains only explicitly starred games");
                Check(Field(form, "workerProcess") == null && Field(form, "detectedGame") == null,
                    "star and favorites filter do not scan or start a worker");
                favorite.PerformClick();
                Check(count() == 2, "favorites filter restores all installed games");
                query.Text = "NOT_FOUND";
                Check(count() == 0 && Control(library, "empty").Visible && pool.Cast<Control>().All(t => !t.Visible),
                    "empty result hides all previously interactive tiles");
                query.Text = "620";
                Check(count() == 1 && Control(field, "clear").Visible, "library finds by AppID and exposes Clear");
                ((Button)Field(field, "clear")).PerformClick();
                Check(count() == 2 && query.TextLength == 0, "one-click search reset restores all games");
                query.Text = "chơi việt";
                Check(count() == 1, "Unicode library search is case insensitive");
                query.Text = "tro choi viet";
                Check(count() == 1, "Vietnamese game names can be found without accents");
                Key(form, Keys.Escape);
                Check(count() == 2 && query.TextLength == 0, "Escape clears library search");
                ((Button)Field(library, "changeView")).PerformClick();
                Check((bool)Property(library, "ListMode"), "list view toggle works without changing game");
                using (Form reopened = MainForm())
                    Check((bool)Property(Field(reopened, "libraryView"), "ListMode"), "library mode persists across new windows");
                ((Button)Field(library, "changeView")).PerformClick();
                Check(!(bool)Property(library, "ListMode"), "grid view can be restored");
                CaptureClient(form, "steam-library-en.png");
                Array longLibrary = Array.CreateInstance(gameType, 240);
                for (int i = 0; i < longLibrary.Length; i++)
                {
                    object sample = Activator.CreateInstance(gameType, true);
                    Set(sample, "Name", "Installed Sample Game " + (i + 1).ToString("000"));
                    Set(sample, "AppId", i == longLibrary.Length - 1 ? "228980" : (1000 + i).ToString());
                    Set(sample, "Folder", Path.Combine(common, "Game " + i));
                    longLibrary.SetValue(sample, i);
                }
                form.ClientSize = new Size(1060, 716);
                Call(library, "Populate", (object)longLibrary);
                Check(count() == 239 && pool.Count <= 16, "large library virtualizes controls and excludes shared redistributables");
                Control libraryBar = Control(library, "bar");
                Check(libraryBar.Visible && libraryBar.Width >= 10 && !Control(library, "viewport").Bounds.IntersectsWith(libraryBar.Bounds),
                    "overflowing library uses an unobstructed themed scrollbar");
                SetProperty(libraryBar, "Value", 360);
                Check((int)Property(pool[0], "Index") >= 4, "scrollbar rebinds viewport tiles");
                Call(library, "FocusIndex", int.MaxValue);
                Check(pool.Cast<Control>().Any(t => t.Visible && (int)Property(t, "Index") == 238),
                    "keyboard navigation reaches the final library item");
                Call(library, "FocusIndex", 0);
                Check((int)Property(libraryBar, "Value") == 0, "keyboard navigation restores top of list");
                form.Size = form.MinimumSize;
                Call(library, "AllowResume", true);
                Check(NoOverlap(Control(form, "libraryView"), "heading", "Search", "favorites", "changeView", "reload", "browse", "resume"),
                    "minimum library layout with resume does not overlap the search field or actions");
                Check(Inside(form, Control(library, "browse")) && Inside(form, Control(library, "resume")), "manual folder and resume remain visible");
                CaptureClient(form, "steam-library-overflow-en.png");
                Call(library, "Populate", (object)typedGames);
                Check(!libraryBar.Visible && pool.Cast<Control>().Count(t => t.Visible) == 2, "filtering back down removes extra tiles and scrollbar");
                Check(Control(form, "pathBox").Text.Length == 0 && Field(form, "workerProcess") == null, "library exploration does not auto-open a game");

                // Verify real button and keyboard dispatch on an isolated view with no detection listener.
                using (var host = new Form { ClientSize = new Size(976, 540) })
                {
                    var standalone = (Control)Activator.CreateInstance(library.GetType(), Members, null, new object[] { false }, null);
                    standalone.Dock = DockStyle.Fill;
                    host.Controls.Add(standalone);
                    Prepare(host);
                    Call(standalone, "Populate", (object)typedGames);
                    object chosen = null;
                    Action<object> recordChoice = item => chosen = item;
                    var choose = standalone.GetType().GetEvent("GameChosen", Members);
                    choose.GetAddMethod(true).Invoke(standalone, new object[] { recordChoice });
                    ((Button)((IList)Field(standalone, "tiles"))[0]).PerformClick();
                    Check(ReferenceEquals(chosen, found.First(x => (string)Field(x, "AppId") == "620")), "cover click returns the exact installed game");
                    chosen = null;
                    var input = Control(Field(standalone, "Search"), "Input");
                    input.Text = "900";
                    Call(input, "OnKeyDown", new KeyEventArgs(Keys.Enter));
                    Check(chosen != null && (string)Field(chosen, "AppId") == "900", "Enter opens a unique search result");
                }
            }
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestLibraryPath", Path.Combine(sandboxPath, "library.txt"));
        }
    }

    private static void CheckInsightsAndHistory()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "UmiInsightsTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestHistoryPath", sandbox);
        try
        {
            Type history = application.GetType("UmiAchievementClaimer.AchievementHistory");
            Type rarity = application.GetType("UmiAchievementClaimer.SteamRarity");
            object beforeOne = Item("SAFE", "Safety first", "Read-only fixture", false);
            object beforeTwo = Item("FORMULA", "=HYPERLINK(fake)", "CSV formula fixture", false);
            object afterOne = Item("SAFE", "Safety first", "Read-only fixture", true);
            object afterTwo = Item("FORMULA", "=HYPERLINK(fake)", "CSV formula fixture", false);
            Array initial = Array.CreateInstance(beforeOne.GetType(), 2);
            initial.SetValue(beforeOne, 0); initial.SetValue(beforeTwo, 1);
            Array updated = Array.CreateInstance(afterOne.GetType(), 2);
            updated.SetValue(afterOne, 0); updated.SetValue(afterTwo, 1);
            Set(afterOne, "UnlockUnix", (long)1700000000);
            object first = history.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620", "Synthetic Portal 2", initial });
            object second = history.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620", "Synthetic Portal 2", updated });
            object saved1 = history.GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { first });
            object duplicate = history.GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { first });
            object saved2 = history.GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { second });
            Check((bool)saved1 && !(bool)duplicate && (bool)saved2,
                "history keeps changed snapshots but avoids duplicate state");
            object snapshots = history.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620" });
            Check(((IEnumerable)snapshots).Cast<object>().Count() == 2,
                "history persists two readable snapshots");
            string[] changes = (string[])history.GetMethod("Changes", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { first, second });
            Check(changes.Length == 1 && changes[0] == "Safety first",
                "snapshot comparison identifies newly unlocked achievement");
            Array selectedForRecovery = Array.CreateInstance(beforeOne.GetType(), 1);
            selectedForRecovery.SetValue(beforeOne, 0);
            history.GetMethod("SavePending", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620", initial, selectedForRecovery });
            object pending = history.GetMethod("ReadPending", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620" });
            Check(pending != null, "pre-claim recovery note survives disk roundtrip");
            string recovery = (string)history.GetMethod("RecoverySummary", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { pending, updated, true });
            Check(recovery.Contains("Newly unlocked: 1") && recovery.Contains("server"),
                "recovery distinguishes observed unlock from remote server synchronization");
            string csv = (string)history.GetMethod("ExportCsv", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { second });
            Check(csv.Contains("'=HYPERLINK") && csv.Contains("SAFE") && csv.Contains("2023"),
                "CSV export includes unlock time and protects formula cells");
            string sample = @"{""achievementpercentages"":{""achievements"":[{""name"":""SAFE"",""percent"":""3.5""},{""name"":""FORMULA"",""percent"":""28.2""}]}}";
            object parsed = rarity.GetMethod("Parse", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { sample });
            var pairs = (IDictionary)parsed;
            Check(pairs.Count == 2 && Math.Abs((double)pairs["SAFE"] - 3.5) < .01,
                "Steam global rarity parser handles public percent values");
            string tier = (string)rarity.GetMethod("Tier", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { 3.5, true });
            Check(tier == "Ultra rare", "rare achievement tier is derived from actual percentage");

            using (Form insights = (Form)Activator.CreateInstance(
                application.GetType("UmiAchievementClaimer.InsightsDialog"),
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new object[] { "620", updated, true }, null))
            {
                Prepare(insights);
                Check(Control(insights, "export").Enabled &&
                      Control(insights, "rescan").Enabled &&
                      Control(insights, "clearPending").Visible,
                    "Insights shows export, read-only recovery and pending review actions");
                Check(((ListBox)Field(insights, "history")).Items.Count == 1 &&
                    Control(insights, "summary").Text.Contains("2/2") == false &&
                    Control(insights, "summary").Text.Contains("1/2"),
                    "Dashboard summarizes local achievement progress without inventing game counts");
                CaptureClient(insights, "insights-dashboard-en.png");
                Check(FitsButtons(insights) && Property(insights, "SelectedId").ToString() == "620", "timeline and export target selected game");
                insights.Size = insights.MinimumSize;
                Check(Inside(insights, Control(insights, "history")) && Control(insights, "history").Height >= ((ListBox)Field(insights, "history")).ItemHeight &&
                    Inside(insights, Control(insights, "clearPending")) && FitsButtons(insights), "minimum dashboard with pending note preserves the history and all actions");
                Check(SingleRowsFit(insights), "Insights dashboard action row fits its window");
            }
            object other = history.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "1200", "Game thứ hai", initial });
            history.GetMethod("Save", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { other });
            using (Form insights = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.InsightsDialog"),
                Members, null, new object[] { "620", updated, false }, null))
            {
                Prepare(insights);
                Check((string)Property(insights, "SelectedId") == "620" && Control(insights, "rescan").Enabled,
                    "dashboard opens on the active game even if its history is older");
                CaptureClient(insights, "insights-vi.png");
                var rows = (ListBox)Field(insights, "history");
                rows.SelectedIndex = 1 - rows.SelectedIndex;
                Check((string)Property(insights, "SelectedId") == "1200" && !Control(insights, "rescan").Enabled &&
                    Control(insights, "export").Enabled && Control(insights, "timeline").Enabled, "changing the selected history redirects export and prevents rescanning the wrong game");
                Check(!Control(insights, "recovery").Text.Contains("RECOVERY") && rows.Items[rows.SelectedIndex].ToString().Contains("Lần đầu quét"),
                    "Vietnamese history and recovery content stays localized");
            }
            using (Form homeInsights = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.InsightsDialog"),
                Members, null, new object[] { null, null, false }, null))
            {
                Prepare(homeInsights);
                Check(!Control(homeInsights, "recoveryPanel").Visible && !Control(homeInsights, "rescan").Enabled && Control(homeInsights, "export").Enabled,
                    "history export works from home, empty recovery panel collapses");
            }
            history.GetMethod("ClearPending", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620" });
            Check(history.GetMethod("ReadPending", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { "620" }) == null,
                "dismissed recovery note is removed without touching Steam");
        }
        finally
        {
            AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestHistoryPath", sandboxPath);
            try { Directory.Delete(sandbox, true); } catch { }
        }
    }

    private static void CheckSecondaryDialogs(Form parent, object[] items, object game)
    {
        bool language = true;
        using (Form settings = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.SettingsDialog"),
            Members, null, new object[] { true, new Action<bool>(value => language = value) }, null))
        {
            Prepare(settings);
            CheckWindowTheme(settings, "settings dialog");
            Check(FitsButtons(settings) && SingleRowsFit(settings), "English settings controls fit");
            ((Button)Field(settings, "vietnameseButton")).PerformClick();
            Check(!language && !(bool)Property(settings, "English") && Control(settings, "updateButton").Text.Contains("Kiểm tra"),
                "settings language also updates the updater entry point");
            Check(FitsButtons(settings), "Vietnamese settings controls fit");
            CaptureClient(settings, "settings-dialog.png");
            var choices = ((IEnumerable)Field(settings, "choices")).Cast<Button>().ToArray();
            Color original = parent.BackColor;
            choices[2].PerformClick();
            Check(parent.BackColor != original && settings.BackColor == parent.BackColor, "Arcade preview switches live in both windows");
            choices[0].PerformClick();
            Check(parent.BackColor == original, "Steam Midnight restores all surfaces");
            ((Button)Field(settings, "englishButton")).PerformClick();
            Check(language && (bool)Property(settings, "English"), "English can be restored explicitly");
        }
        foreach (bool en in new[] { false, true })
        {
            using (Form updater = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.AppUpdateDialog"),
                Members, null, new object[] { en, false }, null))
            {
                Prepare(updater);
                CheckWindowTheme(updater, "updater");
                Check(Inside(updater, Control(updater, "check")) && Control(updater, "check").Enabled &&
                    Inside(updater, Control(updater, "releasePage")) && !Control(updater, "install").Visible,
                    "updater exposes retry and release page even before a result");
                var release = New("AppRelease");
                Set(release, "Version", new Version(1, 0, 0)); Set(release, "Tag", "v1.0.0");
                Call(updater, "DisplayRelease", release);
                Check(Control(updater, "status").Text.Contains(en ? "ahead" : "mới hơn") && !Control(updater, "install").Enabled,
                    "older public builds never offer a downgrade");
                Set(release, "Version", application.GetName().Version); Set(release, "Tag", "v" + application.GetName().Version.ToString(3));
                Call(updater, "DisplayRelease", release);
                Check(Control(updater, "status").Text.Contains(en ? "up to date" : "Bạn đang dùng"), "current version reported accurately");
                Set(release, "Version", new Version(99, 1, 0)); Set(release, "Tag", "v99.1.0");
                Set(release, "DownloadUrl", "https://example.invalid/fixture.exe");
                Call(updater, "DisplayRelease", release);
                Check(!Control(updater, "install").Enabled && !Control(updater, "install").Visible, "newer release without checksum cannot be installed");
                Set(release, "ExpectedSha256", new string('a', 64));
                Call(updater, "DisplayRelease", release);
                Check(Control(updater, "install").Enabled && Inside(updater, Control(updater, "install")) &&
                    updater.AcceptButton == updater.CancelButton && FitsButtons(updater) && SingleRowsFit(updater),
                    "newer release with checksum exposes the entire action row, default Close");
                CaptureClient(updater, en ? "updater-en.png" : "updater-vi.png");
                Call(updater, "DisplayRelease", new object[] { null });
                Check(!Control(updater, "install").Enabled && Control(updater, "check").Enabled, "empty result restores retry");
            }
        }
        var many = Enumerable.Range(0, 16).Select(i => Item("FIXTURE_" + i, "Synthetic selection " + i, "Sample", false)).ToArray();
        using (Form confirmation = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.ClaimConfirmationDialog"),
            new object[] { game, Typed(many), 45, 5, false }))
        {
            Prepare(confirmation);
            ListBox review = (ListBox)Field(confirmation, "review");
            Check(review.Items.Count == 16 && Control(confirmation, "scroll").Visible, "long confirmation has scrollable review with complete list");
            SetProperty(Field(confirmation, "scroll"), "Value", 7);
            Check(review.TopIndex == 7 && confirmation.AcceptButton.DialogResult == DialogResult.Cancel,
                "confirmation scrollbar navigates without accepting");
            CaptureClient(confirmation, "confirmation-long-vi.png");
        }
        bool rejected = false;
        try
        {
            using (var bad = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.ClaimConfirmationDialog"),
                new object[] { game, Typed(new[] { items[3] }), items.Length, 0, false })) { }
        }
        catch (TargetInvocationException e) { rejected = e.InnerException is ArgumentException; }
        Check(rejected, "confirmation rejects an unlocked item even if passed programmatically");
        Type art = application.GetType("UmiAchievementClaimer.SteamArtwork");
        MethodInfo resolve = art.GetMethod("ResolveIcon", BindingFlags.NonPublic | BindingFlags.Static);
        Check(((string)resolve.Invoke(null, new object[] { "620", "WAKE_UP_BW.jpg" })).EndsWith("/620/WAKE_UP_BW.jpg"),
            "bare achievement filenames resolve to the current game's Steam CDN path");
        foreach (string blocked in new[] { "../other.png", "http://example.invalid/a.png", "//example.invalid/abc.png", "x?.jpg", "a.exe" })
            Check(resolve.Invoke(null, new object[] { "620", blocked }) == null, "reject invalid icon source " + blocked);
    }

    private static void CaptureVietnameseWorkspace()
    {
        using (Form form = MainForm())
        {
            Prepare(form);
            // The form already chooses its default size from the desktop work area.
            // Keep captures inside that window even on a 1024-wide Windows runner.
            Call(form, "SetLanguage", false);
            object game = New("DetectedGame");
            Set(game, "Name", "Hành trình trên đảo");
            Set(game, "AppId", "10001");
            Set(game, "Architecture", "x64");
            Set(game, "RootDirectory", sandboxPath);
            Set(form, "detectedGame", game);
            Control(form, "pathBox").Text = sandboxPath;
            Call(form, "SetInformation", game);
            Call(form, "ShowLibrary", false);
            object[] rows = {
                Item("BEACH", "Lần đầu cập bến", "Đặt chân lên bãi biển phía đông.", true),
                Item("FIRE", "Ánh lửa đầu tiên", "Nhóm lửa trước khi mặt trời lặn.", true),
                Item("SCOUT", "Người mở đường", "Tìm đủ ba lối vào khu rừng phía bắc.", false),
                Item("SHELTER", "Chốn về", "Dựng lều và nghỉ qua đêm trên đảo.", true),
                Item("RAFT", "Vượt sóng", "Đóng bè và chèo qua vịnh đá.", false),
                Item("MAP", "Nhà thám hiểm", "Đánh dấu năm địa điểm mới trên bản đồ.", false),
                Item("PEARL", "Kho báu dưới biển", "Tìm một viên ngọc trai trong rạn san hô.", false),
                Item("LIGHT", "Ngọn hải đăng", "Thắp sáng ngọn đèn trên đỉnh đồi.", false),
                Item("STORM", "Mắt bão", "Tìm nơi trú ẩn khi bão đến.", false),
                Item("HARBOR", "Bến cảng mới", "Xây cầu tàu đầu tiên.", false)
            };
            double[] percents = { 95.1, 72.4, 45.6, 52, 32.1, 19.7, 4.6, 3.1, 1.8, 1.2 };
            for (int i = 0; i < rows.Length; i++) Set(rows[i], "GlobalPercent", percents[i]);
            var table = (DataGridView)Field(form, "achievementList");
            Call(table, "ReplaceItems", (object)Typed(rows));
            Call(form, "SetBusy", false);
            Call(form, "UpdateStatus", "complete");
            table.Rows[2].Cells[0].Value = true;
            table.Rows[5].Cells[0].Value = true;
            Check(Checked(table).Length == 2 && FitsButtons(form), "Vietnamese sample with active selection fits");
            CaptureClient(form, "workspace-vi.png");
            Call(form, "SetLanguage", true);
        }
    }

    private static void CheckBatchAndLayout(Form form, DataGridView table, object[] items)
    {
        object[] many = Enumerable.Range(0, 1200).Select(i => Item("SAMPLE_" + i, "Fixture " + i, "Large list", i % 5 == 0)).ToArray();
        Array batch = Typed(many);
        var watch = Stopwatch.StartNew();
        Call(table, "ReplaceItems", (object)batch);
        watch.Stop();
        Console.WriteLine("BATCH_MS " + watch.ElapsedMilliseconds);
        Check(table.Rows.Count == 1200 && (int)Property(table, "UnlockedCount") == 240 && Checked(table).Length == 0,
            "one complete batch resets prior checks and counts unlocked rows");
        Check((int)Property(table, "VisibleLockedCount") == 960 && !Control(form, "claimButton").Enabled, "no automatic selection on a large list");
        Call(table, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 30, 30, -120));
        Check(table.FirstDisplayedScrollingRowIndex > 0 && (int)Property(Field(form, "achievementScrollBar"), "Value") == table.FirstDisplayedScrollingRowIndex,
            "one wheel event keeps the grid and themed thumb synchronized");
        SetProperty(Field(form, "achievementScrollBar"), "Value", 0);
        var mouse = new DataGridViewCellMouseEventArgs(0, 1, 4, 4, new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0));
        Call(table, "OnCellMouseClick", mouse);
        Check(Checked(table).Length == 1 && ReferenceEquals(Checked(table)[0], many[1]), "clicking first cell outside the small check glyph toggles its row");
        Call(table, "OnCellMouseClick", mouse);
        Check(Checked(table).Length == 0, "second click unchecks the row");
        ((Button)Field(form, "selectionMenuButton")).PerformClick();
        var selectMenu = (ContextMenuStrip)Field(form, "selectionMenu");
        selectMenu.Items[0].PerformClick(); selectMenu.Close();
        Check(Checked(table).Length == 960 && Checked(table).All(i => !(bool)Field(i, "Achieved")), "bulk selection excludes all unlocked rows");
        foreach (bool en in new[] { true, false })
        {
            Call(form, "SetLanguage", en);
            foreach (Size size in new[] { new Size(844,531), new Size(960,600), new Size(1060,716), new Size(1220,840), new Size(1366,768) })
            {
                form.ClientSize = size;
                form.PerformLayout();
                Application.DoEvents();
                int visible = (int)Call(table, "VisibleRows");
                Console.WriteLine("VIEW " + size + " rows=" + visible);
                Check(visible >= (size.Height >= 716 ? 8 : 4) && table.Height % table.RowTemplate.Height == 0,
                    "compact viewport shows whole rows at " + size);
                Control toolbar = Control(form, "toolbar");
                Control[] buttons = toolbar.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
                Check(buttons.All(FitsParent) && buttons.All(a => buttons.All(b => a == b || !a.Bounds.IntersectsWith(b.Bounds))) &&
                    FitsButtons(form), "toolbar, selection and footer fit " + (en ? "EN " : "VI ") + size);
                Check(NoOverlap(form, "libraryButton", "detailsButton", "scanButton", "gameValue", "gameMeta", "progressLabel", "percentLabel"),
                    "game summary actions aligned " + size);
            }
        }
        Set(form, "updateAvailable", true);
        form.Size = form.MinimumSize;
        form.PerformLayout();
        Check(Inside(form, Control(form, "updateButton")) && NoOverlap(form, "brandLogo", "titleLabel", "versionLabel",
            "steamStatusLabel", "settingsButton", "insightsButton", "languageToggleButton", "updateButton"),
            "update badge cannot obscure the title or other actions at minimum size");
        Set(form, "updateAvailable", false);
        Call(form, "SetLanguage", true);
        Call(table, "ReplaceItems", (object)Typed(items));
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length != 2) throw new ArgumentException("Usage: UiRegression.exe APPLICATION.exe OUTPUT_DIRECTORY");
            application = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            output = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(output);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            sandboxPath = Path.Combine(Path.GetTempPath(), "UmiUiTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(sandboxPath);
            AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestPreferences", sandboxPath);
            AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestHistoryPath", sandboxPath);
            AppDomain.CurrentDomain.SetData("UmiAchievementClaimer.TestLibraryPath", Path.Combine(sandboxPath, "library.txt"));
            using (Form form = MainForm())
            {
                Prepare(form);
                CheckWindowTheme(form, "main window");
                Check(!(bool)Property(form, "English") && Control(form, "languageToggleButton").Text == "EN", "fresh profile defaults to Vietnamese");
                Check(Control(form, "libraryView").Visible && !Control(form, "workspace").Visible, "home gives the library the entire workspace");
                Check(Field(form, "workerProcess") == null && !(bool)Field(form, "busy"), "first launch does not scan any selected game");
                Check(!Control(form, "technicalPanel").Visible && !Control(form, "logViewport").Visible && !Control(form, "updateButton").Visible,
                    "log, technical panel and update badge stay out of the way at launch");
                Check(Control(Field(form, "libraryView"), "empty").Text.Contains("Chưa tìm"), "empty library offers the manual-folder route");
                Check(FitsButtons(form), "all Vietnamese home controls fit");
                ((Button)Field(form, "languageToggleButton")).PerformClick();
                using (Form reopened = MainForm())
                    Check((bool)Property(reopened, "English"), "language preference survives a new window");
                string versionText = "v" + application.GetName().Version.ToString(3);
                // Reproduce the first log click before any theme switch (the original defect).
                ((Button)Field(form, "logToggleButton")).PerformClick();
                Check(Control(form, "logBox").Visible &&
                    Control(form, "logBox").ForeColor.ToArgb() == Color.FromArgb(239, 242, 252).ToArgb(),
                    "first log click before any theme change draws readable log text");
                Check(!Control(form, "progress").Visible &&
                    Control(form, "progress") is Panel &&
                    !(Control(form, "progress") is ProgressBar),
                    "activity indicator is a non-native panel and stays hidden while idle");
                Button logToggle = (Button)Field(form, "logToggleButton");
                Control logSurface = Control(form, "logViewport");
                Check(logSurface.BackColor.ToArgb() == Control(form, "logCard").BackColor.ToArgb() &&
                    Control(form, "logBox").BackColor.ToArgb() == logSurface.BackColor.ToArgb() &&
                    logToggle.Parent.BackColor.ToArgb() == logSurface.BackColor.ToArgb(),
                    "Activity log header, viewport and text share a single continuous surface");
                Button copyLog = (Button)Field(form, "copyLogButton");
                Check(logToggle.FlatAppearance.MouseOverBackColor.ToArgb() == logToggle.BackColor.ToArgb() &&
                    logToggle.FlatAppearance.MouseDownBackColor.ToArgb() == logToggle.BackColor.ToArgb() &&
                    copyLog.FlatAppearance.MouseOverBackColor.ToArgb() == copyLog.BackColor.ToArgb() &&
                    copyLog.FlatAppearance.MouseDownBackColor.ToArgb() == copyLog.BackColor.ToArgb(),
                    "Activity log actions never paint persistent filled hover pills");
                Check(logToggle.Width <= 180, "log toggle has a compact unobtrusive click target");
                Check(form.Text.Contains(versionText), "window caption includes the current assembly version");
                Control version = Control(form, "versionLabel");
                Check(version.Text == versionText && version.Visible &&
                    version.Parent == Control(form, "headerPanel") &&
                    version.Bottom <= version.Parent.ClientSize.Height &&
                    version.Right <= version.Parent.ClientSize.Width,
                    "current assembly version is fully visible in the header");
                Control progressProbe = Control(form, "progress");
                Console.WriteLine("FOOTER_GEOMETRY " +
                    "progressVisible=" + progressProbe.Visible +
                    " progressBounds=" + progressProbe.Bounds +
                    " progressParent=" + progressProbe.Parent.ClientSize +
                    " logBottom=" + Control(form, "logCard").Bottom +
                    " formClient=" + form.ClientSize);
                form.PerformLayout();
                Application.DoEvents();
                Control viewport = Control(form, "logViewport");
                Control log = Control(form, "logBox");
                int availableTextHeight = Math.Max(1, viewport.ClientSize.Height - viewport.Padding.Vertical);
                Check(viewport.Visible && log.Visible && log.Width > 250 &&
                    log.Height >= availableTextHeight - 1 &&
                    log.Bottom <= viewport.ClientSize.Height &&
                    log.Right <= viewport.ClientSize.Width,
                    "first Activity log click synchronously lays out full log text area");
                Capture(form, "log-first-open-en.png");
                Size normalSize = form.Size;
                form.Size = form.MinimumSize;
                Control guidance = Control(Field(form, "libraryView"), "empty");
                Check(Inside(form, guidance) && guidance.Height >= 2 * guidance.Font.Height && guidance.Text.Contains("folder"),
                    "minimum window with log open keeps both first-run guidance lines");
                Check(FitsButtons(form), "minimum library actions are not clipped");
                Capture(form, "log-minimum-first-run-en.png");
                form.WindowState = FormWindowState.Minimized;
                Application.DoEvents();
                form.WindowState = FormWindowState.Normal;
                form.PerformLayout();
                Application.DoEvents();
                Check(Control(form, "logBox").Visible &&
                    Control(form, "logBox").Bottom <= Control(form, "logViewport").ClientSize.Height,
                    "expanded Activity log remains contained after minimize and restore");
                form.Size = normalSize;
                form.PerformLayout();
                Application.DoEvents();
                ((Button)Field(form, "logToggleButton")).PerformClick();
                ((Button)Field(form, "logToggleButton")).PerformClick();
                form.PerformLayout();
                Application.DoEvents();
                Check(log.Visible && log.Bottom <= viewport.ClientSize.Height &&
                    !Control(form, "progress").Visible,
                    "re-opening log after collapse stays within dark viewport without footer seam");
                Capture(form, "log-reopened-en.png");
                ((Button)Field(form, "logToggleButton")).PerformClick();
                object grid = Field(form, "achievementList");
                DataGridView table = (DataGridView)grid;
                Button language = (Button)Field(form, "languageToggleButton");
                Type themeType = application.GetType("UmiAchievementClaimer.UiTheme");
                themeType.GetMethod("ApplyPreset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { "Carbon" });
                Check((string)themeType.GetProperty("ActiveName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).GetValue(null, null) == "Carbon"
                    && Control(form, "settingsButton").Enabled, "theme preset changes while the client is idle");
                Check(Control(form, "logViewport").BackColor.ToArgb() == Control(form, "logCard").BackColor.ToArgb() &&
                    logToggle.FlatAppearance.MouseOverBackColor.ToArgb() == logToggle.BackColor.ToArgb() &&
                    copyLog.FlatAppearance.MouseOverBackColor.ToArgb() == copyLog.BackColor.ToArgb(),
                    "seamless Activity log and quiet controls survive a theme switch");
                themeType.GetMethod("ApplyCustomAccent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { Color.FromArgb(255, 88, 190, 224) });
                Check((string)themeType.GetProperty("ActiveName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).GetValue(null, null) == "Custom", "custom accent theme is accepted");
                themeType.GetMethod("ApplyPreset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { "Steam Midnight" });
                TextBox search = (TextBox)Field(form, "searchBox");
                Button[] filters = (Button[])Field(form, "filterButtons");
                Check(!Control(form, "claimButton").Enabled && Checked(grid).Length == 0, "initial Claim disabled and nothing selected");
                Check(Control(form, "libraryButton").Enabled && !Control(form, "scanButton").Enabled, "discoverable Steam library action and disabled empty-path scan");
                Call(form, "ShowLibrary", false);
                Check(Control(form, "informationCard").Top < Control(form, "achievementCard").Top,
                    "game summary sits above full-width achievement workspace");
                Check(Control(form, "informationCard").Width == Control(form, "achievementCard").Width,
                    "game summary and workspace are aligned at full width");
                Check(search.TextLength == 0 && search.AccessibleName.Contains("Find") && Control(Field(form, "search"), "hint").Visible,
                    "search cue and accessible label are localized even before a scan");
                Check(Control(form, "confirmationHintLabel").Height >= 14, "selection guidance remains legible");
                Check(Control(form, "gameMeta").Height >= 18, "summary leaves room for AppID and architecture");
                Check(Control(form, "emptyLabel").Visible && Visible(grid) == 0 && !Control(form, "achievementList").Visible,
                    "empty workspace hides native grid");
                Call(form, "UpdateStatus", "scanning");
                Check(Control(form, "emptyLabel").Text.Contains("Reading"), "scan explains loading state");
                Call(form, "UpdateStatus", "interrupted");
                Check(Control(form, "emptyLabel").Text.Contains("stopped"), "interrupted list offers rescan");
                Call(form, "UpdateStatus", "failed");
                Check(Control(form, "emptyLabel").Text.Contains("load"), "failed scan points to log and rescan");
                Call(form, "UpdateStatus", "empty-game");
                Check(Control(form, "emptyLabel").Text.Contains("no achievements") &&
                    !Control(form, "claimButton").Enabled &&
                    Control(form, "statusLabel").Text.Contains("No achievements"),
                    "game with zero achievements has a valid empty state and cannot Claim");
                Capture(form, "zero-achievements-en.png");
                Call(form, "UpdateStatus", "ready");
                Check(Control(form, "preflightButton").Enabled && !Control(form, "cancelWorkerButton").Visible,
                    "preflight available while no worker is active and cancel hidden");

                string token = Convert.ToBase64String(Encoding.UTF8.GetBytes("TEST_TIME"));
                string encoded = "ACHIEVEMENT=0|1|" + token + "|" + token + "|" + token;
                object timed = Call(form, "ParseAchievement", encoded + "|1700000000");
                object classic = Call(form, "ParseAchievement", encoded);
                Check((long)Field(timed, "UnlockUnix") == 1700000000L &&
                    (long)Field(classic, "UnlockUnix") == 0,
                    "worker protocol accepts optional Steam unlock timestamp without breaking legacy rows");
                Check(Control(form, "insightsButton").Enabled,
                    "Insights Dashboard available without active Steam worker");
                Capture(form, "empty-en.png");

                object game = New("DetectedGame");
                Set(game, "Name", "Sample Game (synthetic UI test)"); Set(game, "AppId", "123456");
                Set(game, "RootDirectory", @"D:\Synthetic Steam Library\Trò chơi minh họa\Very long installation folder used only for UI regression");
                Set(game, "SteamApiPath", @"D:\Synthetic Steam Library\Trò chơi minh họa\bin\win64\steam_api64.dll");
                Set(game, "Architecture", "x64"); Set(game, "InterfaceVersion", "STEAMUSERSTATS_INTERFACE_VERSION012");
                Set(form, "detectedGame", game); Call(form, "SetInformation", game);
                Control(form, "pathBox").Text = (string)Field(game, "RootDirectory");
                object[] items = {
                    Item("FIRST_STEPS", "First Steps", "Complete your first mission.", false),
                    Item("MASTER_EXPLORER", "Master Explorer", "Discover all hidden areas.", false),
                    Item("COLLECTOR_100", "The Collector", "Collect 100 rare items.", false),
                    Item("WELCOME_ABOARD", "Welcome Aboard", "Launch the game for the first time.", true),
                    Item("VIETNAM_UNICODE", "Bước chân đầu tiên - Quyết tâm Việt Nam", "Hoàn thành nhiệm vụ tiếng Việt có dấu.", false),
                    Item("LONG_NAME", "A deliberately long achievement title that must remain readable with ellipsis instead of overlapping the status", "Synthetic description with a long line to exercise clipping and full-description tooltips.", true)
                };
                foreach (object item in items) Call(grid, "AddItem", item);
                Call(form, "UpdateStatus", "complete");
                Call(form, "SetAchievementControlsEnabled", true); Call(form, "UpdateClaimButtonState");
                Check(Control(form, "gameMeta").Text.Contains("123456") && Control(form,"gameMeta").Text.Contains("x64"), "summary displays selected game identity");
                Check(FitsButtons(form), "English game actions remain readable at default size");
                Set(items[0], "GlobalPercent", 12.0);
                Set(items[1], "GlobalPercent", 1.3);
                Set(items[2], "GlobalPercent", 91.7);
                SetProperty(grid, "SortMode", 4);
                Check(ReferenceEquals(table.Rows[0].Tag, items[1]) && (double)Field(table.Rows[5].Tag, "GlobalPercent") < 0, "rarest first puts unknown rarity last");
                SetProperty(grid, "SortMode", 5);
                Check(ReferenceEquals(table.Rows[0].Tag, items[2]) && (double)Field(table.Rows[5].Tag, "GlobalPercent") < 0, "common first puts unknown rarity last");
                SetProperty(grid, "SortMode", 0);
                Check(Checked(grid).Length == 0 && !Control(form, "claimButton").Enabled, "loaded rows are never automatically checked");
                Check(Visible(grid) == 6 && Control(form, "achievementList").Visible &&
                    !Control(form, "emptyLabel").Visible,
                    "loaded achievements replace empty state with a visible grid");
                Check(Control(form, "achievementProgressFill").Width > 0 &&
                    Control(form, "achievementProgressFill").Width < Control(form, "achievementProgressTrack").Width,
                    "achievement progress stripe reflects partial unlock rate");
                SetProperty(grid, "SortMode", 1);
                Check((string)Field(table.Rows[0].Tag, "Id") == "LONG_NAME",
                    "achievement sort A-Z orders by display name");
                SetProperty(grid, "SortMode", 2);
                Check(!(bool)Field(table.Rows[0].Tag, "Achieved") &&
                    (bool)Field(table.Rows[table.Rows.Count - 1].Tag, "Achieved"),
                    "achievement locked-first sort prioritizes locked items");
                SetProperty(grid, "SortMode", 3);
                Check((bool)Field(table.Rows[0].Tag, "Achieved"),
                    "achievement unlocked-first sort prioritizes unlocked items");
                SetProperty(grid, "SortMode", 0);
                Check((string)Field(table.Rows[0].Tag, "Id") == "FIRST_STEPS",
                    "default order restored without losing achievements");

                search.Text = "explorer"; Check(Visible(grid) == 1, "search by title ignores case");
                Check(!Control(Field(form, "search"), "hint").Visible, "search placeholder hides when filled");
                search.Text = "COLLECTOR_100"; Check(Visible(grid) == 1, "search by API ID");
                search.Text = "tiếng Việt"; Check(Visible(grid) == 1, "search by Unicode description");
                search.Text = "buoc chan dau tien"; Check(Visible(grid) == 1, "plain Vietnamese query also matches accented titles and crossed d");
                search.Text = "nhiem vu"; Check(Visible(grid) == 1, "plain Vietnamese query matches accented descriptions");
                search.Text = "no-such-achievement";
                Check(Visible(grid) == 0 && Control(form, "emptyLabel").Visible &&
                    !Control(form, "achievementList").Visible,
                    "zero-result search displays a readable empty state rather than an underlying grid");
                Check(Control(form, "resetFilterButton").Visible, "zero-result search offers a filter reset");
                ((Button)Field(form, "resetFilterButton")).PerformClick();
                Check(search.TextLength == 0 && Visible(grid) == 6, "reset restores all achievements");
                search.Text = ""; filters[1].PerformClick(); Check(Visible(grid) == 4, "Locked filter");
                filters[2].PerformClick(); Check(Visible(grid) == 2, "Unlocked filter");
                filters[0].PerformClick();

                table.CurrentCell = table.Rows[3].Cells[2];
                Call(grid, "ProcessDataGridViewKey", new KeyEventArgs(Keys.Space));
                Check(Checked(grid).Length == 0 && table.Rows[3].Cells[0].ReadOnly, "Space and checkbox cannot select an unlocked achievement");
                table.Rows[3].Cells[0].Value = true;
                Check(!Convert.ToBoolean(table.Rows[3].Cells[0].Value) && Checked(grid).Length == 0, "unlocked item is also rejected by the value-change guard");
                table.Rows[0].Cells[0].Value = true;
                Check(Checked(grid).Length == 1 && Control(form, "claimButton").Enabled, "explicit checkbox enables Claim");
                ((Button)Field(form, "selectionMenuButton")).PerformClick();
                ContextMenuStrip menu = (ContextMenuStrip)Field(form, "selectionMenu");
                Check(menu.Items.Count == 3 && menu.Renderer != null, "selection menu exposes three themed actions");
                ((Button)Field(form, "sortButton")).PerformClick();
                ContextMenuStrip sortMenu = (ContextMenuStrip)Field(form, "sortMenu");
                Check(sortMenu.Items.Count == 6 && sortMenu.Renderer != null,
                    "sort menu provides six themed sorting modes");
                sortMenu.Close();
                menu.Close();
                search.Text = "Explorer";
                Check(Checked(grid).Length == 1 && Control(form, "selectedCountLabel").Text.Contains("1 hidden"), "filter preserves and discloses hidden selections");
                ((Button)Field(form, "selectionMenuButton")).PerformClick();
                menu.Items[0].PerformClick();
                menu.Close();
                Check(Checked(grid).Length == 2, "Select visible keeps hidden selections");
                filters[3].PerformClick();
                Check(Visible(grid) == 2 && search.Text == "" && Control(form, "selectedCountLabel").Text == "2 selected",
                    "Selected includes checks previously hidden by search");
                table.CurrentCell = table.Rows[0].Cells[2];
                Call(grid, "ProcessDataGridViewKey", new KeyEventArgs(Keys.Space));
                Application.DoEvents();
                Check(Checked(grid).Length == 1 && Visible(grid) == 1, "unchecking in Selected safely removes that row after edit");
                Key(form, Keys.Escape);
                Check(Visible(grid) == 6 && (int)Field(form, "currentFilter") == 0, "Escape restores All");
                search.Text = "First";
                ((Button)Field(form, "clearSelectionButton")).PerformClick();
                Check(Checked(grid).Length == 0 && !Control(form, "claimButton").Enabled, "Clear all also clears hidden selections");
                search.Text = "";
                table.CurrentCell = table.Rows[0].Cells[2];
                Call(grid, "ProcessDataGridViewKey", new KeyEventArgs(Keys.Space));
                Check(Checked(grid).Length == 1, "Space on title toggles checkbox");
                table.Rows[1].Cells[0].Value = true;

                object selection = Property(grid, "CheckedItems");
                string selectionPath = (string)Call(form, "CreateSelectionFile", selection);
                string[] selectedIds = File.ReadAllLines(selectionPath).Select(line => Encoding.UTF8.GetString(Convert.FromBase64String(line))).ToArray();
                Check(selectedIds.SequenceEqual(new[] { "FIRST_STEPS", "MASTER_EXPLORER" }), "selection file contains only the explicitly selected API IDs");
                Call(form, "CleanupWorker"); Check(!File.Exists(selectionPath), "temporary selection file cleaned up");
                Check(Field(form, "workerProcess") == null, "UI and serialization checks never start a worker");
                for (int scenario = 0; scenario < 2; scenario++)
                {
                    using (Process fakeWorker = new Process())
                    {
                        fakeWorker.StartInfo = new ProcessStartInfo
                        {
                            FileName = "powershell.exe",
                            Arguments = "-NoProfile -NonInteractive -Command Start-Sleep -Seconds 15",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        fakeWorker.Start();
                        Set(form, "workerProcess", fakeWorker);
                        Call(form, "SetBusy", true);
                        Check(Control(form, "cancelWorkerButton").Visible &&
                            Inside(form, Control(form, "cancelWorkerButton")),
                            "running worker expands header actions so Cancel stays visible");
                        Call(form, "StopWorker", scenario == 0);
                        Call(form, "SetBusy", false);
                        bool stopped = fakeWorker.WaitForExit(5000);
                        Check(stopped && (string)Field(form, "workerStopReason") ==
                            (scenario == 0 ? "timeout" : "cancelled"),
                            scenario == 0 ? "worker timeout terminates synthetic process" :
                                "manual cancellation terminates synthetic process");
                        Set(form, "workerProcess", null);
                        Set(form, "workerStopReason", null);
                    }
                }

                var outputCtor = typeof(DataReceivedEventArgs).GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(string) }, null);
                Check(outputCtor != null, "worker output protocol fixture can be constructed");
                if (outputCtor != null)
                {
                    Call(form, "WorkerOutput", null, outputCtor.Invoke(new object[] { "VERIFIED_COUNT=3" }));
                    Call(form, "WorkerOutput", null, outputCtor.Invoke(new object[] { "[OK]   FIRST_STEPS" }));
                    Check((int)Field(form, "lastVerifiedCount") == 3 &&
                        (int)Field(form, "lastAcceptedCount") == 1,
                        "claim verification report tracks verified and accepted results separately");
                    Action<string> emit = line => Call(form, "WorkerOutput", null, outputCtor.Invoke(new object[] { line }));
                    emit("DISCOVERED_COUNT=1"); emit(encoded);
                    Check(!(bool)Call(form, "IsCompleteList", 0, null), "a truncated stream without a success marker cannot publish");
                    emit("RESULT=LIST_SUCCESS");
                    Check((bool)Call(form, "IsCompleteList", 0, null), "complete worker list can be published in one batch");
                    Check(!(bool)Call(form, "IsCompleteList", 1, null) && !(bool)Call(form, "IsCompleteList", 0, "cancelled"),
                        "failed and cancelled workers do not publish buffered rows");
                    emit("DISCOVERED_COUNT=2");
                    Check(!(bool)Call(form, "IsCompleteList", 0, null), "count mismatch rejects a partial list");
                    emit(encoded);
                    Check(!(bool)Call(form, "IsCompleteList", 0, null), "duplicate achievement IDs reject the list");
                    ((IList)Field(form, "pendingRows")).Clear();
                    Set(form, "workerReportedListSuccess", false);
                    emit("DISCOVERED_COUNT=0");
                    Check(!(bool)Call(form, "IsCompleteList", 0, null), "zero count without a valid empty-game marker is insufficient");
                    emit("RESULT=LIST_EMPTY");
                    Check((bool)Call(form, "IsCompleteList", 0, null), "explicit empty-game marker and zero count are accepted");
                    emit("ACHIEVEMENT=0|9|bad|bad|bad");
                    Check(!(bool)Call(form, "IsCompleteList", 0, null), "malformed result cannot be mistaken for a valid empty game");
                    Check(Checked(grid).Length == 2 && Visible(grid) == 6, "receiving worker output never changes the visible selection before publication");
                    Application.DoEvents();
                }

                Call(form, "SetBusy", true);
                Check(Control(form, "progress").Visible,
                    "progress indicator becomes visible only while a worker is busy");
                string[] busyControls = { "preflightButton", "sortButton", "libraryButton", "browseButton", "pathBox", "languageToggleButton", "settingsButton", "searchBox", "achievementList", "clearSelectionButton", "selectionMenuButton", "claimButton" };
                Check(busyControls.All(name => !Control(form, name).Enabled) && filters.All(button => !button.Enabled), "busy state locks game, language, filters and selection");
                Call(form, "SetBusy", false);
                Check(!Control(form, "progress").Visible,
                    "progress indicator is hidden again as soon as busy state ends");
                Check(busyControls.All(name => Control(form, name).Enabled) && filters.All(button => button.Enabled)
                    && Control(form, "scanButton").Enabled == Directory.Exists(Control(form, "pathBox").Text), "idle state restores appropriate controls and respects valid scan path");
                Call(form, "AppendLog", "UI TEST: synthetic rows injected; no Steam scan or claim was performed.");
                Report("browse", Control(form, "browseButton")); Report("scan", Control(form, "scanButton"));
                Report("filter-all", filters[0]); Report("desktop-grid", table);
                Check(SingleRowsFit(form), "all single-row layout children fit their parents");
                Report("sort-control", Control(form, "sortButton"));
                Check(Inside(form, Control(form, "sortButton")) &&
                    Control(form, "sortButton").AccessibleName.Contains("Sort by"),
                    "achievement sorting button visible and labeled in main workspace");
                Capture(form, "desktop-en.png");
                File.Copy(Path.Combine(output, "desktop-en.png"), Path.Combine(output, "hero-repro.png"), true);

                ((Button)Field(form, "logToggleButton")).PerformClick();
                Check(Control(form, "logBox").Visible && (bool)Field(form, "logExpanded") &&
                    Control(form, "logBox").ForeColor.ToArgb() == Color.FromArgb(239,242,252).ToArgb(),
                    "first activity log expansion uses readable dark-mode foreground before theme changes");
                Check(Control(form, "logBox").Text.Contains("synthetic rows injected"), "activity log retains operation text");
                Check(Control(form, "logBox").Height >= (form.ClientSize.Height >= 800 ? 70 : 30)
                    && table.Height >= table.RowTemplate.Height,
                    "expanded activity log adapts to available viewport and preserves achievements");
                Report("expanded-log-grid", table); Report("expanded-log", Control(form, "logBox"));
                Capture(form, "log-en.png");
                ((Button)Field(form, "logToggleButton")).PerformClick();
                Check(!Control(form, "logBox").Visible && !(bool)Field(form, "logExpanded"), "activity log collapses");

                language.PerformClick();
                Check(Control(form, "claimButton").Text.Contains("Xem lại") && (string)table.Rows[0].Cells[3].Value == "Chưa mở", "Vietnamese controls and row status");
                Check(Checked(grid).Length == 2, "language change preserves selection");
                Set(game, "Name", "Trò chơi minh họa (dữ liệu giả lập) - Tên rất dài để kiểm tra hiển thị Unicode");
                Call(form, "SetInformation", game);
                form.Size = form.MinimumSize;
                Check(Inside(form, Control(form, "claimButton")) && Inside(form, search), "minimum size keeps Claim and search inside client area");
                Report("minimum-grid", table);
                Check(Control(form, "achievementScrollBar").Visible && Control(form, "achievementScrollBar").Width == 12,
                    "overflowing achievements use the themed scrollbar at minimum size");
                SetProperty(Field(form, "achievementScrollBar"), "Value", 1);
                Check((int)Property(grid, "FirstDisplayedScrollingRowIndex") == 1, "themed scrollbar moves the achievement list");
                Check(table.Height >= table.RowTemplate.Height, "minimum size leaves at least one complete achievement row");
                Check(SingleRowsFit(form), "minimum-size single-row layout children fit their parents");
                Capture(form, "minimum-vi.png");
                language.PerformClick();
                Check(Control(form, "claimButton").Text.Contains("Review") && (string)table.Rows[0].Cells[3].Value == "Locked", "English controls and row status restored");
                Key(form, Keys.Control | Keys.L);
                Check(Control(form, "libraryView").Visible && Control(Field(form, "libraryView"), "resume").Visible, "Ctrl+L keeps a resume route to the current game");
                ((Button)Field(Field(form,"libraryView"),"resume")).PerformClick();
                Check(!Control(form, "libraryView").Visible && Checked(grid).Length == 2, "returning from the library keeps pending selections");
                Key(form, Keys.Control | Keys.F);
                Check(search.Focused, "Ctrl+F focuses achievement search");
                Check(FitsButtons(form), "minimum English workspace buttons fit");

                Type confirmationType = application.GetType("UmiAchievementClaimer.ClaimConfirmationDialog");
                using (Form confirmation = (Form)Activator.CreateInstance(confirmationType, new object[] { game, Typed(Checked(grid)), items.Length, 1, true }))
                {
                    Prepare(confirmation);
                    CheckWindowTheme(confirmation, "confirmation window");
                    Check(confirmation.AcceptButton == confirmation.CancelButton && confirmation.CancelButton != null, "confirmation defaults Enter and Escape to Cancel");
                    Check(confirmation.DialogResult != DialogResult.OK, "opening confirmation does not accept a claim");
                    Check(confirmation.AcceptButton.DialogResult == DialogResult.Cancel, "default action has Cancel result");
                    Check(SingleRowsFit(confirmation), "confirmation action buttons fit their layout row");
                    Check(((ListBox)Field(confirmation, "review")).Items.Cast<object>().SequenceEqual(Checked(grid)), "review shows exactly the selected rows");
                    Check(Descendants(confirmation).Any(c => c.Text.Contains("1 hidden")), "review states how many selections were hidden");
                    Check(FitsButtons(confirmation), "confirm and cancel labels fit");
                    Capture(confirmation, "confirmation-en.png");
                    using (Form inspect = (Form)Activator.CreateInstance(application.GetType("UmiAchievementClaimer.AchievementInspector"),
                        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null,
                        new object[] { items[0], null, true }, null))
                    {
                        Prepare(inspect);
                        Check(SingleRowsFit(inspect) && inspect.Controls.Count > 0,
                            "achievement inspector displays read-only details without altering claim selection");
                        Capture(inspect, "achievement-inspector-en.png");
                    }
                    confirmation.AcceptButton.PerformClick();
                    Check(confirmation.DialogResult == DialogResult.Cancel, "default action cancels confirmation");
                }

                CheckSecondaryDialogs(form, items, game);
                CheckBatchAndLayout(form, table, items);
                form.ClientSize = new Size(1220, 840);
                var fonts = Descendants(form).Select(control => new { Control = control, Font = control.Font }).ToArray();
                form.AutoScaleMode = AutoScaleMode.None;
                form.MaximumSize = new Size(6000, 6000);
                form.Scale(new SizeF(1.5F, 1.5F));
                foreach (var entry in fonts)
                    entry.Control.Font = new Font(entry.Font.FontFamily, entry.Font.SizeInPoints * 1.5F, entry.Font.Style);
                Capture(form, "dpi150.png");
                Check(Inside(form, Control(form, "claimButton")), "150-percent geometry and font simulation keeps Claim visible");
                Check(Field(form, "workerProcess") == null && Field(form, "selectedAchievementFile") == null, "no worker or temporary selection remains");
            }
            CaptureVietnameseWorkspace();
            CheckInsightsAndHistory();
            CheckSteamLibrary();
            CheckArtworkFixture();
            Console.WriteLine("RESULT " + passed + " PASS, " + failed + " FAIL");
            Console.WriteLine("Scope: synthetic UI regression, cached public-artwork fixture rendering, DWM frame-color request acceptance and dark-mode readback only; Steam runtime and physical DPI are not exercised.");
            Console.WriteLine("DrawToBitmap does not verify native titlebar appearance. Caption/border color attributes are set-only, so their request HRESULTs are checked; client captures contain no painted imitation of the frame.");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception error)
        {
            Console.WriteLine("FATAL " + error);
            return 2;
        }
        finally
        {
            if (!string.IsNullOrEmpty(sandboxPath) && Directory.Exists(sandboxPath)) Directory.Delete(sandboxPath, true);
        }
    }
}
