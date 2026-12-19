using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
internal sealed class AchievementGrid : DataGridView
{
    public readonly List<AchievementItem> Items = new List<AchievementItem>();
    private readonly HashSet<AchievementItem> checkedItems = new HashSet<AchievementItem>();
    private string query = string.Empty;
    private int filter;
    private int sortMode;
    private bool english = true;
    private bool updating;
    private Font titleFont;

    public event EventHandler ChecksChanged;
    public event EventHandler SelectedItemChanged;
    public Func<AchievementItem, Image> ArtworkProvider { get; set; }
    public int UnlockedCount { get; private set; }
    public int CheckedCount { get { return checkedItems.Count; } }
    public int VisibleLockedCount { get { return Rows.Cast<DataGridViewRow>().Count(r => !((AchievementItem)r.Tag).Achieved); } }
    public int VisibleCheckedCount { get { return checkedItems.Count == 0 ? 0 : Rows.Cast<DataGridViewRow>().Count(r => checkedItems.Contains((AchievementItem)r.Tag)); } }
    private int hovered = -1;

    public AchievementGrid()
    {
        DoubleBuffered = true;
        BackgroundColor = UiTheme.Surface;
        BorderStyle = BorderStyle.None;
        GridColor = UiTheme.Border;
        Font = UiTheme.Font(9.5F);
        ForeColor = UiTheme.Text;
        RowHeadersVisible = false;
        ColumnHeadersVisible = false;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        AllowUserToResizeColumns = false;
        AutoGenerateColumns = false;
        MultiSelect = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        CellBorderStyle = DataGridViewCellBorderStyle.None;
        EditMode = DataGridViewEditMode.EditProgrammatically;
        // The list uses a themed companion scrollbar so it stays inside the Steam Midnight surface.
        ScrollBars = ScrollBars.None;
        EnableHeadersVisualStyles = false;
        ShowCellToolTips = true;
        AccessibleName = "Achievements";
        DefaultCellStyle.BackColor = UiTheme.Surface;
        DefaultCellStyle.ForeColor = UiTheme.Text;
        DefaultCellStyle.SelectionBackColor = UiTheme.SurfaceMuted;
        DefaultCellStyle.SelectionForeColor = UiTheme.Text;
        DefaultCellStyle.NullValue = string.Empty;

        Columns.Add(new DataGridViewCheckBoxColumn { Name = "Selected", HeaderText = "Select", Width = 40 });
        Columns.Add(new DataGridViewTextBoxColumn { Name = "Symbol", HeaderText = "", Width = 44, ReadOnly = true });
        Columns.Add(new DataGridViewTextBoxColumn { Name = "Achievement", HeaderText = "Achievement", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
        Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", Width = 105, ReadOnly = true });
        foreach (DataGridViewColumn column in Columns)
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        ApplyMetrics();

        CellMouseEnter += delegate(object sender, DataGridViewCellEventArgs e) {
            if (e.RowIndex == hovered) return;
            int old = hovered; hovered = e.RowIndex;
            if (old >= 0 && old < Rows.Count) InvalidateRow(old);
            if (hovered >= 0 && hovered < Rows.Count) InvalidateRow(hovered);
        };
        MouseLeave += delegate { hovered = -1; Invalidate(); };
        CellMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e)
        {
            // The entire first cell is the hit target, including the area around the drawn check.
            if (!Enabled || e.Button != MouseButtons.Left || e.ColumnIndex != 0 || e.RowIndex < 0 || e.Clicks != 1) return;
            DataGridViewRow row = Rows[e.RowIndex];
            var item = row.Tag as AchievementItem;
            if (item != null && !item.Achieved) row.Cells[0].Value = !Convert.ToBoolean(row.Cells[0].Value);
        };
        CellValueChanged += delegate(object sender, DataGridViewCellEventArgs e)
        {
            if (updating || e.RowIndex < 0 || e.ColumnIndex != 0)
                return;
            DataGridViewRow row = Rows[e.RowIndex];
            AchievementItem item = row.Tag as AchievementItem;
            if (item == null)
                return;
            if (item.Achieved)
            {
                if (Convert.ToBoolean(row.Cells[0].Value)) row.Cells[0].Value = false;
                return;
            }
            if (Convert.ToBoolean(row.Cells[0].Value))
                checkedItems.Add(item);
            else
                checkedItems.Remove(item);
            InvalidateRow(e.RowIndex);
            RaiseChecksChanged();
        };
        SelectionChanged += delegate
        {
            if (!updating && SelectedItemChanged != null)
                SelectedItemChanged(this, EventArgs.Empty);
        };
    }

    public void ReplaceItems(IEnumerable<AchievementItem> items)
    {
        checkedItems.Clear();
        Items.Clear();
        Items.AddRange(items);
        UnlockedCount = Items.Count(i => i.Achieved);
        ApplyFilter(query, filter);
        RaiseChecksChanged();
    }

    public IEnumerable<AchievementItem> CheckedItems
    {
        get { return Items.Where(checkedItems.Contains).ToArray(); }
    }

    public AchievementItem SelectedItem
    {
        get { return CurrentRow == null ? null : CurrentRow.Tag as AchievementItem; }
    }

    public int VisibleCount { get { return Rows.Count; } }
    public int SortMode { get { return sortMode; } set { sortMode = Math.Max(0, Math.Min(5, value)); ApplyFilter(query, filter); } }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!Enabled || e.Delta == 0) return;
        var handled = e as HandledMouseEventArgs;
        if (handled != null) handled.Handled = true;
        ScrollBy(e.Delta);
    }

    public void ScrollBy(int delta)
    {
        if (Rows.Count == 0)
            return;
        int visible = VisibleRows();
        int maximum = Math.Max(0, Rows.Count - visible);
        int current = FirstDisplayedScrollingRowIndex;
        if (current < 0)
            current = 0;
        int step = Math.Max(1, Math.Abs(delta) / 120) * Math.Max(1, SystemInformation.MouseWheelScrollLines < 0 ? visible : SystemInformation.MouseWheelScrollLines);
        int next = Math.Max(0, Math.Min(maximum, current + (delta < 0 ? step : -step)));
        if (next == current)
            return;
        try { FirstDisplayedScrollingRowIndex = next; }
        catch (ArgumentOutOfRangeException) { }
        Invalidate();
    }

    public int VisibleRows()
    {
        return Math.Max(1, ClientSize.Height / Math.Max(1, RowTemplate.Height));
    }

    public void RefreshTheme()
    {
        BackgroundColor = UiTheme.Surface;
        GridColor = UiTheme.Border;
        ForeColor = UiTheme.Text;
        DefaultCellStyle.BackColor = UiTheme.Surface;
        DefaultCellStyle.ForeColor = UiTheme.Text;
        DefaultCellStyle.SelectionBackColor = UiTheme.SurfaceMuted;
        DefaultCellStyle.SelectionForeColor = UiTheme.Text;
        Invalidate();
    }

    public bool English
    {
        get { return english; }
        set
        {
            english = value;
            AccessibleName = english ? "Achievements" : "Danh sách thành tựu";
            Columns[0].HeaderText = english ? "Select" : "Chọn";
            Columns[3].HeaderText = english ? "Status" : "Trạng thái";
            foreach (DataGridViewRow row in Rows)
                row.Cells[3].Value = Status((AchievementItem)row.Tag);
            Invalidate();
        }
    }

    public void AddItem(AchievementItem item)
    {
        if (item == null)
            return;
        Items.Add(item);
        if (item.Achieved) UnlockedCount++;
        if (Matches(item))
        {
            AddRow(item);
            if (ReferenceEquals(SelectedItem, item) && SelectedItemChanged != null)
                SelectedItemChanged(this, EventArgs.Empty);
        }
    }

    public void ClearItems()
    {
        updating = true;
        try
        {
            Items.Clear();
            UnlockedCount = 0;
            checkedItems.Clear();
            Rows.Clear();
        }
        finally { updating = false; }
        RaiseChecksChanged();
        if (SelectedItemChanged != null)
            SelectedItemChanged(this, EventArgs.Empty);
    }

    public void ApplyFilter(string search, int state)
    {
        AchievementItem current = SelectedItem;
        query = (search ?? string.Empty).Trim();
        filter = state;
        updating = true;
        SuspendLayout();
        try
        {
            Rows.Clear();
            IEnumerable<AchievementItem> result = Items.Where(Matches);
            if (sortMode == 1) result = result.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            if (sortMode == 2) result = result.OrderBy(x => x.Achieved).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            if (sortMode == 3) result = result.OrderByDescending(x => x.Achieved).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            if (sortMode == 4) result = result.OrderBy(x => x.GlobalPercent < 0 ? double.MaxValue : x.GlobalPercent);
            if (sortMode == 5) result = result.OrderByDescending(x => x.GlobalPercent);
            hovered = -1;
            DataGridViewRow[] rows = result.Select(CreateRow).ToArray();
            if (rows.Length > 0) Rows.AddRange(rows);
            foreach (DataGridViewRow row in Rows)
                if (ReferenceEquals(row.Tag, current))
                {
                    CurrentCell = row.Cells[2];
                    break;
                }
        }
        finally
        {
            ResumeLayout();
            updating = false;
        }
        if (SelectedItemChanged != null)
            SelectedItemChanged(this, EventArgs.Empty);
        Invalidate();
    }

    public void SetChecks(Func<AchievementItem, bool> predicate)
    {
        if (predicate == null)
            throw new ArgumentNullException("predicate");
        updating = true;
        try
        {
            foreach (DataGridViewRow row in Rows)
            {
                AchievementItem item = (AchievementItem)row.Tag;
                bool selected = !item.Achieved && predicate(item);
                if (selected)
                    checkedItems.Add(item);
                else
                    checkedItems.Remove(item);
                row.Cells[0].Value = selected;
            }
        }
        finally { updating = false; }
        Invalidate();
        RaiseChecksChanged();
    }

    public void ClearChecks()
    {
        checkedItems.Clear();
        updating = true;
        try
        {
            foreach (DataGridViewRow row in Rows)
                row.Cells[0].Value = false;
        }
        finally { updating = false; }
        Invalidate();
        RaiseChecksChanged();
    }

    private bool Matches(AchievementItem item)
    {
        return (filter != 1 || !item.Achieved) && (filter != 2 || item.Achieved)
            && (filter != 3 || checkedItems.Contains(item))
            && (query.Length == 0 || SearchText.Matches(item.Name, query) || Contains(item.Id, query) || SearchText.Matches(item.Description, query));
    }

    private static bool Contains(string text, string search)
    {
        return text != null && text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private string Status(AchievementItem item)
    {
        return english ? (item.Achieved ? "Unlocked" : "Locked") : (item.Achieved ? "Đã mở" : "Chưa mở");
    }

    private DataGridViewRow CreateRow(AchievementItem item)
    {
        DataGridViewRow row = (DataGridViewRow)RowTemplate.Clone();
        row.CreateCells(this, checkedItems.Contains(item), string.Empty,
            (item.Name ?? item.Id) + Environment.NewLine + (item.Description ?? string.Empty), Status(item));
        row.Tag = item;
        row.Cells[0].ReadOnly = item.Achieved;
        string tooltip = (item.Name ?? item.Id) + Environment.NewLine + (item.Description ?? string.Empty)
            + Environment.NewLine + "API ID  " + item.Id;
        foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = tooltip;
        return row;
    }
    private void AddRow(AchievementItem item)
    {
        bool previous = updating;
        updating = true;
        try { Rows.Add(CreateRow(item)); }
        finally { updating = previous; }
    }

    private void RaiseChecksChanged()
    {
        if (ChecksChanged != null)
            ChecksChanged(this, EventArgs.Empty);
    }

    protected override bool ProcessDataGridViewKey(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space && e.Modifiers == Keys.None && Enabled && CurrentRow != null)
        {
            if (SelectedItem == null || SelectedItem.Achieved) return true;
            DataGridViewCell checkbox = CurrentRow.Cells[0];
            checkbox.Value = !Convert.ToBoolean(checkbox.Value);
            e.Handled = true;
            return true;
        }
        return base.ProcessDataGridViewKey(e);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Space && Enabled && CurrentRow != null)
        {
            if (SelectedItem == null || SelectedItem.Achieved) return true;
            DataGridViewCell checkbox = CurrentRow.Cells[0];
            checkbox.Value = !Convert.ToBoolean(checkbox.Value);
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (titleFont != null)
            titleFont.Dispose();
        titleFont = UiTheme.Font(Font.SizeInPoints + .25F, FontStyle.Bold);
        if (Columns.Count == 4)
            ApplyMetrics();
    }

    private void ApplyMetrics()
    {
        float scale = Font.Height / 15F;
        RowTemplate.Height = Math.Max(48, Font.Height * 3 - 1);
        foreach (DataGridViewRow row in Rows)
            row.Height = RowTemplate.Height;
        Columns[0].Width = Math.Max(36, (int)(40 * scale));
        Columns[1].Width = Math.Max(43, (int)(44 * scale));
        Columns[3].Width = Math.Max(180, (int)(192 * scale));
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || !(Rows[e.RowIndex].Tag is AchievementItem))
        { base.OnCellPainting(e); return; }
        var item = (AchievementItem)Rows[e.RowIndex].Tag;
        Rectangle b = e.CellBounds;
        Graphics g = e.Graphics;
        bool current = (e.State & DataGridViewElementStates.Selected) != 0;
        bool marked = checkedItems.Contains(item);
        Color bg = marked ? UiTheme.Mix(UiTheme.Surface, UiTheme.Primary, 12) :
            hovered == e.RowIndex || (current && Focused) ? UiTheme.Mix(UiTheme.Surface, UiTheme.Text, 5) : UiTheme.Surface;
        using (var brush = new SolidBrush(bg)) g.FillRectangle(brush, b);
        using (var line = new Pen(UiTheme.Mix(UiTheme.Surface, UiTheme.Border, 70)))
            g.DrawLine(line, b.Left, b.Bottom - 1, b.Right, b.Bottom - 1);
        int d = Math.Max(16, Font.Height);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        if (e.ColumnIndex == 0)
        {
            Rectangle box = new Rectangle(b.Left + (b.Width - d) / 2, b.Top + (b.Height - d) / 2, d, d);
            if (item.Achieved) UiGlyph.Draw(g, Glyph.Check, box, UiTheme.Success);
            else
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var outline = UiTheme.RoundedRectangle(box, 4))
                using (var fill = new SolidBrush(marked ? UiTheme.Primary : UiTheme.SurfaceMuted))
                using (var pen = new Pen(marked ? UiTheme.Primary : UiTheme.MutedText, 1.25f))
                { g.FillPath(fill, outline); g.DrawPath(pen, outline); }
                if (marked) UiGlyph.Draw(g, Glyph.Check, Rectangle.Inflate(box, -1, -1), UiTheme.PrimaryText);
                g.SmoothingMode = old;
            }
        }
        else if (e.ColumnIndex == 1)
        {
            int size = Math.Min(b.Width - 7, b.Height - 16);
            var icon = new Rectangle(b.Left + (b.Width - size) / 2, b.Top + (b.Height - size) / 2, size, size);
            Image art = ArtworkProvider == null ? null : ArtworkProvider(item);
            if (art != null)
            {
                var state = g.Save();
                using (var shape = UiTheme.RoundedRectangle(icon, 6)) g.SetClip(shape, CombineMode.Intersect);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(art, icon);
                g.Restore(state);
            }
            else
            {
                using (var shape = UiTheme.RoundedRectangle(icon, 8))
                using (var fill = new SolidBrush(item.Achieved ? UiTheme.SuccessSurface : UiTheme.SurfaceMuted)) g.FillPath(fill, shape);
                int inset = Math.Max(3, size / 5);
                UiGlyph.Draw(g, Glyph.Trophy, Rectangle.Inflate(icon, -inset, -inset), item.Achieved ? UiTheme.Success : UiTheme.MutedText);
            }
        }
        else if (e.ColumnIndex == 2)
        {
            int line = Font.Height + 2;
            Rectangle title = new Rectangle(b.Left + 9, b.Top + b.Height / 2 - line - 1, Math.Max(1, b.Width - 18), line);
            Rectangle desc = new Rectangle(title.Left, b.Top + b.Height / 2, title.Width, line);
            TextRenderer.DrawText(g, item.Name ?? item.Id, titleFont ?? Font, title, UiTheme.Text, flags);
            TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(item.Description)
                ? (english ? "No description" : "Chưa có mô tả") : item.Description, Font, desc, UiTheme.MutedText, flags);
        }
        else if (e.ColumnIndex == 3)
        {
            int split = b.Left + b.Width * 45 / 100;
            int cy = b.Top + (b.Height - d) / 2;
            if (item.GlobalPercent >= 0)
            {
                UiGlyph.Draw(g, Glyph.People, new Rectangle(b.Left + 5, cy, d, d), UiTheme.MutedText);
                TextRenderer.DrawText(g, item.GlobalPercent.ToString("0.#") + "%", Font,
                    new Rectangle(b.Left + d + 11, b.Top, Math.Max(1, split - b.Left - d - 12), b.Height),
                    item.GlobalPercent <= 5 ? UiTheme.AccentInk : UiTheme.MutedText, flags);
            }
            Color status = item.Achieved ? UiTheme.Success : UiTheme.MutedText;
            UiGlyph.Draw(g, item.Achieved ? Glyph.Check : Glyph.Lock, new Rectangle(split + 5, cy, d, d), status);
            TextRenderer.DrawText(g, Status(item), Font, new Rectangle(split + d + 10, b.Top,
                Math.Max(1, b.Right - split - d - 14), b.Height), status, flags);
        }
        if (Focused && ShowFocusCues && current && CurrentCell != null && CurrentCell.ColumnIndex == e.ColumnIndex)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(b, -3, -4), UiTheme.AccentInk, bg);
        e.Handled = true;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && titleFont != null)
        {
            titleFont.Dispose();
            titleFont = null;
        }
        base.Dispose(disposing);
    }
}

