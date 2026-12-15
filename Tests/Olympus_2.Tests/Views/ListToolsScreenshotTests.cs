using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Lists;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// UI check (AGENTS §5) of the list tools (QOL A2): a Data Entry block with the statistics bar, a grid with the column filter open and a
/// grid with two sort levels, in both themes. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public sealed class ListToolsScreenshotTests
{
    private sealed record Row(string Site, string Modality, string Room, double Kvp);

    private static string? Folder()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Save(Window window, string file)
    {
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Folder()!, file), new PngBitmapEncoderOptions());
    }

    private static TreeDataGrid Grid() => new()
    {
        Source = new FlatTreeDataGridSource<Row>(new ObservableCollection<Row>
        {
            new("North", "CT", "A1", 120), new("North", "MR", "B2", 0), new("South", "CT", "C3", 100), new("South", "CT", "A1", 80),
            new("East", "MR", "D4", 0), new("East", "CT", "A2", 110)
        }).WithReadOnlyText("Site", r => r.Site).WithReadOnlyText("Modality", r => r.Modality)
          .WithReadOnlyText("Room", r => r.Room).WithReadOnlyText("kVp", r => r.Kvp)
    };

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Screenshots_of_the_list_tools(string themeName)
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var theme = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        // Data Entry: a selected block and the statistics bar.
        var vm = new InputPageViewModel(InputPageViewModelTests.Page());
        var view = new InputPageEntryView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 760, Content = view, RequestedThemeVariant = theme };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        vm.Tables[0].PasteText("10\t1\n20\t2\n30\t3", 1, 1);
        Dispatcher.UIThread.RunJobs();
        view.SelectBlockForTest(vm.Tables[0], new CellBlock(0, 0, 2, 1));
        Save(window, $"data-entry-block-{themeName}.png");
        window.Close();

        // A grid with the column filter open.
        var grid = Grid();
        ListTools.SetIsEnabled(grid, true);
        ListTools.SetTitle(grid, "Units");
        window = new Window { Width = 700, Height = 420, Content = grid, RequestedThemeVariant = theme };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var state = ListTools.StateOf(grid)!;
        var header = grid.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TreeDataGridColumnHeader>().Single(h => h.ColumnIndex == 1);
        state.OpenFilter("Modality", header);
        state.Filters.Set("Modality", ["CT"], ["CT", "MR"]);
        Save(window, $"column-filter-{themeName}.png");
        window.Close();

        // Two sort levels: Shift+click on a second header.
        grid = Grid();
        ListTools.SetIsEnabled(grid, true);
        window = new Window { Width = 700, Height = 420, Content = grid, RequestedThemeVariant = theme };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        state = ListTools.StateOf(grid)!;
        foreach (var (column, shift) in new[] { (0, false), (3, true) })
        {
            var h = grid.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TreeDataGridColumnHeader>().Single(x => x.ColumnIndex == column);
            var at = h.TranslatePoint(new Point(6, h.Bounds.Height / 2), window)!.Value;
            var mods = shift ? RawInputModifiers.Shift : RawInputModifiers.None;
            window.MouseDown(at, MouseButton.Left, mods);
            window.MouseUp(at, MouseButton.Left, mods);
        }

        Save(window, $"sort-levels-{themeName}.png");
        window.Close();
    }
}
