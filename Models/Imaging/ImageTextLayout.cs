using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// The single pure layout of image text, shared by the screen and the PNG export. It takes the content, the pane
/// size and a text measurer, and returns positioned blocks that never overlap and degrade in a fixed order in narrow panes.
/// Each fact of a corner is its own line: the top corners stack downward from the top edge, the bottom corners upward
/// from the bottom edge, and the right corners are right-aligned.
/// </summary>
public static class ImageTextLayout
{
    /// <summary>
    /// The size of the plain text at unit 1, in pixels. The screen passes a unit of (theme caption size / this) so that the
    /// text follows the theme; an export passes its scale.
    /// </summary>
    public const double ReferenceTextSize = 12;

    private const double Inset = 8;
    private const double Gap = 12;
    private const double PadX = 6;
    private const double PadY = 4;
    private const double TextSize = ReferenceTextSize;
    private const double TitleSize = 13;
    private const double LabelGap = 8;
    private const double LabelInset = 4;
    private const double MinTitleWidth = 96;
    private const double CompactWidth = 320;
    private const double TinyWidth = 200;
    private const double TinyHeight = 140;
    private const double ScaleMaxFraction = 0.25;
    private const double ScaleMinLength = 40;
    private const double TickHeight = 6;
    private const double TechniqueFraction = 0.45;
    private const double ColumnGap = 6;
    private const double LetterGap = 4;
    private const double ColourBarWidth = 12;
    private const double ColourBarHeightFraction = 0.5;
    private const string Ellipsis = "…";

    private static readonly double[] ScaleSteps = { 1, 2, 5, 10, 20, 50, 100, 200, 500 };

    /// <summary>
    /// Lays out all the text of one pane. <paramref name="unit"/> is 1 on screen and the export scale in exports.
    /// </summary>
    public static ImageTextPlan Arrange(ImageTextContent content, IReadOnlyList<LabelRequest> labels,
        double width, double height, double pixelsPerImagePixel, double unit, MeasureText measure)
    {
        if (content is null || !content.ShowText || !(width > 0) || !(height > 0))
            return ImageTextPlan.Empty;
        if (!(unit > 0)) unit = 1;
        return new Pass(content, width, height, pixelsPerImagePixel, unit, measure).Run(labels);
    }

    /// <summary>
    /// The scale bar length in millimetres: the largest of 1, 2, 5, 10, 20, 50, 100, 200, 500 whose bar is at most a
    /// quarter of the pane width, or null when that bar would be shorter than 40 units.
    /// </summary>
    public static double? ScaleBarLengthMm(double paneWidth, double pixelsPerMm, double unit)
    {
        if (!(paneWidth > 0) || !(pixelsPerMm > 0) || !(unit > 0)) return null;
        double maxBar = ScaleMaxFraction * paneWidth;
        double best = 0;
        foreach (double s in ScaleSteps)
        {
            if (s * pixelsPerMm <= maxBar) best = s;
            else break;
        }
        if (best <= 0 || best * pixelsPerMm < ScaleMinLength * unit) return null;
        return best;
    }

    private readonly record struct Line(string Text, double Size, bool Semibold, double Width, double Height);

    private readonly record struct Corners(TextBlockPlan? TL, TextBlockPlan? TR, TextBlockPlan? BL, TextBlockPlan? BR);

    private sealed class State
    {
        public double? TitleMax;
        public double? SecondMax;
        public int TechCap = int.MaxValue;
        public int TechActual;
        public bool ShowPreset = true;
        public bool ShowDate = true;
        public bool ShowScale;
        public bool Tiny;
    }

    private sealed class LabelRow
    {
        public string Cap = string.Empty;
        public string Val = string.Empty;
        public bool IsName;
        public double CapW;
        public double ValW;
        public double H;
    }

    private sealed class Pass
    {
        private readonly ImageTextContent _c;
        private readonly double _w, _h, _ppip, _u;
        private readonly MeasureText _m;
        private readonly double _inset, _gap, _padX, _padY, _s12, _s13;
        private readonly State _st = new();
        private ScaleBarPlan? _bar;
        private TextBlockPlan? _barLabel;
        private TextRect _scaleRect;
        private ColourBarPlan? _colourBar;

