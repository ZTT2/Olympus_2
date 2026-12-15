using System;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// The reading entry (Q1, Q7) for a reading text box: when the box loses focus (Enter moves on, Tab, a click elsewhere, or Ctrl+S),
/// <see cref="ReadingEntry"/> reads what was typed. A sum (<c>=12.4*1.013</c>) or a value with a unit (<c>850 mR</c>) becomes a
/// plain number in the field's unit, with the explanation shown at once and kept in the box's tooltip (together with what was
/// typed) until the text is edited again. A value that looks like the wrong unit asks, in a small flyout, and changes
/// nothing unless the user says yes; a unit that cannot be converted says so. The box's data context supplies the unit and the
/// last value (<see cref="IReadingEntrySource"/>). The text bound to the view model is always an ordinary number, so signed
/// records, hashes, sync and reports do not change. It is switched on for the reading box classes by a style in
/// <c>Styles/Controls.axaml</c>, so every such box has it and no view needs to opt in.
/// </summary>
public static class ReadingEntryBox
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, TextBox, bool>("Enabled");

    public static bool GetEnabled(TextBox box) => box.GetValue(EnabledProperty);
    public static void SetEnabled(TextBox box, bool value) => box.SetValue(EnabledProperty, value);

    /// <summary>How long the explanation stays open after a conversion.</summary>
    public static TimeSpan TipTime { get; set; } = TimeSpan.FromSeconds(4);

    private sealed class Note
    {
        public string Typed = "";
        public string Explanation = "";
        public string Shown = "";
        public object? OriginalTip;
        public string? AskedAbout;
        public bool Active;
    }

    private static readonly ConditionalWeakTable<TextBox, Note> Notes = new();
    private static bool _changing;

    static ReadingEntryBox()
    {
        EnabledProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            if (e.NewValue is true)
            {
                box.LostFocus += OnLostFocus;
                box.TextChanged += OnTextChanged;
            }
            else
            {
                box.LostFocus -= OnLostFocus;
                box.TextChanged -= OnTextChanged;
            }
        });
    }

    private static void OnLostFocus(object? sender, Avalonia.Input.FocusChangedEventArgs e)
    {
        if (sender is TextBox box) Commit(box);
    }

    private static void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_changing || sender is not TextBox box || !Notes.TryGetValue(box, out var note)) return;
        if (note.AskedAbout != (box.Text ?? "")) note.AskedAbout = null;
        if (!note.Active) return;
        if (note.Shown == (box.Text ?? "")) return;
        // The user edited the converted text: the note about it no longer applies.
        ClearNote(box, note);
    }

    private static void ClearNote(TextBox box, Note note)
    {
        ToolTip.SetTip(box, note.OriginalTip);
        note.Active = false;
    }

    /// <summary>Takes the text still being typed in the focused reading box, as leaving it would (Ctrl+S calls this before it saves).</summary>
    public static void CommitPending(Control owner)
    {
        if (TopLevel.GetTopLevel(owner)?.FocusManager?.GetFocusedElement() is TextBox box && GetEnabled(box) && owner.IsVisualAncestorOf(box))
            Commit(box);
    }

    /// <summary>Reads the box now: converts, or asks, or explains. Does nothing for a read-only box or a plain number.</summary>
    public static void Commit(TextBox box)
    {
        if (box.IsReadOnly || !box.IsEffectivelyEnabled) return;
        var source = box.DataContext as IReadingEntrySource;
        var typed = box.Text ?? "";
        if (Notes.TryGetValue(box, out var existing) && existing.Active && existing.Shown == typed) return;   // already converted: leaving again changes nothing
        var result = ReadingEntry.Read(typed, source?.EntryUnit, source?.EntryPrevious);
        switch (result.Kind)
        {
            case ReadingEntryKind.Replaced:
                Replace(box, result);
                break;
            case ReadingEntryKind.Refused:
                Ask(box, typed.Trim(), result.Problem ?? "That cannot be read.", null);
                break;
            default:
                if (result.Suspicion is { } suspicion) AskWrongUnit(box, typed.Trim(), suspicion, source?.EntryPrevious);
                break;
        }
    }

    private static Note NoteFor(TextBox box) => Notes.GetValue(box, b => new Note { OriginalTip = ToolTip.GetTip(b) });

    private static void Replace(TextBox box, ReadingEntryResult result)
    {
        var note = NoteFor(box);
        if (!note.Active) note.OriginalTip = ToolTip.GetTip(box);
        note.Typed = result.Typed;
        note.Explanation = result.Explanation ?? "";
        note.Shown = result.Text ?? "";
        note.Active = true;
        note.AskedAbout = null;
        _changing = true;
        try { box.Text = result.Text; }
        finally { _changing = false; }
        ToolTip.SetTip(box, $"{note.Explanation}\nTyped: {note.Typed}");
        ShowTip(box);
        if (result.Suspicion is { } suspicion) AskWrongUnit(box, result.Text ?? "", suspicion, (box.DataContext as IReadingEntrySource)?.EntryPrevious);
    }

    private static void ShowTip(TextBox box)
    {
        ToolTip.SetIsOpen(box, true);
        var timer = new DispatcherTimer { Interval = TipTime };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ToolTip.SetIsOpen(box, false);
        };
        timer.Start();
    }

    private static void AskWrongUnit(TextBox box, string text, WrongUnitSuspicion suspicion, double? previous)
    {
        var previousText = previous is { } p ? ReadingEntry.FormatSuggested(p) : null;
        Ask(box, text, suspicion.Message(previousText), ReadingEntry.FormatSuggested(suspicion.Suggested));
    }

    // Ask once per typed text, not again each time the box is left.
    private static void Ask(TextBox box, string text, string message, string? suggested)
    {
        var note = NoteFor(box);
        if (note.AskedAbout == text) return;
        note.AskedAbout = text;
        Say(box, message, suggested);
    }

    /// <summary>A small flyout under the box: the message, and when there is a suggested value a button to use it.</summary>
    private static void Say(TextBox box, string message, string? suggested)
    {
        var panel = new StackPanel { Spacing = 8, MaxWidth = 360 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft, ShowMode = FlyoutShowMode.Transient };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (suggested is not null)
        {
            var use = new Button { Content = $"Use {suggested}" };
            use.Click += (_, _) =>
            {
                flyout.Hide();
                box.Text = suggested;
            };
            buttons.Children.Add(use);
        }

        var keep = new Button { Content = suggested is null ? "OK" : "Keep it" };
        keep.Click += (_, _) => flyout.Hide();
        buttons.Children.Add(keep);
        panel.Children.Add(buttons);
        flyout.ShowAt(box);
    }

    /// <summary>The note kept for a box (what was typed, the explanation), or null; for tests.</summary>
    internal static (string Typed, string Explanation)? NoteOf(TextBox box) =>
        Notes.TryGetValue(box, out var n) && n.Active ? (n.Typed, n.Explanation) : null;
}
