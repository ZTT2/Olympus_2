using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Metadata;

namespace Olympus_2.Controls;

/// <summary>
/// A sentence with editable tokens: the Simulation Notebook's way of writing the set-up (plan §3.0, the Teaching notebook). The words of
/// <see cref="Sentence"/> flow and wrap like text; each <c>{key}</c> in it is the <see cref="SentenceToken"/> with that key, whose editor
/// is bound to the shared Set-up view model (no state of its own). Every token's editor is named for a screen reader as its label, its
/// value and then the whole sentence as it reads now ("Tube voltage (kV): 120. Scan at 120 kV and 200 mAs…"), and the tokens' errors
/// (a value out of range, a kernel name the parser refuses) show under the sentence, so they are read and seen in place.
/// </summary>
public sealed partial class SentenceEditor : Control
{
    public static readonly StyledProperty<string?> SentenceProperty =
        AvaloniaProperty.Register<SentenceEditor, string?>(nameof(Sentence));

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<SentenceEditor, bool>(nameof(IsReadOnly));

    public static readonly DirectProperty<SentenceEditor, string> SentenceTextProperty =
        AvaloniaProperty.RegisterDirect<SentenceEditor, string>(nameof(SentenceText), e => e.SentenceText);

    /// <summary>The token of the space between words (the theme's smallest gap).</summary>
    public const string WordSpacingKey = "SpaceXs";

    /// <summary>The token of the space between wrapped lines.</summary>
    public const string LineSpacingKey = "SpaceSm";

    private readonly StackPanel _root = new();
    private readonly WrapPanel _line = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _errors = new();
    private readonly List<Panel> _chunks = [];
    private readonly List<IReadOnlyList<object>> _layout = [];
    private string _sentenceText = string.Empty;

    public SentenceEditor()
    {
        _root.Children.Add(_line);
        _root.Children.Add(_errors);
        _line.Bind(WrapPanel.ItemSpacingProperty, _line.GetResourceObservable(WordSpacingKey));
        _line.Bind(WrapPanel.LineSpacingProperty, _line.GetResourceObservable(LineSpacingKey));
        _root.Bind(StackPanel.SpacingProperty, _root.GetResourceObservable(WordSpacingKey));
        LogicalChildren.Add(_root);
        VisualChildren.Add(_root);
        Tokens.CollectionChanged += OnTokensChanged;
    }

    /// <summary>The sentence: words, with <c>{key}</c> where a token goes ("Scan at {kv} kV and {mas} mAs."). Punctuation may touch a token.</summary>
    public string? Sentence
    {
        get => GetValue(SentenceProperty);
        set => SetValue(SentenceProperty, value);
    }

    /// <summary>
    /// The values are shown, not edited (a set-up outside Draft): text boxes are read-only and choices take no clicks, keeping full contrast
    /// and staying reachable by keyboard and screen readers (read-only, not disabled; the view model puts back any change).
    /// </summary>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>The tokens the sentence names (in any order).</summary>
    [Content]
    public AvaloniaList<SentenceToken> Tokens { get; } = [];

    /// <summary>The sentence as it reads now, each token's value in its place (the editor's accessible name).</summary>
    public string SentenceText
    {
        get => _sentenceText;
        private set => SetAndRaise(SentenceTextProperty, ref _sentenceText, value);
    }

    /// <summary>The messages under the sentence ("Kernel: Position 3: …"), one per token with an error.</summary>
    public IReadOnlyList<string> ErrorTexts => _errors.Children.OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToList();

    /// <summary>The accessible name of a token's editor: its label and value, then the whole sentence.</summary>
    public static string EditorName(string? label, string value, string sentence) =>
        string.IsNullOrWhiteSpace(label) ? $"{value}. {sentence}" : $"{label}: {value}. {sentence}";

