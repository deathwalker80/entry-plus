using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EntryPlus.Core;

namespace EntryPlus.UI
{
    /// <summary>Rows of a Grid as placed (fields inside their Frame) with their share: 0 = as tall as the content.</summary>
    internal sealed class GridRows : List<(Control control, float share)>
    {
    }

    /// <summary>The two columns of page 2 (Android Auto, CarPlay): each gets half of the width.</summary>
    internal sealed class Columns
    {
        public Columns(Control left, Control right)
        {
            Left = left;
            Right = right;
        }

        public Control Left { get; }

        public Control Right { get; }
    }

    /// <summary>
    /// Fit to the screen, by computation and not by eye: every page says how high it must be at a given width
    /// (title, description wrapped at that width, its fields at their least room, buttons wrapped), the window adds
    /// header, state tiles and the least log. If the window has not that room, it is maximized; if a maximized window
    /// has not it either, text and sizes are reduced by the exact ratio and measured again, until everything fits
    /// (down to Theme.MinZoom). The window can then not be made smaller than what fits.
    /// </summary>
    public sealed partial class MainForm
    {
        /// <summary>Least rows of a version list and lines of an output field that a page must show.</summary>
        private const int MinListRows = 5;
        private const int MinOutputLines = 4;

        /// <summary>Least and starting height of the log at 100%.</summary>
        private const int LogMin = 90;
        private const int LogStart = 140;

        private int _pageAreaMin;

        /// <summary>
        /// Only for pictures of the window (tools/Shots): the room of a given screen, used instead of the real one;
        /// the window keeps the size it was given.
        /// </summary>
        internal static Size? FitClient { get; set; }

        private static int TextHeight(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
        }

        /// <summary>Least height of a control of a page at a given width.</summary>
        private static int MinHeight(Control c, int width)
        {
            if (c.Tag is GridRows rows)
            {
                int h = c.Padding.Vertical;
                foreach ((Control control, float share) in rows)
                {
                    int w = width - c.Padding.Horizontal - control.Margin.Horizontal;
                    h += control.Margin.Vertical + (share <= 0 ? control.GetPreferredSize(new Size(w, 0)).Height : FillMin(control, w));
                }
                return h;
            }
            if (c.Tag is Columns cols)
            {
                int w = width / 2;
                return Math.Max(MinHeight(cols.Left, w - cols.Left.Margin.Horizontal) + cols.Left.Margin.Vertical,
                    MinHeight(cols.Right, w - cols.Right.Margin.Horizontal) + cols.Right.Margin.Vertical);
            }
            return FillMin(c, width);
        }

        /// <summary>Least height of a row that takes a share of the free room.</summary>
        private static int FillMin(Control c, int width)
        {
            if (c.Tag is GridRows || c.Tag is Columns)
            {
                return MinHeight(c, width);
            }
            if (c is Frame f && f.Controls.Count > 0)
            {
                Control inner = f.Controls[0] is Panel clip && clip.Controls.Count > 0 ? clip.Controls[0] : f.Controls[0];
                if (inner is ListView lv)
                {
                    int row = lv.Font.Height + Theme.S(6);
                    return Theme.S(28) + row * MinListRows + f.Padding.Vertical;
                }
                if (inner is TextBox tb && tb.Multiline)
                {
                    return tb.Font.Height * MinOutputLines + Theme.S(8) + f.Padding.Vertical;
                }
                return f.GetPreferredSize(new Size(width, 0)).Height;
            }
            return 0;
        }

        /// <summary>Least width of the pages: page 2 holds two version lists side by side with all their columns.</summary>
        private int PageAreaMinWidth()
        {
            int list = Theme.S(120 + 96 + 132 + 86) + Theme.ScrollBarWidth + Theme.S(4);
            int cols = 2 * list + Theme.S(28);
            return cols + Theme.P(16, 14, 16, 14).Horizontal + _host.Padding.Horizontal;
        }

