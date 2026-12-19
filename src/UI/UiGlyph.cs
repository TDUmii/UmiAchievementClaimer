using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UmiAchievementClaimer
{
    // Shared line icons. Coordinates are on a 24-unit grid, independent of font availability.
    internal enum Glyph
    {
        None, Search, Cross, Settings, Refresh, Star, StarOn, Folder, Library, Chart, Sort, Menu,
        Check, Shield, ArrowLeft, ArrowRight, Down, Up, List, Info, Copy, Lock, Trophy, Download, Grid, People, Log
    }

    internal static class UiGlyph
    {
        internal static void Draw(Graphics g, Glyph icon, Rectangle bounds, Color color)
        {
            if (icon == Glyph.None || bounds.Width < 1 || bounds.Height < 1) return;
            GraphicsState saved = g.Save();
            try
            {
                g.TranslateTransform(bounds.X, bounds.Y);
                g.ScaleTransform(bounds.Width / 24f, bounds.Height / 24f);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var fill = new SolidBrush(color))
                {
                    switch (icon)
                    {
                        case Glyph.Search:
                            g.DrawEllipse(p, 3, 3, 14, 14); g.DrawLine(p, 15, 15, 21, 21); break;
                        case Glyph.Cross:
                            g.DrawLine(p, 5, 5, 19, 19); g.DrawLine(p, 19, 5, 5, 19); break;
                        case Glyph.Refresh:
                            g.DrawArc(p, 3, 3, 18, 18, 28, 293); Poly(g, p, 20, 3, 20, 8, 15, 8); break;
                        case Glyph.Star:
                        case Glyph.StarOn:
                            var star = Points(12, 2, 15, 8.5f, 22, 9.4f, 17, 14.4f, 18.2f, 21.5f,
                                12, 18, 5.8f, 21.5f, 7, 14.4f, 2, 9.4f, 9, 8.5f);
                            if (icon == Glyph.StarOn) g.FillPolygon(fill, star);
                            g.DrawPolygon(p, star); break;
                        case Glyph.Folder:
                            g.DrawPolygon(p, Points(2, 6, 2, 4, 9, 4, 11, 7, 21, 7, 21, 19, 2, 19));
                            g.DrawLine(p, 3, 10, 20, 10); break;
                        case Glyph.Library:
                            g.DrawRectangle(p, 3, 4, 4, 16); g.DrawLine(p, 10, 4, 10, 20);
                            g.DrawPolygon(p, Points(13, 5, 17, 4, 21, 19, 17, 20)); break;
                        case Glyph.Grid:
                            for (int i = 0; i < 4; i++) g.DrawRectangle(p, 3 + (i % 2) * 11, 3 + (i / 2) * 11, 7, 7);
                            break;
                        case Glyph.List:
                            for (int i = 0; i < 3; i++) { g.DrawLine(p, 3, 5 + i * 7, 5, 5 + i * 7); g.DrawLine(p, 9, 5 + i * 7, 21, 5 + i * 7); }
                            break;
                        case Glyph.Chart:
                            g.DrawLine(p, 3, 21, 21, 21); p.Width = 3;
                            g.DrawLine(p, 6, 15, 6, 17); g.DrawLine(p, 12, 5, 12, 17); g.DrawLine(p, 18, 10, 18, 17); break;
                        case Glyph.Sort:
                            Poly(g, p, 3, 8, 7, 4, 11, 8); g.DrawLine(p, 7, 5, 7, 20);
                            Poly(g, p, 13, 16, 17, 20, 21, 16); g.DrawLine(p, 17, 4, 17, 19); break;
                        case Glyph.Menu:
                            for (int i = 0; i < 3; i++) g.FillEllipse(fill, 3.5f + i * 7, 10.5f, 3, 3);
                            break;
                        case Glyph.Check:
                            p.Width = 2.5f; Poly(g, p, 4, 12, 9, 17, 20, 6); break;
                        case Glyph.Shield:
                            g.DrawPolygon(p, Points(12, 2, 21, 6, 20, 15, 17, 19, 12, 22, 7, 19, 4, 15, 3, 6));
                            Poly(g, p, 8, 12, 11, 15, 16, 9); break;
                        case Glyph.ArrowLeft:
                            Poly(g, p, 11, 4, 3, 12, 11, 20); g.DrawLine(p, 4, 12, 21, 12); break;
                        case Glyph.ArrowRight:
                            Poly(g, p, 13, 4, 21, 12, 13, 20); g.DrawLine(p, 3, 12, 20, 12); break;
                        case Glyph.Down: Poly(g, p, 5, 9, 12, 16, 19, 9); break;
                        case Glyph.Up: Poly(g, p, 5, 15, 12, 8, 19, 15); break;
                        case Glyph.Info:
                            g.DrawEllipse(p, 2.5f, 2.5f, 19, 19); g.DrawLine(p, 12, 11, 12, 17); g.FillEllipse(fill, 10.7f, 6.1f, 2.6f, 2.6f); break;
                        case Glyph.Copy:
                            g.DrawRectangle(p, 8, 8, 12, 13); Poly(g, p, 5, 16, 3, 16, 3, 3, 15, 3, 15, 5); break;
                        case Glyph.Lock:
                            g.DrawRectangle(p, 5, 10, 14, 11); g.DrawArc(p, 8, 3, 8, 10, 180, 180);
                            g.DrawLine(p, 8, 8, 8, 10); g.DrawLine(p, 16, 8, 16, 10); g.DrawLine(p, 12, 14, 12, 17); break;
                        case Glyph.Trophy:
                            g.DrawArc(p, 6, 3, 12, 13, 0, 180); Poly(g, p, 6, 9.5f, 6, 3, 18, 3, 18, 9.5f);
                            Poly(g, p, 6, 5, 2, 5, 2, 8, 4, 11, 6, 11); Poly(g, p, 18, 5, 22, 5, 22, 8, 20, 11, 18, 11);
                            g.DrawLine(p, 12, 16, 12, 20); g.DrawLine(p, 8, 21, 16, 21); break;
                        case Glyph.Download:
                            g.DrawLine(p, 12, 3, 12, 15); Poly(g, p, 6, 10, 12, 16, 18, 10); Poly(g, p, 3, 16, 3, 21, 21, 21, 21, 16); break;
                        case Glyph.People:
                            g.DrawEllipse(p, 5, 3, 8, 8); g.DrawArc(p, 2, 14, 14, 11, 180, 180);
                            g.DrawArc(p, 13, 3, 7, 8, 285, 150); g.DrawArc(p, 10, 14, 12, 11, 290, 70); break;
                        case Glyph.Log:
                            Poly(g, p, 3, 6, 9, 12, 3, 18); g.DrawLine(p, 12, 18, 21, 18); break;
                        case Glyph.Settings:
                            PointF[] cog = new PointF[32];
                            for (int i = 0; i < cog.Length; i++)
                            {
                                double a = (i - 1.5) * Math.PI / 16;
                                float r = i % 4 == 0 || i % 4 == 3 ? 8.1f : 10.4f;
                                cog[i] = new PointF(12 + r * (float)Math.Cos(a), 12 + r * (float)Math.Sin(a));
                            }
                            g.DrawPolygon(p, cog); g.DrawEllipse(p, 8.5f, 8.5f, 7, 7); break;
                    }
                }
            }
            finally { g.Restore(saved); }
        }

        private static PointF[] Points(params float[] xy)
        {
            PointF[] result = new PointF[xy.Length / 2];
            for (int i = 0; i < result.Length; i++) result[i] = new PointF(xy[2 * i], xy[2 * i + 1]);
            return result;
        }
        private static void Poly(Graphics g, Pen pen, params float[] xy) { g.DrawLines(pen, Points(xy)); }
    }

    internal sealed class SearchField : Panel
    {
        internal readonly TextBox Input = new TextBox();
        private readonly UmiButton clear = new UmiButton { IconKind = Glyph.Cross, TabStop = false };
        private readonly Label hint = new Label { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        internal SearchField()
        {
            DoubleBuffered = true;
            Input.BorderStyle = BorderStyle.None;
            Input.Font = UiTheme.Font(10f);
            hint.Font = Input.Font;
            hint.Cursor = Cursors.IBeam;
            hint.MouseDown += delegate { Input.Focus(); };
            MouseDown += delegate { Input.Focus(); };
            Input.Enter += delegate { UpdateHint(); };
            Input.Leave += delegate { UpdateHint(); };
            Input.TextChanged += delegate { UpdateHint(); };
            Input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Escape && Input.TextLength > 0) { Input.Clear(); e.SuppressKeyPress = true; }
            };
            clear.Click += delegate { Input.Clear(); Input.Focus(); };
            Controls.AddRange(new Control[] { hint, Input, clear });
            RefreshTheme();
            UpdateHint();
        }
        internal void SetCue(string cue, string clearText)
        {
            hint.Text = Input.AccessibleName = cue;
            clear.AccessibleName = clearText;
        }
        internal void RefreshTheme()
        {
            BackColor = UiTheme.SurfaceMuted;
            Input.ForeColor = UiTheme.Text;
            hint.BackColor = Input.BackColor = BackColor;
            hint.ForeColor = UiTheme.MutedText;
            UiTheme.StyleButton(clear, UmiButtonStyle.Ghost);
            clear.BackColor = BackColor;
            clear.ForeColor = UiTheme.MutedText;
            Invalidate();
        }
        private void UpdateHint()
        {
            hint.Visible = Input.TextLength == 0 && !Input.Focused;
            PerformLayout();
            clear.Visible = Input.TextLength != 0;
            Invalidate();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Input == null || clear == null || hint == null) return;
            int d = Math.Max(14, Input.Font.Height);
            int inset = d * 2;
            var content = new Rectangle(inset, Math.Max(0, (Height - Input.PreferredHeight) / 2),
                Math.Max(1, Width - inset - (clear.Visible ? d * 2 : 6)), Input.PreferredHeight);
            hint.Bounds = content;
            Input.Bounds = Input.TextLength == 0 && !Input.Focused ? new Rectangle(inset - 1, content.Top, 1, content.Height) : content;
            clear.Bounds = new Rectangle(Width - d * 2 + 1, 3, d * 2 - 4, Math.Max(1, Height - 6));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 8 || Height < 8) return;
            var g = e.Graphics;
            g.Clear(Parent == null ? UiTheme.Canvas : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = UiTheme.RoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), 8))
            using (var brush = new SolidBrush(BackColor))
            using (var pen = new Pen(Input.Focused ? UiTheme.Primary : UiTheme.Border, Input.Focused ? 1.6f : 1f))
            { g.FillPath(brush, path); g.DrawPath(pen, path); }
            int d = Math.Max(14, Input.Font.Height);
            UiGlyph.Draw(g, Glyph.Search, new Rectangle((d + 3) / 2, (Height - d) / 2, d, d), UiTheme.MutedText);
        }
    }
}