    protected override Size MeasureOverride(Size availableSize)
    {
        _root.Measure(availableSize);
        return _root.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _root.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SentenceProperty) Rebuild();
        else if (change.Property == IsReadOnlyProperty) Refresh();
    }

    private void OnTokensChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var token in e.OldItems?.OfType<SentenceToken>() ?? [])
        {
            token.Changed -= OnTokenChanged;
            token.KeyChanged -= OnTokenKeyChanged;
        }
        foreach (var token in e.NewItems?.OfType<SentenceToken>() ?? [])
        {
            token.Changed += OnTokenChanged;
            token.KeyChanged += OnTokenKeyChanged;
        }
        Rebuild();
    }

    private void OnTokenChanged(object? sender, EventArgs e) => Refresh();

    private void OnTokenKeyChanged(object? sender, EventArgs e) => Rebuild();

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();

    /// <summary>Lays the words and tokens out again (the sentence or the tokens changed).</summary>
    private void Rebuild()
    {
        foreach (var chunk in _chunks) chunk.Children.Clear();
        _chunks.Clear();
        _line.Children.Clear();
        _layout.Clear();
        var byKey = new Dictionary<string, SentenceToken>(StringComparer.Ordinal);
        foreach (var token in Tokens)
            if (token.Key is { Length: > 0 } key) byKey.TryAdd(key, token);
        var placed = new HashSet<SentenceToken>();
        foreach (var word in (Sentence ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = Parse(word, byKey, placed);
            _layout.Add(parts);
            if (parts.Count == 1)
            {
                _line.Children.Add(Part(parts[0]));
                continue;
            }
            var chunk = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var part in parts) chunk.Children.Add(Part(part));
            _chunks.Add(chunk);
            _line.Children.Add(chunk);
        }
        Refresh();
    }

    /// <summary>A word as text and token parts: "{mas}," is the token, then ","; a key with no token (or used twice) stays as written.</summary>
    private static List<object> Parse(string word, Dictionary<string, SentenceToken> byKey, HashSet<SentenceToken> placed)
    {
        var parts = new List<object>();
        var at = 0;
        foreach (Match match in Placeholder().Matches(word))
        {
            if (match.Index > at) parts.Add(word[at..match.Index]);
            if (byKey.TryGetValue(match.Groups[1].Value, out var token) && placed.Add(token)) parts.Add(token);
            else parts.Add(match.Value);
            at = match.Index + match.Length;
        }
        if (at < word.Length) parts.Add(word[at..]);
        return parts;
    }

    private static Control Part(object part)
    {
        if (part is SentenceToken token)
        {
            token.VerticalAlignment = VerticalAlignment.Center;
            return token;
        }
        return new TextBlock { Text = (string)part, VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>Reads the sentence again: its text, every editor's accessible name and help text, and the errors under it.</summary>
    private void Refresh()
    {
        var text = string.Join(" ", _layout.Select(parts => string.Concat(parts.Select(p => p is SentenceToken t ? t.ValueText : (string)p))));
        SentenceText = text;
        AutomationProperties.SetName(this, text);
        _errors.Children.Clear();
        foreach (var token in _layout.SelectMany(p => p).OfType<SentenceToken>())
        {
            if (token.Content is TextBox box) box.IsReadOnly = IsReadOnly;
            else if (token.Content is Control choice) choice.IsHitTestVisible = !IsReadOnly;
            foreach (var (editor, value) in Editors(token))
            {
                AutomationProperties.SetName(editor, EditorName(token.Label, value, text));
                AutomationProperties.SetHelpText(editor, token.HasError ? token.Error : null);
            }
            if (token.HasError)
                _errors.Children.Add(new TextBlock { Classes = { "ErrorText" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Text = $"{token.Label}: {token.Error}" });
        }
    }

    /// <summary>
    /// The focusable editors of a token and the value each one reads as: the content itself (a text box, a drop-down, a check box), or
    /// the choices inside it (a segmented Preview | Realistic), each named with its own words.
    /// </summary>
    private static IEnumerable<(Control Editor, string Value)> Editors(SentenceToken token)
    {
        if (token.Content is not Control content) yield break;
        if (content is InputElement { Focusable: true })
        {
            yield return (content, token.ValueText);
            yield break;
        }
        foreach (var choice in content.GetLogicalDescendants().OfType<InputElement>().Where(i => i.Focusable).OfType<ContentControl>())
            yield return (choice, choice.Content as string ?? token.ValueText);
    }
}
