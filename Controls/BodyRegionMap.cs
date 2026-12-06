using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>One protocol (or exam) the body figure lists under its region.</summary>
/// <param name="Region">The body region it belongs to, as <see cref="BodyRegionMap.Regions"/> names them.</param>
/// <param name="Title">The list's text, e.g. "Routine Chest".</param>
/// <param name="Detail">The short text at the right of the list row, e.g. "Adult" or "own values"; may be empty.</param>
/// <param name="StatusClass">The dot's colour: Success, Info, Warning or Neutral.</param>
/// <param name="Tag">What the pick command is run with (the protocol, say).</param>
public sealed record BodyMapItem(string Region, string Title, string Detail, string StatusClass, object? Tag);

/// <summary>
/// A human figure whose body regions can be clicked (the clinical-protocols decision, after the patient-model dialog of the
/// scanner consoles): head, neck, chest, the heart (Cardiac), abdomen, pelvis, the spine, the arms (Upper extremity) and the
/// legs (Lower extremity), with Vascular, Whole body and Phantom as round buttons beside it. Each region shows how many
/// items it holds (<see cref="Counts"/>); a region with none is dimmed and can't be picked. Clicking a region selects it
/// (<see cref="SelectedRegion"/>, two-way) and drops the list of its <see cref="Items"/> beside the pointer; picking one runs
/// <see cref="PickCommand"/> with its <see cref="BodyMapItem.Tag"/>. Keyboard: arrow keys move between regions, Enter or
/// Space opens the list, Escape clears the region. Used by the Protocols tab and, through <see cref="Canonical"/>, by the
/// Sim Rad exam selector (whose Legs region is Lower extremity here).
/// </summary>
public sealed class BodyRegionMap : Grid
{
    /// <summary>The regions in the order the keyboard visits them; the names match <c>ClinicalProtocolFields.BodyRegions</c>.</summary>
    public static readonly IReadOnlyList<string> Regions = new[]
    {
        "Head", "Neck", "Chest", "Cardiac", "Abdomen", "Pelvis", "Spine", "Upper extremity", "Lower extremity", "Vascular", "Whole body", "Phantom"
    };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Legs"] = "Lower extremity", ["Leg"] = "Lower extremity", ["Arms"] = "Upper extremity", ["Arm"] = "Upper extremity",
        ["Thorax"] = "Chest", ["Heart"] = "Cardiac", ["Brain"] = "Head", ["Extremity"] = "Lower extremity"
    };

    /// <summary>The figure's name for a region named elsewhere (Sim Rad's Legs is Lower extremity); null when it has none.</summary>
    public static string? Canonical(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var trimmed = name.Trim();
        var known = Regions.FirstOrDefault(r => string.Equals(r, trimmed, StringComparison.OrdinalIgnoreCase));
        return known ?? (Aliases.TryGetValue(trimmed, out var alias) ? alias : null);
    }

    public static readonly StyledProperty<IReadOnlyDictionary<string, int>?> CountsProperty =
        AvaloniaProperty.Register<BodyRegionMap, IReadOnlyDictionary<string, int>?>(nameof(Counts));

    public static readonly StyledProperty<IReadOnlyList<BodyMapItem>?> ItemsProperty =
        AvaloniaProperty.Register<BodyRegionMap, IReadOnlyList<BodyMapItem>?>(nameof(Items));

    public static readonly StyledProperty<string?> SelectedRegionProperty =
        AvaloniaProperty.Register<BodyRegionMap, string?>(nameof(SelectedRegion), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<ICommand?> PickCommandProperty =
        AvaloniaProperty.Register<BodyRegionMap, ICommand?>(nameof(PickCommand));

    /// <summary>How many items each region holds. Null counts the <see cref="Items"/>.</summary>
    public IReadOnlyDictionary<string, int>? Counts
    {
        get => GetValue(CountsProperty);
        set => SetValue(CountsProperty, value);
    }

    /// <summary>What the drop list offers, by region.</summary>
    public IReadOnlyList<BodyMapItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>The selected region; null for none (everything shown).</summary>
    public string? SelectedRegion
    {
        get => GetValue(SelectedRegionProperty);
        set => SetValue(SelectedRegionProperty, value);
    }

    /// <summary>Run with the <see cref="BodyMapItem.Tag"/> of the item picked from the drop list.</summary>
    public ICommand? PickCommand
    {
        get => GetValue(PickCommandProperty);
        set => SetValue(PickCommandProperty, value);
    }

    private readonly BodyFigure _figure;
    private readonly Popup _popup;
    private readonly StackPanel _list;
    private readonly TextBlock _listTitle;
    private readonly TextBlock _listCount;

    public BodyRegionMap()
    {
        _figure = new BodyFigure(this);
        Children.Add(_figure);

        _listTitle = new TextBlock { FontWeight = FontWeight.SemiBold };
        _listCount = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        _listCount.Classes.Add("Hint");
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(8, 4, 8, 6) };
        header.Children.Add(_listTitle);
        Grid.SetColumn(_listCount, 1);
        header.Children.Add(_listCount);
        _list = new StackPanel { Spacing = 1 };
        var body = new StackPanel();
        body.Children.Add(header);
        body.Children.Add(new ScrollViewer { Content = _list, MaxHeight = 320, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var card = new Border
        {
            Child = body, Padding = new Thickness(4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), MinWidth = 240,
            BoxShadow = BoxShadows.Parse("0 8 24 0 #66000000")
        };
        card.Bind(Border.BackgroundProperty, card.GetResourceObservable("CardBackgroundColor"));
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("AccentColor"));
        _popup = new Popup
        {
            Child = card, PlacementTarget = _figure, Placement = PlacementMode.Pointer, IsLightDismissEnabled = true
        };
        Children.Add(_popup);
        _popup.Closed += (_, _) => _figure.Focus();
    }

    static BodyRegionMap()
    {
        CountsProperty.Changed.AddClassHandler<BodyRegionMap>((m, _) => m._figure.InvalidateVisual());
        ItemsProperty.Changed.AddClassHandler<BodyRegionMap>((m, _) => m._figure.InvalidateVisual());
        SelectedRegionProperty.Changed.AddClassHandler<BodyRegionMap>((m, _) => m._figure.InvalidateVisual());
    }

    /// <summary>How many items <paramref name="region"/> holds.</summary>
    public int CountOf(string region)
    {
        if (Counts is { } counts) return counts.TryGetValue(region, out var n) ? n : 0;
        return Items?.Count(i => string.Equals(i.Region, region, StringComparison.OrdinalIgnoreCase)) ?? 0;
    }

    /// <summary>Selects <paramref name="region"/> and drops its list (a region with nothing in it is ignored).</summary>
    internal void Open(string region)
    {
        if (CountOf(region) == 0) return;
        SelectedRegion = region;
        var items = (Items ?? Array.Empty<BodyMapItem>())
            .Where(i => string.Equals(i.Region, region, StringComparison.OrdinalIgnoreCase)).ToList();
        _listTitle.Text = region;
        _listCount.Text = items.Count == 1 ? "1 protocol" : $"{items.Count} protocols";
        _list.Children.Clear();
        foreach (var item in items) _list.Children.Add(ItemButton(item));
        if (items.Count > 0) _popup.IsOpen = true;
    }

    private Button ItemButton(BodyMapItem item)
    {
        var dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        dot.Bind(Shape.FillProperty, dot.GetResourceObservable(item.StatusClass switch
        {
            "Pass" or "Success" => "SuccessForegroundColor",
            "Fail" => "ErrorForegroundColor",
            "Info" => "InfoForegroundColor",
            "Warning" => "WarningForegroundColor",
            _ => "MutedColor"
        }));
        var detail = new TextBlock { Text = item.Detail, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        detail.Classes.Add("Hint");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(dot);
        var title = new TextBlock { Text = item.Title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(title, 1);
        row.Children.Add(title);
        Grid.SetColumn(detail, 2);
        row.Children.Add(detail);
        var button = new Button
        {
            Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 5)
        };
        button.Classes.Add("Ghost");
        ToolTip.SetTip(button, item.Title);
        button.Click += (_, _) =>
        {
            _popup.IsOpen = false;
            if (PickCommand is { } command && command.CanExecute(item.Tag)) command.Execute(item.Tag);
        };
        return button;
    }

    // ------------------------------------------------------------------ the figure

    /// <summary>Draws the figure and turns clicks and keys into regions.</summary>
    private sealed class BodyFigure : QcCanvas
    {
        private const double W = 280, H = 470;

        /// <summary>The body is drawn this far right, leaving room for the round buttons at both sides.</summary>
        private const double BodyX = 20;

        /// <summary>The body's own width; its midline is at 120.</summary>
        private const double BodyW = 240;
        private static readonly Cursor Hand = new(StandardCursorType.Hand);

        // Left half outlines in a 240 × 470 box (midline x = 120); the right arm and leg are their mirror images.
        private const string HeadPath = "M120 10 C135 10 145 22 145 39 C145 52 140 61 133 66 L107 66 C100 61 95 52 95 39 C95 22 105 10 120 10 Z";
        private const string NeckPath = "M108 65 L132 65 L134 86 C126 90 114 90 106 86 Z";
        private const string ChestPath = "M106 86 C114 90 126 90 134 86 C148 90 160 93 168 98 C175 103 177 112 176 124 L172 170 C155 176 85 176 68 170 L64 124 C63 112 65 103 72 98 C80 93 92 90 106 86 Z";
        private const string AbdomenPath = "M68 170 C85 176 155 176 172 170 L168 224 C150 230 90 230 72 224 Z";
        private const string PelvisPath = "M72 224 C90 230 150 230 168 224 C172 236 174 250 172 262 C160 272 140 276 120 272 C100 276 80 272 68 262 C66 250 68 236 72 224 Z";
        private const string ArmPath = "M64 106 C55 108 50 116 49 128 L44 178 L36 232 L30 282 C28 292 30 302 36 306 C42 309 47 304 47 296 L50 286 L58 236 L66 182 L68 150 Z";
        private const string LegPath = "M68 262 C80 272 100 276 117 273 L114 330 L111 392 L109 438 C109 446 104 452 96 452 L86 452 C80 452 80 446 83 440 L84 392 L80 330 C74 306 69 284 68 262 Z";
        private const string HeartPath = "M136 128 C136 121 144 119 147 125 C150 119 158 121 158 128 C158 136 147 143 147 143 C147 143 136 136 136 128 Z";

        /// <summary>The body parts, drawn in this order (later on top).</summary>
        private static readonly (string Region, Geometry Shape)[] Parts =
        {
            ("Upper extremity", Geometry.Parse(ArmPath)), ("Upper extremity", Geometry.Parse(Mirror(ArmPath))),
            ("Lower extremity", Geometry.Parse(LegPath)), ("Lower extremity", Geometry.Parse(Mirror(LegPath))),
            ("Pelvis", Geometry.Parse(PelvisPath)), ("Abdomen", Geometry.Parse(AbdomenPath)), ("Chest", Geometry.Parse(ChestPath)),
            ("Neck", Geometry.Parse(NeckPath)), ("Head", Geometry.Parse(HeadPath))
        };

        private static readonly Geometry Heart = Geometry.Parse(HeartPath);
        private static readonly Rect SpineHit = new(115, 70, 10, 192);

        /// <summary>The round buttons beside the figure: region, label, centre.</summary>
        private static readonly (string Region, string Label, Point Centre)[] Orbs =
        {
            ("Phantom", "Phantom", new Point(28, 30)), ("Vascular", "Vascular", new Point(252, 30)), ("Whole body", "Whole body", new Point(252, 78))
        };

        /// <summary>Where each region's count is drawn.</summary>
        private static readonly Dictionary<string, Point> Badges = new()
        {
            ["Head"] = new(150, 22), ["Neck"] = new(140, 76), ["Chest"] = new(88, 128), ["Cardiac"] = new(164, 120), ["Abdomen"] = new(90, 200),
            ["Pelvis"] = new(150, 248), ["Spine"] = new(131, 178), ["Upper extremity"] = new(42, 205), ["Lower extremity"] = new(98, 370)
        };

        private const double OrbRadius = 14;

        private readonly BodyRegionMap _owner;
        private string? _hover;
        private string? _focused;

        public BodyFigure(BodyRegionMap owner)
        {
            _owner = owner;
            Focusable = true;
            ClipToBounds = false;
            AutomationProperties.SetName(this, "Body regions");
        }

        /// <summary>Mirrors an absolute path across the midline (x → 240 − x); every number pair is a point.</summary>
        internal static string Mirror(string path)
        {
            var sb = new StringBuilder();
            var isX = true;
            foreach (var token in path.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (sb.Length > 0) sb.Append(' ');
                var command = char.IsLetter(token[0]) ? token[0].ToString() : "";
                var number = command.Length > 0 ? token[1..] : token;
                sb.Append(command);
                if (number.Length == 0) continue;
                var v = double.Parse(number, CultureInfo.InvariantCulture);
                sb.Append((isX ? BodyW - v : v).ToString(CultureInfo.InvariantCulture));
                isX = !isX;
            }

            return sb.ToString();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var width = double.IsInfinity(availableSize.Width) ? 240 : availableSize.Width;
            var height = double.IsInfinity(availableSize.Height) ? width * H / W : availableSize.Height;
            return new Size(width, Math.Min(height, width * H / W));
        }

        /// <summary>The scale and offset that fit the 240 × 470 figure into the control, centred.</summary>
        private (double Scale, double X, double Y) Fit()
        {
            var scale = Math.Min(Bounds.Width / W, Bounds.Height / H);
            return (scale, (Bounds.Width - W * scale) / 2, (Bounds.Height - H * scale) / 2);
        }

        /// <summary>The region at a point of the control; null for none.</summary>
        internal string? RegionAt(Point at)
        {
            var (scale, ox, oy) = Fit();
            if (scale <= 0) return null;
            var p = new Point((at.X - ox) / scale, (at.Y - oy) / scale);
            foreach (var (region, _, centre) in Orbs)
                if (Math.Sqrt(Math.Pow(p.X - centre.X, 2) + Math.Pow(p.Y - centre.Y, 2)) <= OrbRadius + 2) return region;
            p = new Point(p.X - BodyX, p.Y);   // the body's own coordinates
            if (Heart.FillContains(p)) return "Cardiac";
            if (SpineHit.Contains(p)) return "Spine";
            for (var i = Parts.Length - 1; i >= 0; i--)
                if (Parts[i].Shape.FillContains(p)) return Parts[i].Region;
            return null;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var region = RegionAt(e.GetPosition(this));
            var live = region is not null && _owner.CountOf(region) > 0 ? region : null;
            Cursor = live is null ? Cursor.Default : Hand;
            ToolTip.SetTip(this, region is null ? null : $"{region}: {Plural(_owner.CountOf(region))}");
            if (_hover == live) return;
            _hover = live;
            InvalidateVisual();
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            _hover = null;
            InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (RegionAt(e.GetPosition(this)) is not { } region) return;
            _focused = region;
            _owner.Open(region);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var live = Regions.Where(r => _owner.CountOf(r) > 0).ToList();
            switch (e.Key)
            {
                case Key.Down or Key.Right when live.Count > 0:
                    _focused = live[(live.IndexOf(_focused ?? "") + 1) % live.Count];
                    break;
                case Key.Up or Key.Left when live.Count > 0:
                    var i = live.IndexOf(_focused ?? "");
                    _focused = live[i <= 0 ? live.Count - 1 : i - 1];
                    break;
                case Key.Enter or Key.Space when _focused is not null:
                    _owner.Open(_focused);
                    break;
                case Key.Escape:
                    _owner.SelectedRegion = null;
                    break;
                default:
                    return;
            }

            e.Handled = true;
            InvalidateVisual();
        }

        private static string Plural(int n) => n == 1 ? "1 protocol" : $"{n} protocols";

        private static Color ColorOf(IBrush brush) => brush is ISolidColorBrush s ? s.Color : Colors.Teal;

        private static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Round(255 * alpha), c.R, c.G, c.B);

        /// <summary>A soft side-to-side shade of <paramref name="c"/>, lighter at the midline.</summary>
        private static IBrush Shade(Color c, double edge, double middle) => new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(WithAlpha(c, edge), 0), new GradientStop(WithAlpha(c, middle), 0.5), new GradientStop(WithAlpha(c, edge), 1) }
        };

        public override void Render(DrawingContext context)
        {
            var (scale, ox, oy) = Fit();
            if (scale <= 0) return;
            var p = Palette;
            var accent = ColorOf(p.Accent);
            var skin = Shade(accent, 0.20, 0.34);
            var skinHover = Shade(accent, 0.34, 0.52);
            var skinEmpty = Shade(ColorOf(p.Muted), 0.10, 0.16);
            var selected = Shade(accent, 0.82, 1.0);
            var edge = new Pen(new SolidColorBrush(WithAlpha(accent, 0.55)), 1 / scale);
            var edgeEmpty = new Pen(new SolidColorBrush(WithAlpha(ColorOf(p.Muted), 0.35)), 1 / scale);
            var focusPen = new Pen(p.Focus, 2.5 / scale);
            var chosen = _owner.SelectedRegion;
            var focused = IsFocused ? _focused : null;

            IBrush Fill(string region) => string.Equals(region, chosen, StringComparison.OrdinalIgnoreCase) ? selected
                : _owner.CountOf(region) == 0 ? skinEmpty
                : region == _hover ? skinHover : skin;

            Pen Edge(string region) => region == focused ? focusPen : _owner.CountOf(region) == 0 ? edgeEmpty : edge;

            // Drawn in the body's own coordinates; the round buttons, placed in the whole figure's, are shifted back.
            using (context.PushTransform(Matrix.CreateTranslation(BodyX, 0) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(ox, oy)))
            {
                foreach (var (region, shape) in Parts) context.DrawGeometry(Fill(region), Edge(region), shape);

                // The spine: a dashed column down the back of the trunk.
                var spineOn = string.Equals(chosen, "Spine", StringComparison.OrdinalIgnoreCase);
                var spineColor = spineOn ? accent : WithAlpha(_owner.CountOf("Spine") == 0 ? ColorOf(p.Muted) : accent, "Spine" == _hover ? 0.9 : 0.6);
                context.DrawLine(new Pen(new SolidColorBrush(spineColor), 7, new DashStyle(new double[] { 0.9, 0.45 }, 0), PenLineCap.Round),
                    new Point(120, 72), new Point(120, 260));
                if (focused == "Spine") context.DrawRectangle(null, focusPen, SpineHit.Inflate(3), 4, 4);

                // The heart.
                var heartOn = string.Equals(chosen, "Cardiac", StringComparison.OrdinalIgnoreCase);
                var heartColor = ColorOf(p.Missed);
                context.DrawGeometry(heartOn ? selected : new SolidColorBrush(WithAlpha(heartColor, _owner.CountOf("Cardiac") == 0 ? 0.3 : "Cardiac" == _hover ? 1 : 0.8)),
                    focused == "Cardiac" ? focusPen : new Pen(new SolidColorBrush(WithAlpha(heartColor, 0.9)), 0.8 / scale), Heart);

                // The round buttons and their labels.
                foreach (var (region, label, at) in Orbs)
                {
                    var centre = new Point(at.X - BodyX, at.Y);
                    context.DrawEllipse(Fill(region), Edge(region), centre, OrbRadius, OrbRadius);
                    var text = Text(label, 10, _owner.CountOf(region) == 0 ? p.Muted : p.Lead);
                    context.DrawText(text, new Point(centre.X - text.Width / 2, centre.Y + OrbRadius + 2));
                    var n = _owner.CountOf(region);
                    if (n > 0)
                    {
                        var count = Text(n.ToString(CultureInfo.CurrentCulture), 10, p.Text, true);
                        context.DrawText(count, new Point(centre.X - count.Width / 2, centre.Y - count.Height / 2));
                    }
                }

                // Each body region's count.
                foreach (var (region, at) in Badges)
                {
                    var n = _owner.CountOf(region);
                    if (n == 0) continue;
                    var on = string.Equals(region, chosen, StringComparison.OrdinalIgnoreCase);
                    context.DrawEllipse(on ? p.Text : p.Accent, null, at, 8, 8);
                    var count = Text(n.ToString(CultureInfo.CurrentCulture), 10, p.Card, true);
                    context.DrawText(count, new Point(at.X - count.Width / 2, at.Y - count.Height / 2));
                }
            }
        }
    }
}
