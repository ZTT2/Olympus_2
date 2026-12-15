using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Q25: spell check in the boxes where prose is typed. Set <c>SpellCheckBehavior.IsEnabled</c> on a TextBox (a global style does it for
/// every multi-line box). A short moment after typing stops the text is checked on another thread (<see cref="SpellCheck"/>) and the
/// words it does not know get a red wavy line, drawn over the box, never in the text. Right-click on a marked word: up to five
/// suggestions, Add to dictionary, Ignore. Never in a password, read-only or single-line box (names, numbers, search). Off when
/// Settings › Writing aids has the switch off, or when this computer has no English dictionary.
/// </summary>
public static class SpellCheckBehavior
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(SpellCheckBehavior));

    public static bool GetIsEnabled(TextBox box) => box.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TextBox box, bool value) => box.SetValue(IsEnabledProperty, value);

    private sealed class State
    {
        public IReadOnlyList<Misspelling> Marks { get; set; } = [];
        public DispatcherTimer? Timer { get; set; }
        public Overlay? Overlay { get; set; }
        public AdornerLayer? Layer { get; set; }
        public int Version { get; set; }
        public int Checks { get; set; }
    }

    private static readonly ConditionalWeakTable<TextBox, State> States = new();

    /// <summary>The words marked in the box now (tests).</summary>
    internal static IReadOnlyList<Misspelling> MarksOf(TextBox box) => States.TryGetValue(box, out var s) ? s.Marks : [];

    /// <summary>How many times the box's text was checked (tests).</summary>
    internal static int ChecksOf(TextBox box) => States.TryGetValue(box, out var s) ? s.Checks : 0;

    static SpellCheckBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            box.TextChanged -= OnTextChanged;
            box.AttachedToVisualTree -= OnAttached;
            box.DetachedFromVisualTree -= OnDetached;
            box.RemoveHandler(Control.ContextRequestedEvent, OnContextRequested);
            box.RemoveHandler(ScrollViewer.ScrollChangedEvent, OnScrolled);
            if (e.NewValue is not true) { Release(box); return; }   // a style that lets go of the box does so before it detaches
            box.TextChanged += OnTextChanged;
            box.AttachedToVisualTree += OnAttached;
            box.DetachedFromVisualTree += OnDetached;
            box.AddHandler(Control.ContextRequestedEvent, OnContextRequested, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            box.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrolled);
            if (TopLevel.GetTopLevel(box) is not null) Start(box);
        });
    }

    private static bool Active(TextBox box) =>
        SpellCheck.IsOn && !box.IsReadOnly && box.PasswordChar == '\0' && box.AcceptsReturn && WritingAids.IsProse(box) && SpellCheck.Engine is not null;

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box) Start(box);
    }

    private static void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox box) Release(box);
    }

    /// <summary>The marks are drawn where the words are now, so they are drawn again when the text scrolls inside the box.</summary>
    private static void OnScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is TextBox box && States.TryGetValue(box, out var s) && s.Marks.Count > 0) s.Overlay?.InvalidateVisual();
    }

    private static void Release(TextBox box)
    {
        if (!States.TryGetValue(box, out var s)) return;
        s.Timer?.Stop();
        if (s.Overlay is { } o) s.Layer?.Children.Remove(o);
        s.Layer = null;
        s.Overlay = null;
    }

    private static void Start(TextBox box)
    {
        var s = States.GetOrCreateValue(box);
        if (s.Overlay is null && AdornerLayer.GetAdornerLayer(box) is { } layer)
        {
            s.Overlay = new Overlay(box, () => s.Marks) { IsHitTestVisible = false, ClipToBounds = true };
            AdornerLayer.SetAdornedElement(s.Overlay, box);
            layer.Children.Add(s.Overlay);
            s.Layer = layer;
        }
        Schedule(box, s, TimeSpan.FromMilliseconds(250));
    }

    private static void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox box) return;
        var s = States.GetOrCreateValue(box);
        if (s.Marks.Count > 0) { s.Marks = []; s.Overlay?.InvalidateVisual(); }   // old places are wrong now; draw again after the check
        Schedule(box, s, TimeSpan.FromMilliseconds(700));
    }

    private static void Schedule(TextBox box, State s, TimeSpan delay)
    {
        if (s.Timer is null)
        {
            // One handler for the life of the timer: one added per key press would run as many checks at each pause.
            var timer = new DispatcherTimer();
            timer.Tick += (_, _) => { timer.Stop(); Check(box, s); };
            s.Timer = timer;
        }
        s.Timer.Stop();
        s.Timer.Interval = delay;
        s.Timer.Start();
    }

    private static void Check(TextBox box, State s)
    {
        if (!Active(box)) { if (s.Marks.Count > 0) { s.Marks = []; s.Overlay?.InvalidateVisual(); } return; }
        var text = box.Text;
        var version = ++s.Version;
        s.Checks++;
        Task.Run(() => SpellCheck.Find(text)).ContinueWith(t =>
        {
            if (t.IsFaulted) return;
            Dispatcher.UIThread.Post(() =>
            {
                // The box may be read on the UI thread only, so the "is this still the text" check is here.
                if (version != s.Version || !string.Equals(box.Text, text, StringComparison.Ordinal)) return;
                s.Marks = t.Result;
                s.Overlay?.InvalidateVisual();
            });
        }, TaskScheduler.Default);
    }

    private sealed class Overlay(TextBox box, Func<IReadOnlyList<Misspelling>> marks) : Control
    {
        public override void Render(DrawingContext context)
        {
            var list = marks();
            if (list.Count == 0 || Presenter(box) is not { } presenter) return;
            var brush = box.TryFindResource("ErrorColor", box.ActualThemeVariant, out var found) && found is IBrush b ? b : Brushes.IndianRed;
            var pen = new Pen(brush, 1);
            foreach (var mark in list)
            {
                foreach (var rect in presenter.TextLayout.HitTestTextRange(mark.Start, mark.Length))
                {
                    var from = presenter.TranslatePoint(new Point(rect.Left, rect.Bottom), box);
                    var to = presenter.TranslatePoint(new Point(rect.Right, rect.Bottom), box);
                    if (from is null || to is null) continue;
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open())
                    {
                        var y = from.Value.Y - 1;
                        g.BeginFigure(new Point(from.Value.X, y), false);
                        var up = false;
                        for (var x = from.Value.X + 2; x < to.Value.X + 2; x += 2, up = !up)
                            g.LineTo(new Point(Math.Min(x, to.Value.X), up ? y : y - 2));
                        g.EndFigure(false);
                    }
                    context.DrawGeometry(null, pen, geometry);
                }
            }
        }
    }

    private static TextPresenter? Presenter(TextBox box) => box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();

    private static void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not TextBox box || !States.TryGetValue(box, out var s) || s.Marks.Count == 0 || !Active(box)) return;
        if (!e.TryGetPosition(box, out var point) || Presenter(box) is not { } presenter) return;
        var local = box.TranslatePoint(point, presenter) ?? point;
        var index = presenter.TextLayout.HitTestPoint(local).TextPosition;
        var mark = s.Marks.FirstOrDefault(m => index >= m.Start && index <= m.Start + m.Length);
        if (mark is null) return;

        var menu = new MenuFlyout();
        foreach (var suggestion in SpellCheck.Suggest(mark.Word))
        {
            var item = new MenuItem { Header = suggestion, FontWeight = FontWeight.SemiBold };
            item.Click += (_, _) => Replace(box, mark, suggestion);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No suggestions", IsEnabled = false });
        menu.Items.Add(new Separator());
        var add = new MenuItem { Header = "Add to dictionary" };
        add.Click += (_, _) => { SpellCheck.AddToDictionary(mark.Word); Schedule(box, s, TimeSpan.FromMilliseconds(50)); };
        var ignore = new MenuItem { Header = "Ignore" };
        ignore.Click += (_, _) => { SpellCheck.IgnoreForNow(mark.Word); Schedule(box, s, TimeSpan.FromMilliseconds(50)); };
        menu.Items.Add(add);
        menu.Items.Add(ignore);
        menu.ShowAt(box, true);
        e.Handled = true;
    }

    private static void Replace(TextBox box, Misspelling mark, string suggestion)
    {
        var text = box.Text ?? "";
        if (mark.Start + mark.Length > text.Length || text.Substring(mark.Start, mark.Length) != mark.Word) return;
        if (char.IsUpper(mark.Word[0]) && suggestion.Length > 0) suggestion = char.ToUpperInvariant(suggestion[0]) + suggestion[1..];
        box.SelectionStart = mark.Start;   // typed over the selection, so the box keeps its own undo history
        box.SelectionEnd = mark.Start + mark.Length;
        box.SelectedText = suggestion;
        box.CaretIndex = mark.Start + suggestion.Length;
    }
}