        public Pass(ImageTextContent content, double width, double height, double ppip, double unit, MeasureText measure)
        {
            _c = content; _w = width; _h = height; _ppip = ppip; _u = unit;
            var cache = new Dictionary<(string, double, bool), (double, double)>();
            _m = (t, s, b) =>
            {
                var key = (t, s, b);
                if (!cache.TryGetValue(key, out var r))
                {
                    r = measure(t, s, b);
                    cache[key] = r;
                }
                return r;
            };
            _inset = Inset * unit; _gap = Gap * unit; _padX = PadX * unit; _padY = PadY * unit;
            _s12 = TextSize * unit; _s13 = TitleSize * unit;
        }

        public ImageTextPlan Run(IReadOnlyList<LabelRequest> labels)
        {
            _st.Tiny = _w / _u < TinyWidth || _h / _u < TinyHeight;
            BuildScale();
            _st.ShowScale = _bar != null;

            var corners = LayoutCorners();
            // Each step is for the row that conflicts; every step shrinks something, so the loop ends.
            // The guard allows one step per technique line (about fifteen) besides the fixed steps.
            for (int guard = 0; guard < 64; guard++)
            {
                bool vertical = VerticalConflict(corners);
                bool bottomRow = vertical || BottomConflict(corners);
                // A stack that reaches the left or right orientation letter would hide it: shorten that side first.
                bool bottom = bottomRow || LetterConflict(corners, bottomSide: true);
                bool top = vertical || TopConflict(corners) || LetterConflict(corners, bottomSide: false);
                if (!bottom && !top) break;
                bool changed = bottom && ApplyBottom(corners, allowScale: bottomRow);
                if (!changed && top) changed = ApplyTop(corners);
                if (!changed) break;
                corners = LayoutCorners();
            }

            var obstacles = new List<TextRect>(8);
            AddBox(obstacles, corners.TL); AddBox(obstacles, corners.TR);
            AddBox(obstacles, corners.BL); AddBox(obstacles, corners.BR);

            _colourBar = BuildColourBar(corners);
            if (_colourBar != null) obstacles.Add(BarArea(_colourBar));

            var letters = BuildLetters(corners);
            foreach (var l in letters) obstacles.Add(l.Box);

            ScaleBarPlan? bar = null;
            TextBlockPlan? barLabel = null;
            if (_st.ShowScale)
            {
                bar = _bar; barLabel = _barLabel;
                // The bar and its ticks, not only its label, are an obstacle for measurement labels.
                obstacles.Add(_scaleRect);
            }

            var labelPlans = new List<TextBlockPlan?>();
            var leaders = new List<LeaderPlan>();
            if (labels != null)
                foreach (var req in labels)
                    // A tiny pane has no room for measurement labels: the shapes stay, the values are in the side panel.
                    labelPlans.Add(_st.Tiny ? null : BuildLabel(req, obstacles, leaders));

            return new ImageTextPlan
            {
                TopLeft = corners.TL, TopRight = corners.TR, BottomLeft = corners.BL, BottomRight = corners.BR,
                Letters = letters, ScaleBar = bar, ScaleBarLabel = barLabel, ColourBar = _colourBar,
                Labels = labelPlans, Leaders = leaders,
            };
        }

        private static void AddBox(List<TextRect> list, TextBlockPlan? b)
        {
            if (b != null) list.Add(b.Box);
        }

        // ---- corner blocks ----

        private Line MakeLine(string text, double size, bool semi)
        {
            var (tw, th) = _m(text, size, semi);
            return new Line(text, size, semi, tw, th);
        }

        private string Trim(string text, double size, bool semi, double maxW)
        {
            int lo = 0, hi = text.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (_m(text.Substring(0, mid) + Ellipsis, size, semi).Item1 <= maxW) lo = mid;
                else hi = mid - 1;
            }
            return text.Substring(0, Math.Max(lo, 0)) + Ellipsis;
        }

        private Corners LayoutCorners()
        {
            return new Corners(BuildTopLeft(), BuildTopRight(), BuildBottomLeft(), BuildBottomRight());
        }