internal sealed class ThemedScrollBar : Control
{
    private int minimum;
    private int maximum;
    private int largeChange = 1;
    private int value;
    private bool dragging;
    private int dragOffset;
    private bool hovered;

    public ThemedScrollBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ScrollBar;
        AccessibleName = "Achievement list scrollbar";
        TabStop = true;
    }

    public event EventHandler ValueChanged;

    public int Value
    {
        get { return value; }
        set { SetValue(value, true); }
    }

    public int LargeChange
    {
        get { return largeChange; }
        private set { largeChange = Math.Max(1, value); }
    }

    public void SetRange(int minimum, int maximum, int largeChange, int value)
    {
        this.minimum = Math.Max(0, minimum);
        this.maximum = Math.Max(this.minimum, maximum);
        LargeChange = largeChange;
        SetValue(value, false);
        Visible = this.maximum > this.minimum + LargeChange - 1;
        Invalidate();
    }

    public void RefreshTheme()
    {
        Invalidate();
    }

    private int EffectiveMaximum
    {
        get { return Math.Max(minimum, maximum - LargeChange + 1); }
    }

    private int TrackTop { get { return 4; } }
    private int TrackBottom { get { return Math.Max(TrackTop + 1, Height - 4); } }
    private int TrackHeight { get { return Math.Max(1, TrackBottom - TrackTop); } }

    private Rectangle ThumbBounds
    {
        get
        {
            int content = Math.Max(1, maximum - minimum + 1);
            int thumbHeight = Math.Max(28, (int)Math.Round(TrackHeight * (LargeChange / (double)content)));
            thumbHeight = Math.Min(TrackHeight, thumbHeight);
            int travel = Math.Max(0, TrackHeight - thumbHeight);
            int range = Math.Max(1, EffectiveMaximum - minimum);
            int offset = (int)Math.Round(travel * ((value - minimum) / (double)range));
            return new Rectangle((Width - 7) / 2, TrackTop + offset, 7, thumbHeight);
        }
    }

    private void SetValue(int next, bool notify)
    {
        int clamped = Math.Max(minimum, Math.Min(EffectiveMaximum, next));
        if (value == clamped)
        {
            Invalidate();
            return;
        }
        value = clamped;
        Invalidate();
        if (notify && ValueChanged != null)
            ValueChanged(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.Clear(Parent == null ? UiTheme.Surface : Parent.BackColor);
        Rectangle track = new Rectangle((Width - 5) / 2, TrackTop, 5, TrackHeight);
        using (SolidBrush brush = new SolidBrush(UiTheme.SurfaceMuted))
            e.Graphics.FillRectangle(brush, track);
        Rectangle thumb = ThumbBounds;
        Color thumbColor = dragging ? UiTheme.Primary : hovered ? UiTheme.Cyan : UiTheme.MutedText;
        using (GraphicsPath path = UiTheme.RoundedRectangle(thumb, 3))
        using (SolidBrush brush = new SolidBrush(thumbColor))
            e.Graphics.FillPath(brush, path);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        if (!dragging) Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Visible || !Enabled)
            return;
        Rectangle thumb = ThumbBounds;
        if (thumb.Contains(e.Location))
        {
            dragging = true;
            dragOffset = e.Y - thumb.Top;
            Capture = true;
            Invalidate();
            return;
        }
        SetValue(value + (e.Y < thumb.Top ? -LargeChange : LargeChange), true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging)
            return;
        int travel = Math.Max(1, TrackHeight - ThumbBounds.Height);
        int position = Math.Max(TrackTop, Math.Min(TrackBottom - ThumbBounds.Height, e.Y - dragOffset));
        int range = Math.Max(1, EffectiveMaximum - minimum);
        SetValue(minimum + (int)Math.Round((position - TrackTop) * (range / (double)travel)), true);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            dragging = false;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
        {
            SetValue(e.KeyCode == Keys.Home ? minimum : EffectiveMaximum, true);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Up)
        {
            SetValue(value - 1, true);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Down)
        {
            SetValue(value + 1, true);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.PageUp)
        {
            SetValue(value - LargeChange, true);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.PageDown)
        {
            SetValue(value + LargeChange, true);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        return key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End || key == Keys.PageUp || key == Keys.PageDown || base.IsInputKey(keyData);
    }
}
}