        /// <summary>Height of the page area (pages and their margins) that every page needs at the current width.</summary>
        private int PageAreaMinHeight()
        {
            int w = Math.Max(Theme.S(300), _host.ClientSize.Width > 0
                ? _host.ClientSize.Width - _host.Padding.Horizontal
                : ClientSize.Width - Theme.S(236) - _host.Padding.Horizontal);
            int need = 0;
            foreach (Panel page in _pages.Values)
            {
                if (page.Tag is Func<int, int> min)
                {
                    need = Math.Max(need, min(w));
                }
            }
            return need + _host.Padding.Vertical;
        }

        /// <summary>Height of everything above the pages: header, busy bar, state tiles.</summary>
        private int TopHeight()
        {
            return Theme.S(60) + Theme.S(3) + Theme.S(34) + Theme.Small.Height + Theme.Bold.Height * 2;
        }

        private void FitToScreen()
        {
            Rectangle work = Screen.FromControl(this).WorkingArea;
            for (int round = 0; round < 6; round++)
            {
                PerformLayout();
                int needH = TopHeight() + PageAreaMinHeight() + _split.SplitterWidth + Theme.S(LogMin);
                int needW = Theme.S(236) + PageAreaMinWidth();
                if (needH <= ClientSize.Height && needW <= ClientSize.Width)
                {
                    break;
                }
                if (WindowState != FormWindowState.Maximized && FitClient == null)
                {
                    // first the whole screen, then smaller text
                    int frameW = Width - ClientSize.Width;
                    int frameH = Height - ClientSize.Height;
                    if (needW + frameW <= work.Width && needH + frameH <= work.Height)
                    {
                        Size = new Size(Math.Max(Width, needW + frameW), Math.Max(Height, needH + frameH));
                        Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
                        continue;
                    }
                    WindowState = FormWindowState.Maximized;
                    continue;
                }
                float ratio = Math.Min((float)ClientSize.Height / needH, (float)ClientSize.Width / needW);
                float zoom = Theme.Zoom * ratio * 0.99f;
                if (Theme.Zoom <= Theme.MinZoom || zoom >= Theme.Zoom || _busy)
                {
                    break;
                }
                var logLines = new List<(string text, Color color)>(_log.Lines);
                Theme.SetZoom(zoom);
                Font = Theme.Body;
                BuildUi();
                _log.SetLines(logLines);
            }
            PerformLayout();
            _pageAreaMin = PageAreaMinHeight();
            int minH = TopHeight() + _pageAreaMin + _split.SplitterWidth + Theme.S(LogMin) + (Height - ClientSize.Height);
            int minW = Theme.S(236) + PageAreaMinWidth() + (Width - ClientSize.Width);
            if (FitClient == null)
            {
                MinimumSize = new Size(Math.Min(minW, work.Width), Math.Min(minH, work.Height));
            }
            PlaceSplit();
            Log.Write("Schermo: scala " + Math.Round(Theme.Dpi / 96f * 100) + "%, riduzione " + Math.Round(Theme.Zoom * 100)
                + "%, finestra " + ClientSize.Width + "x" + ClientSize.Height + ", necessario " + minW + "x" + minH + ".");
        }

        /// <summary>Divider between pages and log: the pages get what they need, the log the rest (LogMin-LogStart).</summary>
        private void PlaceSplit()
        {
            if (_split == null || _split.Height <= 0)
            {
                return;
            }
            int logMin = Theme.S(LogMin);
            int pageMin = Math.Max(Theme.S(200), _pageAreaMin);
            int free = _split.Height - _split.SplitterWidth;
            if (free < logMin + Theme.S(200))
            {
                return;
            }
            int log = Math.Max(logMin, Math.Min(Theme.S(LogStart), free - pageMin));
            try
            {
                _split.Panel1MinSize = Math.Min(pageMin, free - logMin);
                _split.Panel2MinSize = logMin;
                if (_split.SplitterDistance != free - log && _split.Panel2.Height < log)
                {
                    _split.SplitterDistance = free - log;
                }
                else if (_split.Panel1.Height < _split.Panel1MinSize)
                {
                    _split.SplitterDistance = Math.Min(free - logMin, _split.Panel1MinSize);
                }
            }
            catch (InvalidOperationException)
            {
                // sizes not valid yet (window being built)
            }
        }
    }
}
