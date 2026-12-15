using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Controls;

/// <summary>
/// Editing on the page (D289): double-click a Text or Heading block on the paper to type its text in a box under it. Typing <c>{</c>
/// lists the tokens (filtered as you type); <c>}</c> closes the token and applies the text, so the block's picture shows the token's
/// sample value right away. Enter (Ctrl+Enter in a Text block) or leaving the box applies the text and closes it; Escape closes it.
/// </summary>
public partial class BlockCanvas
{
    internal const string InlineEditorClass = "InlineEditor";
    internal const string TokenListClass = "TokenList";
    private const int MaxTokens = 8;

    private readonly Canvas _editLayer;
    private Border? _editor;
    private TextBox? _editBox;
    private ListBox? _tokenList;
    private string? _editId;
    private string _appliedText = string.Empty;

    /// <summary>The block being edited on the page, or null.</summary>
    internal string? InlineEditBlockId => _editId;

    /// <summary>The editing box of <see cref="InlineEditBlockId"/>, or null.</summary>
    internal TextBox? InlineEditBox => _editBox;

    /// <summary>The token names the list shows now (empty when it is closed).</summary>
    internal IReadOnlyList<string> TokenChoices => _tokenList?.IsVisible == true ? _tokenList.ItemsSource?.Cast<string>().ToList() ?? new List<string>() : Array.Empty<string>();

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (!_paper || CardOf(e.Source)?.Tag is not string id) return;
        if (BeginInlineEdit(id)) e.Handled = true;
    }

    /// <summary>
    /// Opens the editing box under a Text or Heading block of the paper. False (nothing opens) when the draft can't be edited, the
    /// canvas draws block cards, or the block is of another type.
    /// </summary>
    internal bool BeginInlineEdit(string id)
    {
        if (!_paper || Host is not { CanEdit: true } host) return false;
        var block = ReportContextBuilderBlocks(host.Layout).FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal));
        if (block is null || block.Type is not ("text" or "heading")) return false;

        EndInlineEdit(commit: true);
        host.SelectedBlockId = id;
        _editId = id;
        _appliedText = block.Str("text") ?? string.Empty;
        _editBox = new TextBox
        {
            Text = _appliedText,
            AcceptsReturn = block.Type == "text",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxHeight = 160,
            PlaceholderText = "Type the text. { opens the tokens.",
            [WritingAids.OffProperty] = true,   // the text holds report tokens ({Site}, {Date}): no spell check or ;shortcuts
        };
        _editBox.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        _editBox.TextChanged += OnEditorTextChanged;
        _editBox.LostFocus += OnEditorLostFocus;
        _tokenList = new ListBox { IsVisible = false, MaxHeight = 200, Focusable = false };
        _tokenList.Classes.Add(TokenListClass);
        _tokenList.AddHandler(PointerReleasedEvent, OnTokenClicked, RoutingStrategies.Bubble, handledEventsToo: true);
        var hint = Ink(new TextBlock { Text = "{ lists the tokens · } shows the value on the page · Enter applies · Esc closes", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            "MutedForegroundColor", "FontSizeCaption");
        var stack = Themed(new StackPanel { Children = { _editBox, _tokenList, hint } }, StackPanel.SpacingProperty, "SpaceXs");
        _editor = Themed(new Border { Child = stack, BorderThickness = new Thickness(1) }, Border.BackgroundProperty, "SurfaceRaisedColor", OrTransparent);
        Themed(_editor, Border.BorderBrushProperty, "AccentColor");
        Themed(_editor, Border.PaddingProperty, "SpaceSm", ToThickness);
        Themed(_editor, Border.CornerRadiusProperty, "SmCornerRadius");
        _editor.Classes.Add(InlineEditorClass);
        _editLayer.Children.Add(_editor);
        PlaceInlineEditor();
        Dispatcher.UIThread.Post(() =>
        {
            _editBox?.Focus();
            _editBox?.SelectAll();
        }, DispatcherPriority.Input);
        return true;
    }

    private static IEnumerable<ReportBlock> ReportContextBuilderBlocks(ReportLayout layout) =>
        Olympus_2.Services.Reporting.ReportContextBuilder.AllBlocks(layout);

    /// <summary>Applies the text when <paramref name="commit"/> and it changed, then closes the editing box.</summary>
    internal void EndInlineEdit(bool commit)
    {
        if (_editor is null) return;
        if (commit) ApplyInlineText();
        var box = _editBox;
        _editor.Child = null;
        _editLayer.Children.Remove(_editor);
        _editor = null;
        _editBox = null;
        _tokenList = null;
        _editId = null;
        if (box is not null)
        {
            box.TextChanged -= OnEditorTextChanged;
            box.LostFocus -= OnEditorLostFocus;
        }
    }

    /// <summary>Applies the editing box's text to the block (one Undo step) when it differs from what was applied last.</summary>
    private void ApplyInlineText()
    {
        if (_editId is not { } id || _editBox?.Text is not { } text || Host is not { CanEdit: true } host) return;
        if (string.Equals(text, _appliedText, StringComparison.Ordinal)) return;
        _appliedText = text;
        ApplyEdit(host, LayoutEditor.SetProp(host.Layout, id, "text", JsonValue.Create(text)), id);
    }

    /// <summary>Puts the editing box under its block (after the canvas was drawn again, the block's card is a new control).</summary>
    private void PlaceInlineEditor()
    {
        if (_editor is null || _editId is null) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_editor is null || _editId is null) return;
            if (!_cards.TryGetValue(_editId, out var card) || !BoundsIn(card, out var bounds))
            {
                _editor.IsVisible = false;
                return;
            }
            var origin = _editLayer.TranslatePoint(default, this) ?? default;
            _editor.IsVisible = true;
            _editor.Width = Math.Max(bounds.Width, 300);
            Canvas.SetLeft(_editor, bounds.Left - origin.X);
            Canvas.SetTop(_editor, bounds.Bottom - origin.Y + 4);
        }, DispatcherPriority.Loaded);
    }

    private void OnEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        // A click on the token list keeps the box open (the list takes no focus); anything else closes it.
        Dispatcher.UIThread.Post(() =>
        {
            if (_editBox is { IsFocused: false } && _tokenList?.IsPointerOver != true) EndInlineEdit(commit: true);
        });
    }

    private void OnEditorTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_editBox is not { } box) return;
        var text = box.Text ?? string.Empty;
        var caret = Math.Clamp(box.CaretIndex, 0, text.Length);
        // A closing bracket just typed: the token is complete, so the page shows its value.
        if (caret > 0 && text[caret - 1] == '}' && text.Length > _appliedText.Length) ApplyInlineText();
        RefreshTokens(text, caret);
    }

    /// <summary>The token being typed: the text after the last <c>{</c> before the caret, when no <c>}</c> closed it; null otherwise.</summary>
    internal static string? OpenToken(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var open = text.LastIndexOf('{', Math.Max(caret - 1, 0));
        if (open < 0 || caret == 0) return null;
        var typed = text[(open + 1)..caret];
        return typed.IndexOfAny(new[] { '}', '\n', ' ' }) >= 0 ? null : typed;
    }

    /// <summary>The token names that match what was typed: names starting with it first, then names containing it.</summary>
    internal static IReadOnlyList<string> MatchTokens(string typed) =>
        ReportTokenNames.Known.Where(n => n.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            .Concat(ReportTokenNames.Known.Where(n => !n.StartsWith(typed, StringComparison.OrdinalIgnoreCase) && n.Contains(typed, StringComparison.OrdinalIgnoreCase)))
            .Take(MaxTokens).ToList();

    private void RefreshTokens(string text, int caret)
    {
        if (_tokenList is null) return;
        var typed = OpenToken(text, caret);
        var matches = typed is null ? Array.Empty<string>() : MatchTokens(typed);
        _tokenList.ItemsSource = matches;
        _tokenList.IsVisible = matches.Count > 0;
        if (matches.Count > 0) _tokenList.SelectedIndex = 0;
    }

    /// <summary>Puts the chosen token in place of what was typed after <c>{</c>, closes it with <c>}</c> and applies the text.</summary>
    internal void ChooseToken(string name)
    {
        if (_editBox is not { } box) return;
        var text = box.Text ?? string.Empty;
        var caret = Math.Clamp(box.CaretIndex, 0, text.Length);
        if (OpenToken(text, caret) is not { } typed) return;
        var start = caret - typed.Length;
        var updated = text[..start] + name + "}" + text[caret..];
        box.Text = updated;
        box.CaretIndex = start + name.Length + 1;
        ApplyInlineText();
        RefreshTokens(updated, box.CaretIndex);
    }

    private void OnTokenClicked(object? sender, PointerReleasedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.Content is string name)
        {
            ChooseToken(name);
            _editBox?.Focus();
            e.Handled = true;
        }
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        var listOpen = _tokenList is { IsVisible: true, ItemCount: > 0 };
        switch (e.Key)
        {
            case Key.Escape:
                EndInlineEdit(commit: false);
                Focus();
                e.Handled = true;
                return;
            case Key.Down or Key.Up when listOpen:
                _tokenList!.SelectedIndex = Math.Clamp(_tokenList.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, _tokenList.ItemCount - 1);
                e.Handled = true;
                return;
            case Key.Enter or Key.Tab when listOpen && _tokenList!.SelectedItem is string name:
                ChooseToken(name);
                e.Handled = true;
                return;
            case Key.Enter when _editBox is { AcceptsReturn: false } || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta):
                EndInlineEdit(commit: true);
                Focus();
                e.Handled = true;
                return;
        }
    }

    /// <summary>True when a pointer or key event comes from the editing box (the canvas leaves those to it).</summary>
    private bool FromEditor(object? source) =>
        _editor is not null && source is Visual v && (ReferenceEquals(v, _editor) || _editor.IsVisualAncestorOf(v));
}
