using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    // The home screen and game switcher share one inventory and one search state.
    // Only the visible rows receive Windows controls or request local thumbnails.
    internal sealed class LibraryView : UserControl
    {
        private readonly Label heading = new Label { TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        private readonly Label caption = new Label { TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        private readonly Label empty = new Label { TextAlign = ContentAlignment.MiddleCenter };
        internal readonly SearchField Search = new SearchField();
        private readonly UmiButton favorites = new UmiButton { IconKind = Glyph.Star };
        private readonly UmiButton browse = new UmiButton { IconKind = Glyph.Folder };
        private readonly UmiButton reload = new UmiButton { IconKind = Glyph.Refresh };
        private readonly UmiButton changeView = new UmiButton();
        private readonly UmiButton resume = new UmiButton { IconKind = Glyph.ArrowLeft };
        private readonly Panel viewport = new DoubleBufferedPanel();
        private readonly ThemedScrollBar bar = new ThemedScrollBar();
        private readonly ToolTip tips = new ToolTip();
        private readonly List<GameTile> tiles = new List<GameTile>();
        private readonly Dictionary<string, Image> covers = new Dictionary<string, Image>();
        private readonly HashSet<string> loading = new HashSet<string>();
        private readonly List<SteamInstalledGame> all = new List<SteamInstalledGame>();
        private List<SteamInstalledGame> shown = new List<SteamInstalledGame>();
        private readonly bool readCovers;
        private bool english, list, starred, reflowing, hasGame, discovering, readFailed, ready;
        private bool compactCue;
        private int columns, rowHeight, scroll, contentHeight, focused;
        private int generation;
        internal event Action<SteamInstalledGame> GameChosen;
        internal event EventHandler BrowseRequested;
        internal event EventHandler ResumeRequested;
        internal event Action<string> LoadFailed;
        internal int ResultCount { get { return shown.Count; } }
        internal int Count { get { return all.Count; } }
        internal bool ListMode { get { return list; } }
        internal int CoverCount { get { return covers.Values.Count(i => i != null); } }
        internal Image FindCover(string id)
        {
            Image value;
            return id != null && covers.TryGetValue(id, out value) ? value : null;
        }
        internal LibraryView(bool readCovers)
        {
            this.readCovers = readCovers;
            DoubleBuffered = true;
            TabStop = false;
            Font = UiTheme.Font(9.5F);
            list = UserPreferences.Read("list", false);
            heading.Font = UiTheme.DisplayFont(19F, FontStyle.Bold);
            caption.Font = UiTheme.Font(9.5F);
            empty.Font = UiTheme.Font(11F);
            foreach (var b in new[] { browse, favorites, changeView, reload, resume }) b.Margin = Padding.Empty;
            Controls.AddRange(new Control[] { heading, caption, Search, favorites, changeView, reload, browse, resume, viewport, bar });
            viewport.Controls.Add(empty);
            favorites.Click += delegate { starred = !starred; Filter(); };
            browse.Click += delegate { if (BrowseRequested != null) BrowseRequested(this, EventArgs.Empty); };
            resume.Click += delegate { if (ResumeRequested != null) ResumeRequested(this, EventArgs.Empty); };
            changeView.Click += delegate {
                list = !list;
                UserPreferences.Save("list", list);
                scroll = 0;
                UpdateLabels();
                PerformLayout();
            };
            reload.Click += delegate { Discover(); };
            Search.Input.TextChanged += delegate { Filter(); };
            Search.Input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Down && shown.Count > 0) { FocusIndex(0); e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.Enter && shown.Count == 1) { Choose(shown[0]); e.SuppressKeyPress = true; }
            };
            bar.ValueChanged += delegate { scroll = bar.Value; LayoutTiles(); };
            bar.MouseWheel += HandleWheel;
            ready = true;
            SetLanguage(false);
            RefreshTheme();
        }

        private string L(string vi, string en) { return english ? en : vi; }
        internal void AllowResume(bool value) { hasGame = value; PerformLayout(); }
        internal void RestoreGame(string id)
        {
            Filter();
            int index = shown.FindIndex(g => string.Equals(g.AppId, id, StringComparison.Ordinal));
            if (index >= 0) FocusIndex(index);
        }
        internal void FocusSearch() { Search.Input.Focus(); Search.Input.SelectAll(); }
        internal void SetLanguage(bool value)
        {
            english = value;
            SetSearchCue();
            heading.Text = L("Thư viện Steam", "Steam library");
            browse.Text = L("Chọn thư mục", "Browse folder");
            resume.Text = L("Quay lại", "Go back");
            favorites.Text = L("Yêu thích", "Favorites");
            bar.AccessibleName = L("Cuộn thư viện", "Scroll library");
            reload.AccessibleName = L("Tìm lại game đã cài", "Refresh installed games");
            tips.SetToolTip(reload, reload.AccessibleName + " (F5)");
            tips.SetToolTip(browse, L("Chọn thư mục game thủ công", "Select a game folder manually"));
            UpdateLabels();
            PerformLayout();
        }
        private void SetSearchCue()
        {
            Search.SetCue(compactCue ? L("Tên hoặc AppID", "Name or AppID") : L("Tìm game hoặc AppID", "Find a game or AppID"), L("Xóa tìm kiếm", "Clear search"));
        }
        private void UpdateLabels()
        {
            changeView.IconKind = list ? Glyph.Grid : Glyph.List;
            changeView.AccessibleName = list ? L("Xem dạng lưới", "Grid view") : L("Xem dạng danh sách", "List view");
            tips.SetToolTip(changeView, changeView.AccessibleName);
            favorites.IconKind = starred ? Glyph.StarOn : Glyph.Star;
            favorites.ForeColor = starred ? UiTheme.AccentInk : UiTheme.Text;
            favorites.BackColor = starred ? UiTheme.Mix(UiTheme.Surface, UiTheme.Primary, 16) : UiTheme.SurfaceMuted;
            favorites.AccessibleDescription = starred ? L("Chỉ hiện game yêu thích", "Showing favorites") : L("Hiện mọi game", "Showing all games");
            UpdateCaption(caption.Width);
            empty.Text = discovering ? L("Đang tìm game đã cài…", "Finding installed games…") :
                readFailed ? L("Không đọc được thư viện.\nChọn thư mục game hoặc thử quét lại.", "Couldn’t read the library.\nBrowse to a game folder or refresh.") :
                all.Count == 0 ? L("Chưa tìm thấy game Steam trên máy.\nChọn thư mục cài game để tiếp tục.", "No installed Steam games found.\nBrowse to a game folder to continue.") :
                Search.Input.TextLength > 0 ? L("Không có game phù hợp.\nThử tên khác hoặc xóa tìm kiếm.", "No matching games.\nTry a different name or clear the search.") :
                L("Bạn chưa đánh dấu game yêu thích.\nTắt bộ lọc Yêu thích rồi bấm ngôi sao cạnh tên game.", "No favorites yet.\nTurn off Favorites and select the star beside a game.");
            empty.Visible = shown.Count == 0;
            reload.Enabled = !discovering;
        }
        private void UpdateCaption(int available)
        {
            string count = shown.Count == all.Count ? all.Count.ToString() : shown.Count + "/" + all.Count;
            caption.Text = discovering ? L("Đang đọc thư viện…", "Reading the library…") :
                count + (available < S(289) ? L(" game", shown.Count == 1 ? " game" : " games")
                    : L(" game  ·  Chọn game để xem thành tựu", (shown.Count == 1 ? " game" : " games") + "  ·  Select a game to view achievements"));
        }
        internal void RefreshTheme()
        {
            BackColor = viewport.BackColor = UiTheme.Canvas;
            ForeColor = heading.ForeColor = UiTheme.Text;
            caption.ForeColor = empty.ForeColor = UiTheme.MutedText;
            Search.RefreshTheme();
            foreach (var b in new[] { browse, favorites, changeView, reload, resume }) UiTheme.StyleButton(b, UmiButtonStyle.Secondary);
            foreach (var tile in tiles) tile.RefreshTheme();
            UpdateLabels();
            bar.RefreshTheme();
            Invalidate(true);
        }
        internal async void Discover()
        {
            if (discovering || IsDisposed || Disposing) return;
            discovering = true;
            readFailed = false;
            UpdateLabels();
            try
            {
                var found = await Task.Run(() => SteamLibraryCatalog.Discover());
                if (IsDisposed || Disposing) return;
                Populate(found);
            }
            catch (Exception error)
            {
                if (IsDisposed || Disposing) return;
                if (LoadFailed != null) LoadFailed(error.Message);
                readFailed = true;
                Populate(null);
            }
            finally
            {
                if (!IsDisposed && !Disposing) { discovering = false; UpdateLabels(); }
            }
        }
        internal void Populate(IEnumerable<SteamInstalledGame> games)
        {
            generation++;
            loading.Clear();
            foreach (var tile in tiles) tile.Cover = null;
            foreach (var image in covers.Values) if (image != null) image.Dispose();
            covers.Clear();
            all.Clear();
            // Steamworks Common Redistributables is a shared runtime, never a playable title.
            if (games != null) all.AddRange(games.Where(x => x != null && x.AppId != "228980"));
            Filter();
        }
        internal void Filter()
        {
            string search = Search.Input.Text.Trim();
            shown = all.Where(g => (!starred || GameLibraryPreferences.IsFavorite(g.AppId)) &&
                (search.Length == 0 || SearchText.Matches(g.Name, search) ||
                    g.AppId.IndexOf(search, StringComparison.Ordinal) >= 0))
                .OrderByDescending(g => GameLibraryPreferences.IsFavorite(g.AppId))
                .ThenBy(g => GameLibraryPreferences.RecentRank(g.AppId))
                .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            focused = scroll = 0;
            UpdateLabels();
            PerformLayout();
        }
        private void ToggleFavorite(SteamInstalledGame game)
        {
            if (game == null || !Enabled || !Visible) return;
            GameLibraryPreferences.ToggleFavorite(game.AppId);
            Filter();
            int index = shown.IndexOf(game);
            if (index >= 0) FocusIndex(index);
            else if (shown.Count > 0) FocusIndex(0);
            else favorites.Focus();
        }
        private void Choose(SteamInstalledGame game)
        {
            if (game != null && GameChosen != null && Visible && Enabled) GameChosen(game);
        }
        private int S(int value) { return (int)Math.Round(value * Math.Max(.90, Font.Height / 17.0)); }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!ready || reflowing || Width < 100 || Height < 80) return;
            int gap = S(8), size = S(38);
            int width = ClientSize.Width;
            int right = width;
            int y = S(21);
            resume.Visible = hasGame;
            bool compactResume = hasGame && width < S(946);
            int x = hasGame ? (compactResume ? size : S(98)) + S(12) : 0;
            if (hasGame)
            {
                resume.Bounds = new Rectangle(0, y, x - S(12), size);
                resume.Text = compactResume ? "" : L("Quay lại", "Go back");
                resume.AccessibleName = L("Quay lại game", "Return to game");
                tips.SetToolTip(resume, resume.AccessibleName + " (Esc)");
            }
            foreach (var button in new[] { browse, reload, changeView, favorites })
            {
                int w = button == browse ? S(139) : button == favorites ? S(108) : size;
                right -= w;
                button.Bounds = new Rectangle(right, y, w, size);
                right -= gap;
            }
            int searchWidth = Math.Min(S(295), Math.Max(S(184), right - x - S(288)));
            Search.Bounds = new Rectangle(right - searchWidth, y, searchWidth, size);
            if (compactCue != (searchWidth < S(205))) { compactCue = searchWidth < S(205); SetSearchCue(); }
            int available = Search.Left - x - gap;
            heading.Text = available < S(207) ? L("Thư viện", "Library") : L("Thư viện Steam", "Steam library");
            heading.Bounds = new Rectangle(x, S(9), Math.Max(1, available), S(34));
            caption.Bounds = new Rectangle(x + 1, S(43), Math.Max(1, available), S(23));
            UpdateCaption(available);
            int top = S(79);
            viewport.Bounds = new Rectangle(0, top, bar.Visible ? width - S(18) : width, Math.Max(1, ClientSize.Height - top - S(6)));
            bar.Bounds = new Rectangle(width - S(12), top, S(12), viewport.Height);
            LayoutTiles();
        }

        private void LayoutTiles()
        {
            if (!ready || reflowing || viewport.Width <= 30 || viewport.Height <= 0) return;
            reflowing = true;
            viewport.SuspendLayout();
            try
            {
                int gap = list ? S(8) : S(16);
                int width = ClientSize.Width;
                columns = list ? (width >= S(880) ? 2 : 1) :
                    Math.Max(1, Math.Min(8, (width + gap) / S(227)));
                int rows = (shown.Count + columns - 1) / columns;
                int cardWidth = (width - gap * (columns - 1)) / columns;
                rowHeight = list ? S(74) : (int)Math.Round(cardWidth / 2.14) + S(45);
                rowHeight += gap;
                contentHeight = Math.Max(0, rows * rowHeight - gap);
                if (contentHeight > viewport.Height)
                {
                    width -= S(18);
                    cardWidth = (width - gap * (columns - 1)) / columns;
                }
                viewport.Width = width;
                scroll = Math.Max(0, Math.Min(scroll, contentHeight - viewport.Height));
                bar.SetRange(0, Math.Max(0, contentHeight - 1), viewport.Height, scroll);
                empty.Bounds = viewport.ClientRectangle;
                int first = scroll / rowHeight;
                int end = Math.Min(rows, (scroll + viewport.Height + rowHeight - 1) / rowHeight);
                int used = 0;
                for (int i = first * columns; i < Math.Min(shown.Count, end * columns); i++)
                {
                    if (used == tiles.Count)
                    {
                        var next = new GameTile();
                        next.OpenGame += Choose;
                        next.ToggleStar += ToggleFavorite;
                        next.Navigate += FocusIndex;
                        next.MouseWheel += HandleWheel;
                        next.FocusSearch += FocusSearch;
                        tiles.Add(next);
                        viewport.Controls.Add(next);
                    }
                    GameTile tile = tiles[used++];
                    int col = i % columns;
                    int x = col * (cardWidth + gap);
                    tile.Bounds = new Rectangle(x, (i / columns) * rowHeight - scroll,
                        col == columns - 1 ? width - x : cardWidth, rowHeight - gap);
                    SteamInstalledGame game = shown[i];
                    tile.Bind(game, i, columns, english, list, FindCover(game.AppId), tips);
                    tile.Visible = true;
                    tile.TabIndex = used;
                    if (readCovers && Visible && !covers.ContainsKey(game.AppId) && loading.Add(game.AppId))
                        LoadCover(game.AppId, generation);
                }
                for (int i = used; i < tiles.Count; i++) tiles[i].Visible = false;
            }
            finally { viewport.ResumeLayout(); reflowing = false; }
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (ready && Visible) LayoutTiles();
        }
        private static readonly System.Threading.SemaphoreSlim coverSlots = new System.Threading.SemaphoreSlim(3);
        private async void LoadCover(string id, int request)
        {
            Image image = null;
            await coverSlots.WaitAsync();
            try
            {
                if (IsDisposed || Disposing || request != generation) return;
                image = await Task.Run(() => SteamArtwork.TryLocalSteamCover(id));
            }
            finally { coverSlots.Release(); }
            if (IsDisposed || Disposing || request != generation)
            {
                if (image != null) image.Dispose();
                return;
            }
            loading.Remove(id);
            covers[id] = image;
            foreach (var tile in tiles)
                if (tile.Game != null && tile.Game.AppId == id) { tile.Cover = image; tile.Invalidate(); }
            if (covers.Count > Math.Max(80, tiles.Count))
            {
                string evict = covers.Keys.FirstOrDefault(key => !tiles.Any(t => t.Visible && t.Game != null && t.Game.AppId == key));
                if (evict != null)
                {
                    foreach (var tile in tiles) if (tile.Game != null && tile.Game.AppId == evict) tile.Cover = null;
                    if (covers[evict] != null) covers[evict].Dispose();
                    covers.Remove(evict);
                }
            }
        }
        private void HandleWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            bar.Value -= Math.Sign(e.Delta) * Math.Max(S(48), rowHeight / 2) * Math.Max(1, Math.Abs(e.Delta) / 120);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { HandleWheel(this, e); }
        private void FocusIndex(int index)
        {
            if (shown.Count == 0 || columns == 0) return;
            focused = Math.Max(0, Math.Min(shown.Count - 1, index));
            int y = focused / columns * rowHeight;
            if (y < scroll) bar.Value = y;
            else if (y + rowHeight > scroll + viewport.Height) bar.Value = y + rowHeight - viewport.Height;
            var tile = tiles.FirstOrDefault(t => t.Visible && t.Index == focused);
            if (tile != null) tile.Focus();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                generation++;
                foreach (Image image in covers.Values) if (image != null) image.Dispose();
                covers.Clear();
                tips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    internal sealed class DoubleBufferedPanel : Panel
    {
        internal DoubleBufferedPanel() { DoubleBuffered = true; }
    }

    internal sealed class GameTile : Button
    {
        internal event Action<SteamInstalledGame> OpenGame;
        internal event Action<SteamInstalledGame> ToggleStar;
        internal event Action<int> Navigate;
        internal event Action FocusSearch;
        internal int Index { get; private set; }
        internal SteamInstalledGame Game { get; private set; }
        internal Image Cover;
        private readonly UmiButton star = new UmiButton();
        private readonly Font title = UiTheme.Font(9.75F, FontStyle.Bold);
        private readonly Font meta = UiTheme.Font(9F);
        private bool hover, list, favorite, english;
        private int columns;
        internal GameTile()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            Margin = Padding.Empty;
            star.TabStop = false;
            star.Click += delegate { if (ToggleStar != null) ToggleStar(Game); };
            Controls.Add(star);
            RefreshTheme();
        }
        internal void RefreshTheme()
        {
            UiTheme.StyleButton(star, UmiButtonStyle.Ghost);
            star.ForeColor = favorite ? UiTheme.Warning : UiTheme.MutedText;
            BackColor = star.BackColor = UiTheme.Surface;
            Invalidate();
        }
        internal void Bind(SteamInstalledGame game, int index, int columnCount, bool en, bool compact, Image cover, ToolTip tips)
        {
            Game = game;
            Index = index;
            columns = columnCount;
            list = compact;
            english = en;
            Cover = cover;
            favorite = GameLibraryPreferences.IsFavorite(game.AppId);
            star.IconKind = favorite ? Glyph.StarOn : Glyph.Star;
            star.ForeColor = favorite ? UiTheme.Warning : UiTheme.MutedText;
            star.AccessibleName = (favorite ? (en ? "Remove favorite" : "Bỏ yêu thích") : (en ? "Add favorite" : "Thêm yêu thích")) + " · " + game.Name;
            int size = Math.Max(28, Font.Height * 2);
            star.Bounds = new Rectangle(Width - size - 7, list ? (Height - size) / 2 : Height - (Foot + size) / 2, size, size);
            AccessibleName = (en ? "Scan " : "Quét ") + game.Name;
            AccessibleDescription = "AppID " + game.AppId + " · " + game.Folder;
            tips.SetToolTip(this, game.Name + Environment.NewLine + AccessibleDescription);
            tips.SetToolTip(star, star.AccessibleName + " (F)");
            Invalidate();
        }
        private int Foot { get { return (int)Math.Round(Font.Height * 45 / 17.0); } }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Game != null && OpenGame != null) OpenGame(Game);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.F: if (ToggleStar != null) ToggleStar(Game); return true;
                case Keys.Home: if (Navigate != null) Navigate(0); return true;
                case Keys.End: if (Navigate != null) Navigate(int.MaxValue); return true;
                case Keys.Left: if (Navigate != null) Navigate(Index - 1); return true;
                case Keys.Right: if (Navigate != null) Navigate(Index + 1); return true;
                case Keys.Up: if (Index < columns && FocusSearch != null) FocusSearch(); else if (Navigate != null) Navigate(Index - columns); return true;
                case Keys.Down: if (Navigate != null) Navigate(Index + columns); return true;
                case Keys.Enter: PerformClick(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; star.BackColor = UiTheme.Mix(UiTheme.Surface, UiTheme.Primary, 9); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; star.BackColor = UiTheme.Surface; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Game == null || Height < 10 || Width < 20) return;
            Graphics g = e.Graphics;
            g.Clear(UiTheme.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool active = hover || Focused;
            var rect = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath shape = UiTheme.RoundedRectangle(rect, 10))
            using (var surface = new SolidBrush(hover ? UiTheme.Mix(UiTheme.Surface, UiTheme.Primary, 9) : UiTheme.Surface))
            using (var edge = new Pen(active ? UiTheme.AccentInk : UiTheme.Border, active ? 2 : 1))
            {
                g.FillPath(surface, shape);
                GraphicsState saved = g.Save();
                g.SetClip(shape);
                Rectangle art = list ? new Rectangle(0, 0, Math.Min(Width / 3, (int)(Height * 2.14)), Height)
                    : new Rectangle(0, 0, Width, Math.Max(1, Height - Foot));
                if (Cover != null)
                {
                    float scale = Math.Max(art.Width / (float)Cover.Width, art.Height / (float)Cover.Height);
                    float w = art.Width / scale, h = art.Height / scale;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(Cover, art, (Cover.Width - w) / 2F, (Cover.Height - h) / 2F, w, h, GraphicsUnit.Pixel);
                }
                else
                {
                    using (var bg = new SolidBrush(UiTheme.Mix(UiTheme.SurfaceMuted, UiTheme.Primary, 6))) g.FillRectangle(bg, art);
                    int d = Math.Min(art.Height / 2, 44);
                    UiGlyph.Draw(g, Glyph.Trophy, new Rectangle((art.Width - d) / 2, (art.Height - d) / 2, d, d), UiTheme.AccentInk);
                }
                g.Restore(saved);
                g.DrawPath(edge, shape);
                int left = list ? art.Right + 14 : 13;
                int h1 = list ? Height / 2 : Foot;
                var nameBounds = new Rectangle(left, list ? 4 : art.Bottom, Math.Max(1, star.Left - left - 4), h1);
                TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                int available = nameBounds.Width;
                int measured = TextRenderer.MeasureText(g, Game.Name, title, new Size(32767, 32767),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                if (!list && measured > available)
                {
                    var wrap = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl;
                    int block = Math.Min(2 * title.Height, nameBounds.Height);
                    nameBounds.Y += (nameBounds.Height - block) / 2;
                    nameBounds.Height = block;
                    TextRenderer.DrawText(g, Game.Name, title, nameBounds, UiTheme.Text, wrap);
                }
                else TextRenderer.DrawText(g, Game.Name, title, nameBounds, UiTheme.Text, flags | (list ? TextFormatFlags.Bottom : TextFormatFlags.VerticalCenter));
                if (list)
                {
                    string recent = GameLibraryPreferences.RecentRank(Game.AppId) == int.MaxValue ? "" : (english ? "  ·  Recent" : "  ·  Gần đây");
                    TextRenderer.DrawText(g, "AppID " + Game.AppId + recent, meta,
                        new Rectangle(left, Height / 2 + 6, nameBounds.Width, Height / 2 - 7), UiTheme.MutedText, flags);
                }
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { title.Dispose(); meta.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // Retain native keyboard navigation for secondary lists with our shared themed scrollbar.
    internal sealed class FlatLibraryList : ListBox
    {
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.Style &= ~0x00200000; return p; }
        }
    }
}
