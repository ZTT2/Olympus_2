using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Olympus_2.Controls;

/// <summary>One line of text with the matched characters in the accent colour and bold (the command bar's rows).</summary>
public sealed class MatchedText : TextBlock
{
    /// <summary>The whole text (<see cref="TextBlock.Text"/> stays unused: the line is drawn as runs).</summary>
    public static readonly StyledProperty<string?> SourceProperty = AvaloniaProperty.Register<MatchedText, string?>(nameof(Source));

    /// <summary>The places of the matched characters in <see cref="Source"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<int>?> MatchedProperty = AvaloniaProperty.Register<MatchedText, IReadOnlyList<int>?>(nameof(Matched));

    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public IReadOnlyList<int>? Matched
    {
        get => GetValue(MatchedProperty);
        set => SetValue(MatchedProperty, value);
    }

    protected override System.Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty || change.Property == MatchedProperty) Build();
    }

    private void Build()
    {
        var inlines = new InlineCollection();
        foreach (var (text, isMatch) in Parts(Source ?? string.Empty, Matched ?? []))
        {
            var run = new Run(text);
            if (isMatch)
            {
                run.FontWeight = FontWeight.SemiBold;
                run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("AccentColor"));
            }
            inlines.Add(run);
        }
        Inlines = inlines;
    }

    /// <summary>The text cut where matched and other characters meet.</summary>
    internal static List<(string Text, bool IsMatch)> Parts(string text, IReadOnlyList<int> matched)
    {
        var marks = matched.ToHashSet();
        var parts = new List<(string, bool)>();
        for (var start = 0; start < text.Length;)
        {
            var isMatch = marks.Contains(start);
            var end = start + 1;
            while (end < text.Length && marks.Contains(end) == isMatch) end++;
            parts.Add((text[start..end], isMatch));
            start = end;
        }
        return parts;
    }
}
