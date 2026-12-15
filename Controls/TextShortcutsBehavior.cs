using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Q61: text shortcuts in the boxes where prose is typed. Set <c>TextShortcuts.IsEnabled</c> on a TextBox (a global style does it for
/// every multi-line box): ";nsf" then space, Tab or Enter becomes its text (<see cref="Services.TextShortcuts"/>), a small list shows the
/// matches while ";word" is typed, and Ctrl+Z straight after an expansion brings back what was typed. Never in a password box, a
/// read-only box or a single-line box (numbers, dates and search boxes). Off when Settings › Writing aids has the switch off.
/// </summary>
public static class TextShortcutsBehavior
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(TextShortcutsBehavior));

    public static bool GetIsEnabled(TextBox box) => box.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TextBox box, bool value) => box.SetValue(IsEnabledProperty, value);

    private sealed class State
    {
        public Popup? Popup { get; set; }
        public StackPanel? List { get; set; }
        public ShortcutExpansion? Last { get; set; }   // the expansion that Ctrl+Z may take back
        public string? Typed { get; set; }
        public int ExpandedEnd { get; set; }
    }

    private static readonly ConditionalWeakTable<TextBox, State> States = new();

    static TextShortcutsBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            box.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            box.RemoveHandler(InputElement.TextInputEvent, OnTextInput);
            box.LostFocus -= OnLostFocus;
            box.TextChanged -= OnTextChanged;
            if (e.NewValue is not true) return;
            box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            box.AddHandler(InputElement.TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
            box.LostFocus += OnLostFocus;
            box.TextChanged += OnTextChanged;
        });
    }

    private static bool Active(TextBox box) =>
        UiScaleService.Settings.Writing?.TextShortcuts != false && !box.IsReadOnly && box.PasswordChar == '\0' && box.AcceptsReturn && WritingAids.IsProse(box);

    /// <summary>The list follows the text, not the keys: a key arrives before its letter does, and dictated text has no key.</summary>
    private static void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box && Active(box)) box.Dispatcher.Post(() => ShowMatches(box), Avalonia.Threading.DispatcherPriority.Input);
    }

    private static void OnLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box && States.TryGetValue(box, out var s)) Close(s);
    }

    /// <summary>True while the list of matches is open (tests).</summary>
    internal static bool ListIsOpen(TextBox box) => States.TryGetValue(box, out var s) && s.Popup is { IsOpen: true };

    private static void Close(State s)
    {
        if (s.Popup is { IsOpen: true } p) p.IsOpen = false;
    }

    /// <summary>Replaces a stretch of the text by selecting it and typing over it, which the box records for its own Ctrl+Z.</summary>
    private static void Replace(TextBox box, int start, int length, string with)
    {
        box.SelectionStart = start;
        box.SelectionEnd = start + length;
        box.SelectedText = with;
    }

    private static void Expand(TextBox box, ShortcutExpansion x)
    {
        var text = box.Text ?? "";
        var s = States.GetOrCreateValue(box);
        s.Typed = text.Substring(x.Start, x.Length);
        s.Last = x;
        Replace(box, x.Start, x.Length, x.Text);
        s.ExpandedEnd = x.Start + x.Text.Length;
        box.CaretIndex = s.ExpandedEnd;
        Close(s);
    }

    private static void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (sender is not TextBox box || !Active(box)) return;
        if (e.Text == " " && TextShortcuts_TryExpand(box) is { } x) Expand(box, x);   // the space then goes in after the expanded text
    }

    private static ShortcutExpansion? TextShortcuts_TryExpand(TextBox box) => Services.TextShortcuts.TryExpand(box.Text, box.CaretIndex);

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || !Active(box)) return;
        var s = States.GetOrCreateValue(box);

        // Ctrl+Z straight after an expansion brings back the typed ";word".
        if (e.Key == Key.Z && e.KeyModifiers == KeyModifiers.Control && s.Last is { } last && s.Typed is { } typed)
        {
            var text = box.Text ?? "";
            if (box.CaretIndex >= s.ExpandedEnd && text.Length >= s.ExpandedEnd && text.Substring(last.Start, last.Text.Length) == last.Text)
            {
                Replace(box, last.Start, s.ExpandedEnd - last.Start, typed);
                box.CaretIndex = last.Start + typed.Length;
                s.Last = null;
                e.Handled = true;
                return;
            }
            s.Last = null;
        }

        if (e.Key is Key.Tab or Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            var x = TextShortcuts_TryExpand(box);
            if (x is null && e.Key == Key.Tab && Services.TextShortcuts.WordBefore(box.Text, box.CaretIndex) is { } part
                && Services.TextShortcuts.Matches(part.Word, 1).FirstOrDefault() is { Word: not null } first)
                x = new ShortcutExpansion(part.Start, box.CaretIndex - part.Start, first.Word, first.Text);   // Tab finishes the first match
            if (x is not null)
            {
                Expand(box, x);
                if (e.Key == Key.Tab) e.Handled = true;   // Enter goes on to add its line break
                return;
            }
        }

        if (e.Key == Key.Escape && s.Popup is { IsOpen: true }) { Close(s); e.Handled = true; return; }
        box.Dispatcher.Post(() => ShowMatches(box), Avalonia.Threading.DispatcherPriority.Input);
    }

    private static void ShowMatches(TextBox box)
    {
        var s = States.GetOrCreateValue(box);
        if (!box.IsKeyboardFocusWithin || Services.TextShortcuts.WordBefore(box.Text, box.CaretIndex) is not { } part)
        {
            Close(s);
            return;
        }

        var matches = Services.TextShortcuts.Matches(part.Word);
        if (matches.Count == 0) { Close(s); return; }
        if (s.Popup is null)
        {
            s.List = new StackPanel { Spacing = 2 };
            s.Popup = new Popup
            {
                PlacementTarget = box, Placement = PlacementMode.Bottom, IsLightDismissEnabled = false, Focusable = false,
                Child = new Border { Padding = new Thickness(8, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = s.List }
            };
            ((Border)s.Popup.Child).Bind(Border.BackgroundProperty, box.GetResourceObservable("CardBackgroundColor"));
            ((Border)s.Popup.Child).Bind(Border.BorderBrushProperty, box.GetResourceObservable("BorderColor"));
            ((ISetLogicalParent)s.Popup).SetParent(box);
        }

        s.List!.Children.Clear();
        foreach (var (word, text) in matches)
        {
            var preview = text.Length > 60 ? text[..60] + "…" : text;
            s.List.Children.Add(new TextBlock { Text = $";{word}   {preview}", FontSize = 12, MaxWidth = 420, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
        }
        s.List.Children.Add(new TextBlock { Text = "Tab to finish the first one", FontSize = 11, Opacity = 0.7 });
        s.Popup.IsOpen = true;
    }
}