        private TextBlockPlan? BuildTopLeft()
        {
            var lines = new List<Line>(2);
            if (!string.IsNullOrEmpty(_c.Title))
            {
                string t = _c.Title;
                if (_st.TitleMax is double tm && _m(t, _s13, true).Item1 > tm)
                    t = Trim(t, _s13, true, tm);
                lines.Add(MakeLine(t, _s13, true));
            }
            if (!_st.Tiny)
            {
                foreach (var text in SecondLines())
                {
                    string line = text;
                    if (_st.SecondMax is double sm && _m(line, _s12, false).Item1 > sm)
                        line = Trim(line, _s12, false, sm);
                    lines.Add(MakeLine(line, _s12, false));
                }
            }
            return BuildCorner(lines, false, false, 0);
        }

        /// <summary>The lines under the title, one fact each: the study date, then each marker.</summary>
        private List<string> SecondLines()
        {
            var parts = new List<string>(4);
            if (_st.ShowDate && !string.IsNullOrEmpty(_c.StudyDate)) parts.Add(_c.StudyDate);
            if (_c.Markers != null)
                foreach (var mk in _c.Markers)
                    if (!string.IsNullOrEmpty(mk)) parts.Add(mk);
            return parts;
        }

        private TextBlockPlan? BuildTopRight()
        {
            var lines = new List<Line>(2);
            if (!string.IsNullOrEmpty(_c.SliceCounter)) lines.Add(MakeLine(_c.SliceCounter, _s12, false));
            if (!_st.Tiny && !string.IsNullOrEmpty(_c.Position)) lines.Add(MakeLine(_c.Position, _s12, false));
            double minW = string.IsNullOrEmpty(_c.WidestSliceCounter) ? 0 : _m(_c.WidestSliceCounter, _s12, false).Item1;
            return BuildCorner(lines, true, false, minW);
        }

        private TextBlockPlan? BuildBottomLeft()
        {
            _st.TechActual = 0;
            if (_st.Tiny || _st.TechCap <= 0 || _c.Technique == null) return null;
            double maxW = TechniqueFraction * _w;
            // Beside the scale bar the block stops short of it, so the technique wraps instead of colliding.
            if (_st.ShowScale)
                maxW = Math.Min(maxW, _scaleRect.X - _gap - _inset - 2 * _padX);
            if (!(maxW > 0)) return null;
            // One technique value per line, in order, the last at the bottom edge. A value that does not fit even alone is
            // left out; the later ones are still tried. A short pane drops values from the end (TechCap).
            var lines = new List<Line>(_c.Technique.Count);
            foreach (var item in _c.Technique)
            {
                if (string.IsNullOrEmpty(item)) continue;
                if (_m(item, _s12, false).Item1 > maxW) continue;
                if (lines.Count >= _st.TechCap) break;
                lines.Add(MakeLine(item, _s12, false));
            }
            _st.TechActual = lines.Count;
            if (lines.Count == 0) return null;
            return BuildCorner(lines, false, true, 0);
        }

        private TextBlockPlan? BuildBottomRight()
        {
            if (_st.Tiny) return null;
            var lines = new List<Line>(3);
            if (!string.IsNullOrEmpty(_c.Window)) lines.Add(MakeLine(_c.Window, _s12, false));
            if (_st.ShowPreset && !string.IsNullOrEmpty(_c.PresetName)) lines.Add(MakeLine(_c.PresetName, _s12, false));
            if (_c.Zoom != null) lines.Add(MakeLine(_c.Zoom, _s12, false));
            return BuildCorner(lines, true, true, 0);
        }

