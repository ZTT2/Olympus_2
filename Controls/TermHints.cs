using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Q60: physics term hints on read-only text. Set <c>TermHints.IsEnabled</c> on a TextBlock: the FIRST occurrence of each known term
/// (<see cref="PhysicsTerms"/>) gets a quiet dotted line; pointing at it, or focusing the text and pressing Down or F1, shows a card with
/// the meaning and, when the CBT has a matching section, "Open in CBT". The text is not changed. Off when Settings › Writing aids has
/// Physics term hints off.
/// </summary>
public static class TermHints
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, bool>("IsEnabled", typeof(TermHints));

    public static bool GetIsEnabled(TextBlock t) => t.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TextBlock t, bool value) => t.SetValue(IsEnabledProperty, value);

    /// <summary>
    /// Terms already marked in a longer text made of many TextBlocks (a guide): set the same set on each block and a term is marked only in the
    /// first block that shows it. Blocks that set none mark their own first occurrence.
    /// </summary>
    public static readonly AttachedProperty<HashSet<string>?> ScopeProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, HashSet<string>?>("Scope", typeof(TermHints));

    public static HashSet<string>? GetScope(TextBlock t) => t.GetValue(ScopeProperty);
    public static void SetScope(TextBlock t, HashSet<string>? value) => t.SetValue(ScopeProperty, value);

    /// <summary>The text as the layout sees it: the Text, or the inlines joined (a picture or control inside is one character).</summary>
    internal static string? TextOf(TextBlock t)
    {
        if (t.Text is not null || t.Inlines is not { Count: > 0 } inlines) return t.Text;
        var builder = new System.Text.StringBuilder();
        void Add(Avalonia.Controls.Documents.InlineCollection items)
        {
            foreach (var inline in items)
                switch (inline)
                {
                    case Avalonia.Controls.Documents.Run run: builder.Append(run.Text); break;
                    case Avalonia.Controls.Documents.LineBreak: builder.Append('\n'); break;
                    case Avalonia.Controls.Documents.Span span when span.Inlines is { } inner: Add(inner); break;
                    default: builder.Append('\uFFFC'); break;
                }
        }
        Add(inlines);
        return builder.ToString();
    }

    private sealed class State
    {
        public IReadOnlyList<TermHit> Hits { get; set; } = [];
        public string? For { get; set; }
        public Popup? Popup { get; set; }
        public DispatcherTimer? Timer { get; set; }
        public TermHit? Shown { get; set; }
        public Underline? Underline { get; set; }
        public AdornerLayer? Layer { get; set; }
    }

    private static readonly ConditionalWeakTable<TextBlock, State> States = new();

    static TermHints()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBlock>((t, e) =>
        {
            t.PointerMoved -= OnMoved;
            t.PointerExited -= OnExited;
            t.KeyDown -= OnKeyDown;
            t.AttachedToVisualTree -= OnAttached;
            t.DetachedFromVisualTree -= OnDetached;
            t.LostFocus -= OnLostFocus;
            if (e.NewValue is not true) { OnDetached(t, null); return; }
            t.Focusable = true;
            t.PointerMoved += OnMoved;
            t.PointerExited += OnExited;
            t.KeyDown += OnKeyDown;
            t.AttachedToVisualTree += OnAttached;
            t.DetachedFromVisualTree += OnDetached;
            t.LostFocus += OnLostFocus;
            if (TopLevel.GetTopLevel(t) is not null) Attach(t);
        });
    }

    private static bool Enabled => UiScaleService.Settings.Writing?.TermHints != false;

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBlock t) Attach(t);
    }

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs? e)
    {
        if (sender is not TextBlock t || !States.TryGetValue(t, out var s)) return;
        s.Timer?.Stop();
        Close(s);
        if (s.Underline is { } u) s.Layer?.Children.Remove(u);
        s.Layer = null;
        s.Underline = null;
    }

    private static void Attach(TextBlock t)
    {
        var s = States.GetOrCreateValue(t);
        if (s.Underline is null && AdornerLayer.GetAdornerLayer(t) is { } layer)
        {
            s.Underline = new Underline(t, () => Hits(t, s)) { IsHitTestVisible = false };
            AdornerLayer.SetAdornedElement(s.Underline, t);
            layer.Children.Add(s.Underline);
            s.Layer = layer;
            t.PropertyChanged -= OnTextBlockChanged;
            t.PropertyChanged += OnTextBlockChanged;
        }
    }

    private static void OnTextBlockChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (sender is TextBlock t && (args.Property == TextBlock.TextProperty || args.Property == TextBlock.ForegroundProperty)
            && States.TryGetValue(t, out var s)) s.Underline?.InvalidateVisual();
    }

    private static IReadOnlyList<TermHit> Hits(TextBlock t, State s)
    {
        if (!Enabled) return [];
        var text = TextOf(t);
        if (!string.Equals(s.For, text, StringComparison.Ordinal))
        {
            var found = PhysicsTerms.Find(text);
            if (GetScope(t) is { } scope) found = found.Where(h => scope.Add(h.Term.Term)).ToList();
            s.Hits = found;
            s.For = text;
        }
        return s.Hits;
    }

    private sealed class Underline(TextBlock target, Func<IReadOnlyList<TermHit>> hits) : Control
    {
        public override void Render(DrawingContext context)
        {
            var list = hits();
            if (list.Count == 0) return;
            var pen = new Pen(target.Foreground ?? Brushes.Gray, 1, new DashStyle([1, 2], 0));
            foreach (var hit in list)
                foreach (var rect in target.TextLayout.HitTestTextRange(hit.Start, hit.Length))
                    context.DrawLine(pen, new Point(rect.Left, rect.Bottom - 1), new Point(rect.Right, rect.Bottom - 1));
        }
    }

    private static TermHit? HitAt(TextBlock t, State s, Point point)
    {
        foreach (var hit in Hits(t, s))
            foreach (var rect in t.TextLayout.HitTestTextRange(hit.Start, hit.Length))
                if (rect.Inflate(1).Contains(point)) return hit;
        return null;
    }

    private static void OnMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not TextBlock t) return;
        var s = States.GetOrCreateValue(t);
        var hit = HitAt(t, s, e.GetPosition(t));
        t.Cursor = hit is null ? null : new Cursor(StandardCursorType.Help);
        if (hit is null) { ScheduleClose(t, s); return; }
        s.Timer?.Stop();
        if (!ReferenceEquals(s.Shown, hit) && !(s.Shown is { } shown && shown.Term == hit.Term)) Show(t, s, hit);
    }

    private static void OnExited(object? sender, PointerEventArgs e)
    {
        if (sender is TextBlock t) ScheduleClose(t, States.GetOrCreateValue(t));
    }

    private static void OnLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is TextBlock t && States.TryGetValue(t, out var s) && s.Popup?.Child?.IsPointerOver != true) Close(s);
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBlock t) return;
        var s = States.GetOrCreateValue(t);
        var hits = Hits(t, s);
        if (hits.Count == 0) return;
        if (e.Key == Key.Escape) { Close(s); e.Handled = true; return; }
        if (e.Key is Key.Down or Key.F1)
        {
            var index = s.Shown is null ? 0 : (hits.ToList().FindIndex(h => h.Term == s.Shown.Term) + 1) % hits.Count;
            Show(t, s, hits[index]);
            e.Handled = true;
        }
    }

    private static void ScheduleClose(TextBlock t, State s)
    {
        if (s.Popup is not { IsOpen: true }) return;
        if (s.Timer is null)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (t.IsPointerOver || s.Popup?.Child?.IsPointerOver == true) return;
                Close(s);
            };
            s.Timer = timer;
        }
        s.Timer.Stop();
        s.Timer.Start();
    }

    private static void Close(State s)
    {
        if (s.Popup is { IsOpen: true } p) p.IsOpen = false;
        s.Shown = null;
    }

    private static void Show(TextBlock t, State s, TermHit hit)
    {
        s.Shown = hit;
        var card = new StackPanel { Spacing = 6, MaxWidth = 360 };
        card.Children.Add(new TextBlock { Text = hit.Term.Term, FontWeight = FontWeight.SemiBold });
        card.Children.Add(new TextBlock { Text = hit.Term.Meaning, TextWrapping = TextWrapping.Wrap });
        if (PhysicsTerms.CbtSectionFor(hit.Term) is { } section)
        {
            var open = new Button { Content = "Open in CBT", HorizontalAlignment = HorizontalAlignment.Left };
            open.Classes.Add("Outline");
            open.Click += (_, _) =>
            {
                Close(s);
                CbtNavigator.Open(section.Library, section.Id);
            };
            card.Children.Add(open);
        }

        var border = new Border { Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = card };
        border.Bind(Border.BackgroundProperty, t.GetResourceObservable("CardBackgroundColor"));
        border.Bind(Border.BorderBrushProperty, t.GetResourceObservable("BorderColor"));
        border.PointerExited += (_, _) => ScheduleClose(t, s);
        var rect = t.TextLayout.HitTestTextRange(hit.Start, hit.Length).FirstOrDefault();
        s.Popup ??= new Popup { PlacementTarget = t, Placement = PlacementMode.AnchorAndGravity, IsLightDismissEnabled = false, Focusable = false };
        s.Popup.PlacementRect = new Rect(rect.Left, rect.Top, rect.Width, rect.Height);
        s.Popup.PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.BottomLeft;
        s.Popup.PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
        s.Popup.Child = border;
        if (s.Popup.Parent is null) ((ISetLogicalParent)s.Popup).SetParent(t);
        s.Popup.IsOpen = true;
        AutomationProperties.SetHelpText(t, $"{hit.Term.Term}: {hit.Term.Meaning}");
    }
}
