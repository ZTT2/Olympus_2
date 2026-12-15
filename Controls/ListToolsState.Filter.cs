using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Olympus_2.Models.Lists;

namespace Olympus_2.Controls;

// The column filter's values (QOL Q53): a flyout under the header with a search box, Select all and Clear, and a tick box with a
// count for each value. A tick applies at once; keeping every value on removes the column's filter.
internal sealed partial class ListToolsState
{
    private Flyout? _flyout;

    /// <summary>Opens the values of the column called <paramref name="header" /> below <paramref name="anchor" />.</summary>
    public bool OpenFilter(string header, Control anchor)
    {
        if (_adapter is null) return false;
        var index = _adapter.Headers.ToList().IndexOf(header);
        if (index < 0) return false;
        var values = ColumnFilters.Count(_adapter.ColumnValues(index));
        var kept = Filters.KeptValues(header);
        var all = values.Select(v => v.Value).ToList();
        var ticked = new HashSet<string>(kept as IEnumerable<string> ?? all, StringComparer.Ordinal);

        var search = new TextBox { PlaceholderText = "Search values", MinWidth = 200 };
        AutomationProperties.SetName(search, $"Search the values of {header}");
        var list = new StackPanel();
        var scroll = new ScrollViewer { MaxHeight = 280, Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var boxes = new List<(ColumnValueCount Value, CheckBox Box)>();
        var building = true;

        void Apply()
        {
            if (building) return;
            Filters.Set(header, ticked, all);
        }

        foreach (var value in values)
        {
            var box = new CheckBox
            {
                Content = $"{value.Label} ({value.Count.ToString(CultureInfo.CurrentCulture)})",
                IsChecked = ticked.Contains(value.Value)
            };
            AutomationProperties.SetName(box, $"{value.Label}, {value.Count} rows");
            var captured = value;
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) ticked.Add(captured.Value);
                else ticked.Remove(captured.Value);
                Apply();
            };
            boxes.Add((value, box));
            list.Children.Add(box);
        }

        building = false;
        search.TextChanged += (_, _) =>
        {
            var text = search.Text?.Trim() ?? string.Empty;
            foreach (var (value, box) in boxes)
                box.IsVisible = text.Length == 0 || value.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        };

        void SetAll(bool on)
        {
            building = true;
            foreach (var (value, box) in boxes.Where(b => b.Box.IsVisible))
            {
                box.IsChecked = on;
                if (on) ticked.Add(value.Value);
                else ticked.Remove(value.Value);
            }

            building = false;
            Apply();
        }

        var selectAll = new Button { Content = "Select all", Classes = { "Link" } };
        selectAll.Click += (_, _) => SetAll(true);
        var clear = new Button { Content = "Clear", Classes = { "Link" } };
        clear.Click += (_, _) => SetAll(false);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { selectAll, clear } };
        var panel = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = header, FontWeight = Avalonia.Media.FontWeight.SemiBold }, search, buttons, scroll } };
        AutomationProperties.SetName(panel, $"Filter {header}");

        _flyout?.Hide();
        _flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _flyout.ShowAt(anchor);
        search.Focus();
        return true;
    }

    /// <summary>The flyout showing now, for tests.</summary>
    internal Flyout? OpenFlyout => _flyout;
}
