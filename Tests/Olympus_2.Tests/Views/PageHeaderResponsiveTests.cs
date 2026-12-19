using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Input;
using Olympus.Look;
using Xunit;

namespace Olympus_2.Tests.Views;

/// <summary>Responsive folding of <see cref="PageHeader"/> secondary buttons into the overflow menu on narrow widths.</summary>
public class PageHeaderResponsiveTests
{
    [AvaloniaFact]
    public void Narrow_width_folds_secondary_buttons_into_overflow_and_wide_restores_them()
    {
        var exportRuns = 0;
        var compareRuns = 0;
        var secondary = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Children =
            {
                new Button { Content = "Export", Command = new RelayCommand(() => exportRuns++) },
                new Button { Content = "Compare", Command = new RelayCommand(() => compareRuns++) }
            }
        };
        var header = new PageHeader
        {
            Title = "Equipment",
            Secondary = secondary,
            NarrowFoldWidth = 700
        };
        var window = new Window { Width = 1100, Height = 300, Content = header };
        window.Show();

        header.Measure(new Size(1100, 120));
        header.Arrange(new Rect(0, 0, 1100, 120));
        Assert.False(header.IsSecondaryFolded);
        Assert.False(header.HasOverflow);
        Assert.DoesNotContain(header.OverflowItems, i => i is MenuItem);

        header.Measure(new Size(390, 120));
        header.Arrange(new Rect(0, 0, 390, 120));
        Assert.True(header.IsSecondaryFolded);
        Assert.True(header.HasOverflow);
        var folded = header.OverflowItems.OfType<MenuItem>().ToList();
        Assert.Equal(2, folded.Count);
        Assert.Contains(folded, m => (string?)m.Header == "Export");
        Assert.Contains(folded, m => (string?)m.Header == "Compare");

        folded.Single(m => (string?)m.Header == "Export").Command!.Execute(null);
        Assert.Equal(1, exportRuns);
        Assert.Equal(0, compareRuns);

        header.Measure(new Size(1100, 120));
        header.Arrange(new Rect(0, 0, 1100, 120));
        Assert.False(header.IsSecondaryFolded);
        Assert.False(header.HasOverflow);
        Assert.DoesNotContain(header.OverflowItems, i => i is MenuItem);

        window.Close();
    }
}