        private TextBlockPlan? BuildCorner(List<Line> lines, bool right, bool bottom, double minTextWidth)
        {
            if (lines.Count == 0) return null;
            double limit = _w - 2 * _inset - 2 * _padX;
            double maxW = minTextWidth, sumH = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                if (l.Width > limit)
                {
                    l = MakeLine(Trim(l.Text, l.Size, l.Semibold, limit), l.Size, l.Semibold);
                    lines[i] = l;
                }
                maxW = Math.Max(maxW, l.Width);
                sumH += l.Height;
            }
            double bw = maxW + 2 * _padX, bh = sumH + 2 * _padY;
            double x = right ? _w - _inset - bw : _inset;
            double y = bottom ? _h - _inset - bh : _inset;
            var runs = new List<TextRun>(lines.Count);
            double cy = y + _padY;
            foreach (var l in lines)
            {
                double rx = right ? x + bw - _padX - l.Width : x + _padX;
                runs.Add(new TextRun(l.Text, rx, cy, l.Size, l.Semibold));
                cy += l.Height;
            }
            return new TextBlockPlan(new TextRect(x, y, bw, bh), runs);
        }

        // ---- narrow-pane steps ----

        private bool TopConflict(Corners c) =>
            c.TL != null && c.TR != null && c.TL.Box.Right + _gap > c.TR.Box.X;

        private bool BottomConflict(Corners c)
        {
            if (c.BL != null && c.BR != null && c.BL.Box.Right + _gap > c.BR.Box.X) return true;
            if (_st.ShowScale)
            {
                if (c.BL != null && _scaleRect.Intersects(c.BL.Box)) return true;
                if (c.BR != null && _scaleRect.Intersects(c.BR.Box)) return true;
            }
            return false;
        }

        private static bool VerticalConflict(Corners c) =>
            Overlaps(c.TL, c.BL) || Overlaps(c.TL, c.BR) || Overlaps(c.TR, c.BL) || Overlaps(c.TR, c.BR);

        private static bool Overlaps(TextBlockPlan? a, TextBlockPlan? b) =>
            a != null && b != null && a.Box.Intersects(b.Box);

        /// <summary>
        /// True when a left or right orientation letter, in the middle of its edge, would sit on a corner block of that
        /// side (<paramref name="bottomSide"/>: the bottom corners, otherwise the top ones). The colour bar does not count.
        /// </summary>
        private bool LetterConflict(Corners c, bool bottomSide)
        {
            if (_c.Letters is not { } letters) return false;
            var left = bottomSide ? c.BL : c.TL;
            var right = bottomSide ? c.BR : c.TR;
            return EdgeLetterHits(letters.Left, false, left) || EdgeLetterHits(letters.Right, true, right);
        }

        private bool EdgeLetterHits(string? letter, bool rightEdge, TextBlockPlan? corner)
        {
            if (string.IsNullOrEmpty(letter) || corner == null) return false;
            var (tw, th) = _m(letter, _s12, true);
            double bw = tw + 2 * _padX, bh = th + 2 * _padY;
            var box = new TextRect(rightEdge ? _w - _inset - bw : _inset, (_h - bh) / 2, bw, bh);
            return box.Intersects(corner.Box);
        }

        /// <summary>
        /// The bottom-row steps: technique lines from the end one at a time down to none, then the preset name, then (only
        /// when <paramref name="allowScale"/>, a real collision in the bottom row) the scale bar.
        /// </summary>
        private bool ApplyBottom(Corners c, bool allowScale)
        {
            if (_st.TechActual > 0 && _st.TechCap > 0)
            {
                _st.TechCap = _st.TechActual - 1;
                return true;
            }
            if (_st.ShowPreset && !string.IsNullOrEmpty(_c.PresetName))
            {
                _st.ShowPreset = false;
                return true;
            }
            if (allowScale && _st.ShowScale)
            {
                _st.ShowScale = false;
                return true;
            }
            return false;
        }

        /// <summary>The top-row steps: trim the title, drop the study date, and last trim the lines under the title.</summary>
        private bool ApplyTop(Corners c)
        {
            if (c.TL == null || c.TR == null) return false;
            double avail = c.TR.Box.X - _gap - _inset - 2 * _padX;
            if (!string.IsNullOrEmpty(_c.Title))
            {
                // Down to the minimum title width while there is room for it; below it only when the
                // slice counter leaves less, so the two never run into each other.
                double newMax = avail >= MinTitleWidth * _u ? avail : Math.Max(24 * _u, avail);
                bool already = _st.TitleMax is double cur && cur <= newMax;
                if (!already && _m(_c.Title, _s13, true).Item1 > newMax)
                {
                    _st.TitleMax = newMax;
                    return true;
                }
            }
            if (_st.ShowDate && !string.IsNullOrEmpty(_c.StudyDate))
            {
                _st.ShowDate = false;
                return true;
            }
            if (!_st.Tiny)
            {
                double widest = 0;
                foreach (var second in SecondLines()) widest = Math.Max(widest, _m(second, _s12, false).Item1);
                double newMax = Math.Max(24 * _u, avail);
                bool already = _st.SecondMax is double cur && cur <= newMax;
                if (widest > 0 && !already && widest > newMax)
                {
                    _st.SecondMax = newMax;
                    return true;
                }
            }
            return false;
        }

        // ---- scale bar and letters ----

        private void BuildScale()
        {
            if (_st.Tiny || _c.MmPerPixel is not double mpp || !(mpp > 0) || !(_ppip > 0)) return;
            double ppm = _ppip / mpp;
            if (ScaleBarLengthMm(_w, ppm, _u) is not double mm) return;
            double len = mm * ppm;
            double x1 = (_w - len) / 2, y = _h - Inset * _u, tick = TickHeight * _u;
            string text = mm.ToString("0", CultureInfo.InvariantCulture) + " mm";
            var (tw, th) = _m(text, _s12, false);
            double bw = tw + 2 * _padX, bh = th + 2 * _padY;
            var box = new TextRect((_w - bw) / 2, y - tick - 2 * _u - bh, bw, bh);
            _bar = new ScaleBarPlan(x1, x1 + len, y, tick, mm);
            _barLabel = new TextBlockPlan(box, new[] { new TextRun(text, box.X + _padX, box.Y + _padY, _s12) });
            double left = Math.Min(x1, box.X), right = Math.Max(x1 + len, box.Right);
            _scaleRect = new TextRect(left, box.Y, right - left, y + tick - box.Y);
        }

        /// <summary>
        /// The colour bar: a strip on the right edge, half the pane height and centred, with the window's top and bottom
        /// values just above and below it. It is left out in a tiny pane or where it would cover a corner block or the scale bar.
        /// </summary>
        private ColourBarPlan? BuildColourBar(Corners c)
        {
            if (_st.Tiny || _c.ColourBarLut is not { } lut ||
                string.Equals(lut.Name, ColourLuts.Grey.Name, StringComparison.Ordinal)) return null;
            double sw = ColourBarWidth * _u, sh = _h * ColourBarHeightFraction;
            var strip = new TextRect(_w - _inset - sw, (_h - sh) / 2, sw, sh);
            double gap = 2 * _u;
            TextBlockPlan Label(string text, bool top)
            {
                var (tw, th) = _m(text, _s12, false);
                double bw = tw + 2 * _padX, bh = th + 2 * _padY;
                double x = strip.Right - bw, y = top ? strip.Y - gap - bh : strip.Bottom + gap;
                return new TextBlockPlan(new TextRect(x, y, bw, bh), new[] { new TextRun(text, x + _padX, y + _padY, _s12) });
            }
            var plan = new ColourBarPlan(strip, lut, Label(_c.ColourBarTop, true), Label(_c.ColourBarBottom, false));
            var area = BarArea(plan);
            if (area.X < 0 || area.Y < _inset || area.Bottom > _h - _inset) return null;
            if (Overlaps(area, c.TL) || Overlaps(area, c.TR) || Overlaps(area, c.BL) || Overlaps(area, c.BR)) return null;
            if (_st.ShowScale && _scaleRect.Intersects(area)) return null;
            return plan;
        }

        /// <summary>The rectangle covering the strip and both labels.</summary>
        private static TextRect BarArea(ColourBarPlan p)
        {
            double left = Math.Min(p.Strip.X, Math.Min(p.TopLabel.Box.X, p.BottomLabel.Box.X));
            double top = p.TopLabel.Box.Y, bottom = p.BottomLabel.Box.Bottom;
            return new TextRect(left, top, p.Strip.Right - left, bottom - top);
        }

        private TextBlockPlan? LetterBlock(string? s, int edge, Corners c)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var (tw, th) = _m(s, _s12, true);
            double bw = tw + 2 * _padX, bh = th + 2 * _padY;
            double x, y;
            switch (edge)
            {
                case 0: x = _inset; y = (_h - bh) / 2; break;
                case 1:
                    // Beside the colour bar the right letter sits to the left of it.
                    x = _colourBar != null ? _colourBar.Strip.X - LetterGap * _u - bw : _w - _inset - bw;
                    y = (_h - bh) / 2;
                    break;
                case 2: x = (_w - bw) / 2; y = _inset; break;
                default:
                    x = (_w - bw) / 2;
                    y = _st.ShowScale && _barLabel != null
                        ? _barLabel.Box.Y - LetterGap * _u - bh
                        : _h - _inset - bh;
                    break;
            }
            var box = new TextRect(x, y, bw, bh);
            if (Overlaps(box, c.TL) || Overlaps(box, c.TR) || Overlaps(box, c.BL) || Overlaps(box, c.BR)) return null;
            return new TextBlockPlan(box, new[] { new TextRun(s, x + _padX, y + _padY, _s12, true) });
        }

        private static bool Overlaps(TextRect r, TextBlockPlan? b) => b != null && r.Intersects(b.Box);

        private IReadOnlyList<TextBlockPlan> BuildLetters(Corners c)
        {
            var l = _c.Letters;
            if (l == null) return Array.Empty<TextBlockPlan>();
            var result = new List<TextBlockPlan>(4);
            string?[] all = { l.Left, l.Right, l.Top, l.Bottom };
            for (int i = 0; i < 4; i++)
            {
                var b = LetterBlock(all[i], i, c);
                if (b != null) result.Add(b);
            }
            return result;
        }

        // ---- labels ----

        private bool Fits(TextRect r, List<TextRect> obstacles)
        {
            double li = LabelInset * _u;
            if (r.X < li || r.Y < li || r.Right > _w - li || r.Bottom > _h - li) return false;
            return !HitsAny(r, obstacles);
        }

        private static bool HitsAny(TextRect r, List<TextRect> obstacles)
        {
            foreach (var o in obstacles)
                if (r.Intersects(o)) return true;
            return false;
        }

        private TextBlockPlan? BuildLabel(LabelRequest req, List<TextRect> obstacles, List<LeaderPlan> leaders)
        {
            if (req is null || !req.ShapeBounds.Intersects(new TextRect(0, 0, _w, _h))) return null;

            bool compact = _w / _u < CompactWidth;
            var rows = new List<LabelRow>(4);
            if (req.Name != null) rows.Add(new LabelRow { Val = req.Name, IsName = true });
            if (req.Lines != null)
                foreach (var ln in req.Lines)
                {
                    if (ln is null) continue;
                    rows.Add(new LabelRow { Cap = ln.Caption ?? string.Empty, Val = ln.Value ?? string.Empty });
                    if (compact) break;
                }
            if (rows.Count == 0) return null;

            double li = LabelInset * _u, colGap = ColumnGap * _u;
            double limit = _w - 2 * li - 2 * _padX;
            MeasureRows(rows);
            if (Widest(rows, colGap) > limit)
            {
                double capW = CapColumn(rows);
                if (capW > 0 && capW + colGap > limit / 2)
                {
                    double capLimit = Math.Max(0, limit / 2 - colGap);
                    foreach (var r in rows)
                        if (r.Cap.Length > 0 && r.CapW > capLimit) r.Cap = Trim(r.Cap, _s12, false, capLimit);
                    MeasureRows(rows);
                    capW = CapColumn(rows);
                }
                foreach (var r in rows)
                {
                    double avail = r.Cap.Length > 0 ? limit - capW - colGap : limit;
                    if (r.ValW > avail) r.Val = Trim(r.Val, _s12, r.IsName, Math.Max(0, avail));
                }
                MeasureRows(rows);
            }

            double colW = CapColumn(rows);
            double bw = Widest(rows, colGap) + 2 * _padX;
            double bh = 2 * _padY;
            foreach (var r in rows) bh += r.H;

            var b = req.ShapeBounds;
            double gap = LabelGap * _u;
            var places = new (double X, double Y)[]
            {
                (b.Right + gap, b.Y),
                (b.X, b.Bottom + gap),
                (b.X, b.Y - gap - bh),
                (b.X - gap - bw, b.Y),
            };

            TextRect box = default;
            bool placed = false, moved = false;
            for (int i = 0; i < places.Length && !placed; i++)
            {
                var r = new TextRect(places[i].X, places[i].Y, bw, bh);
                // A label at any place but the first (right of the shape) gets a leader line back to its shape.
                if (Fits(r, obstacles)) { box = r; placed = true; moved = i > 0; }
            }
            if (!placed)
            {
                moved = true;
                var first = ClampInside(places[0].X, places[0].Y, bw, bh);
                box = first;
                // Push the moved label clear of whatever it still covers; keep the plain moved place if that fails.
                var p = first;
                for (int n = 0; n < 8; n++)
                {
                    TextRect? hit = null;
                    foreach (var o in obstacles)
                        if (p.Intersects(o)) { hit = o; break; }
                    if (hit is not TextRect ho) { box = p; break; }
                    p = ClampInside(p.X, ho.Bottom + li, bw, bh);
                }
            }

            var accent = req.Selected ? TextAccent.Selection : TextAccent.Measurement;
            var runs = new List<TextRun>(rows.Count * 2);
            double cy = box.Y + _padY, x0 = box.X + _padX;
            foreach (var r in rows)
            {
                if (r.Cap.Length > 0)
                {
                    runs.Add(new TextRun(r.Cap, x0, cy, _s12, false, true));
                    runs.Add(new TextRun(r.Val, x0 + colW + colGap, cy, _s12));
                }
                else
                {
                    runs.Add(new TextRun(r.Val, x0, cy, _s12, r.IsName));
                }
                cy += r.H;
            }

            if (moved) leaders.Add(Leader(box, b, accent));
            obstacles.Add(box);
            return new TextBlockPlan(box, runs, accent);
        }

        private TextRect ClampInside(double x, double y, double bw, double bh)
        {
            double li = LabelInset * _u;
            x = Math.Max(li, Math.Min(x, _w - li - bw));
            y = Math.Max(li, Math.Min(y, _h - li - bh));
            return new TextRect(x, y, bw, bh);
        }

        private void MeasureRows(List<LabelRow> rows)
        {
            foreach (var r in rows)
            {
                var (vw, vh) = _m(r.Val, _s12, r.IsName);
                r.ValW = vw;
                r.H = vh;
                if (r.Cap.Length > 0)
                {
                    var (cw, ch) = _m(r.Cap, _s12, false);
                    r.CapW = cw;
                    r.H = Math.Max(vh, ch);
                }
                else r.CapW = 0;
            }
        }

        private static double CapColumn(List<LabelRow> rows)
        {
            double w = 0;
            foreach (var r in rows)
                if (r.Cap.Length > 0) w = Math.Max(w, r.CapW);
            return w;
        }

        private static double Widest(List<LabelRow> rows, double colGap)
        {
            double capW = CapColumn(rows), w = 0;
            foreach (var r in rows)
                w = Math.Max(w, r.Cap.Length > 0 ? capW + colGap + r.ValW : r.ValW);
            return w;
        }

        private static LeaderPlan Leader(TextRect label, TextRect shape, TextAccent accent)
        {
            Nearest(label.X, label.Right, shape.X, shape.Right, out double lx, out double sx);
            Nearest(label.Y, label.Bottom, shape.Y, shape.Bottom, out double ly, out double sy);
            return new LeaderPlan(lx, ly, sx, sy, accent);
        }

        private static void Nearest(double aLo, double aHi, double bLo, double bHi, out double a, out double b)
        {
            if (aHi < bLo) { a = aHi; b = bLo; }
            else if (bHi < aLo) { a = aLo; b = bHi; }
            else { a = b = (Math.Max(aLo, bLo) + Math.Min(aHi, bHi)) / 2; }
        }
    }
}
