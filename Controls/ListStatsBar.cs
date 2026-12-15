using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Olympus_2.Models.Lists;

namespace Olympus_2.Controls;

/// <summary>
/// The statistics bar (QOL Q4), one control for every list and grid: n, mean, SD (sample, n-1), CV, min, max and range of the numbers
/// in the selection. A click on a figure copies it ("Mean 12.4"). It is hidden for fewer than two numbers. A list gives it its
/// numbers through <see cref="Show"/>; a <see cref="TreeDataGrid"/> through <c>ListTools.StatsBar</c>.
/// </summary>
public sealed class ListStatsBar : Border
{
    private readonly WrapPanel _panel = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _caption = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

    public ListStatsBar()
    {
        IsVisible = false;
        Classes.Add("ListStatsBar");
        Child = _panel;
        AutomationProperties.SetName(this, "Statistics of the selected numbers");
        _caption.Classes.Add("Caption");
    }

    /// <summary>The figures now shown (empty when the bar is hidden).</summary>
    public IReadOnlyList<ListStatistic> Figures { get; private set; } = [];

    /// <summary>The text the last click put on the clipboard (for tests and the toast).</summary>
    public string? LastCopied { get; private set; }

    /// <summary>Shows the figures of the numbers among <paramref name="cells"/> (text that is not a number is ignored); hides the bar below two numbers.</summary>
    public void Show(IEnumerable<string?> cells, string? column = null) => Show(ListStatistics.Of(cells), column);

    public void Show(ListStatistics? statistics, string? column = null)
    {
        _panel.Children.Clear();
        if (statistics is null)
        {
            Figures = [];
            IsVisible = false;
            return;
        }

        Figures = statistics.Figures();
        _caption.Text = string.IsNullOrWhiteSpace(column) ? "Selected" : column;
        _panel.Children.Add(_caption);
        foreach (var figure in Figures)
        {
            var button = new Button { Content = $"{figure.Label} {figure.Text}", Tag = figure, Padding = new Thickness(6, 2), Margin = new Thickness(0, 0, 4, 0) };
            button.Classes.Add("Ghost");
            AutomationProperties.SetName(button, $"Copy {figure.CopyText}");
            ToolTip.SetTip(button, "Click to copy");
            button.Click += async (_, _) => await CopyAsync(figure);
            _panel.Children.Add(button);
        }

        IsVisible = true;
    }

    /// <summary>Puts one figure on the clipboard.</summary>
    internal async Task CopyAsync(ListStatistic figure)
    {
        LastCopied = figure.CopyText;
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
            var item = new Avalonia.Input.DataTransferItem();
            item.SetText(figure.CopyText);
            var data = new Avalonia.Input.DataTransfer();
            data.Add(item);
            await clipboard.SetDataAsync(data);
        }
        Olympus_2.Services.UserNotices.Info("Copy", $"Copied {figure.CopyText}");
    }
}
