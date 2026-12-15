using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
///     A list column's header as <see cref="ListTools" /> shows it (QOL Q52, Q53): the column's text, the number of its sort
///     level when the list is sorted by several columns, and a small filter button. Its <c>ToString</c> is the text, so code that
///     reads a column's header still gets the text. The filter button is a button of its own inside the header button, so a plain
///     click on the header still sorts.
/// </summary>
public sealed class ListHeader : StackPanel
{
    private readonly TextBlock _label;
    private readonly TextBlock _level;
    private readonly Button _filter;

    public ListHeader(string text)
    {
        Text = text;
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        _label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        _level = new TextBlock { Classes = { "ListHeaderLevel" }, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_level, $"Sort level of {text}");
        _filter = new Button
        {
            Classes = { "Ghost", "ListHeaderFilter" },
            Content = new LucideIcon { Kind = LucideIconKind.ListFilter, Size = 14 },
            Focusable = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_filter, $"Filter {text}");
        ToolTip.SetTip(_filter, $"Filter {text}");
        _filter.Click += (_, e) =>
        {
            e.Handled = true;
            FilterRequested?.Invoke(this, _filter);
        };
        Children.Add(_label);
        Children.Add(_level);
        Children.Add(_filter);
    }

    /// <summary>The column's header text.</summary>
    public string Text { get; }

    /// <summary>The filter button was pressed: the list opens the column's values below it.</summary>
    public event Action<ListHeader, Control>? FilterRequested;

    /// <summary>The header's sort level number (1, 2, …); 0 shows none.</summary>
    public int Level
    {
        get;
        set
        {
            field = value;
            _level.IsVisible = value > 0;
            _level.Text = value.ToString(System.Globalization.CultureInfo.CurrentCulture);
        }
    }

    /// <summary>The column has a filter on: the button stays visible and says so.</summary>
    public bool IsFiltered
    {
        get;
        set
        {
            field = value;
            _filter.Classes.Set("Active", value);
            AutomationProperties.SetName(_filter, value ? $"Filter {Text} (on)" : $"Filter {Text}");
            ToolTip.SetTip(_filter, value ? $"{Text} is filtered. Click to change." : $"Filter {Text}");
        }
    }

    /// <summary>The filter button, to open a flyout on it and for tests.</summary>
    public Button FilterButton => _filter;

    public override string ToString() => Text;

    /// <summary>The text of a column header object: a <see cref="ListHeader" />'s text, otherwise its string.</summary>
    public static string TextOf(object? header) => header is ListHeader list ? list.Text : header?.ToString() ?? string.Empty;
}
