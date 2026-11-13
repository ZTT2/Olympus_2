using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     Shared styles in Styles/Controls.axaml that reach into another library's template (TreeDataGrid rows,
///     ShadUI list items). A renamed template part would make them stop applying without a build error.
/// </summary>
public class SharedStyleTests
{
    private sealed record Row(string Name, string Detail);

    private static readonly Row[] Rows = [new("First", "a"), new("Second", "b"), new("Third", "c")];

    private static Window Show(Control content)
    {
        var window = new Window { Width = 800, Height = 400, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Color Token(Control control, string key)
    {
        Assert.True(control.TryFindResource(key, control.ActualThemeVariant, out var value), $"{key} not found");
        return ((ISolidColorBrush)value!).Color;
    }

    private static Color? Colour(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

    [AvaloniaFact]
    public void Selected_grid_row_has_the_accent_fill_and_edge_and_its_cells_stay_in_line()
    {
        var source = new FlatTreeDataGridSource<Row>(new ObservableCollection<Row>(Rows))
            .WithTextColumn("Name", r => r.Name, o => { o.IsReadOnly = true; })
            .WithTextColumn("Detail", r => r.Detail, o => { o.IsReadOnly = true; });
        var grid = new TreeDataGrid { Source = source };
        var window = Show(grid);
        try
        {
            source.RowSelection!.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();

            var rows = grid.GetVisualDescendants().OfType<TreeDataGridRow>().OrderBy(r => r.Bounds.Y).ToList();
            Assert.Equal(3, rows.Count);
            var plain = rows[0].GetVisualDescendants().OfType<TreeDataGridCellsPresenter>().Single();
            var selected = rows[1].GetVisualDescendants().OfType<TreeDataGridCellsPresenter>().Single();

            Assert.Equal(Token(grid, "AccentColor20"), Colour(selected.Background));
            Assert.Equal(Token(grid, "AccentColor"), Colour(selected.BorderBrush));
            Assert.Equal(new Thickness(3, 0, 0, 0), selected.BorderThickness);
            Assert.Null(plain.Background);
            Assert.Equal(default, plain.BorderThickness);

            // The edge is drawn under the first cell: it must not push the selected row's cells out of their columns.
            double[] Columns(Visual presenter) =>
                presenter.GetVisualChildren().OfType<TreeDataGridCell>().Select(c => c.Bounds.X).Order().ToArray();
            Assert.Equal(Columns(plain), Columns(selected));

            var header = grid.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ColumnHeadersPresenterBorder");
            Assert.Equal(Token(grid, "BorderColor"), Colour(header.BorderBrush));
            Assert.Equal(new Thickness(0, 0, 0, 1), header.BorderThickness);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Selected_list_item_has_the_accent_fill_and_edge()
    {
        var list = new ListBox { ItemsSource = Rows, SelectedIndex = 1 };
        var window = Show(list);
        try
        {
            var items = list.GetVisualDescendants().OfType<ListBoxItem>().ToList();
            var item = items.Single(i => i.IsSelected);
            var other = items.First(i => !i.IsSelected);
            Border Part(Visual owner, string name) => owner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);

            // ShadUI's own hover and selection layers are painted with GhostColor and can't be restyled: they are
            // hidden, and the item's own background (its BaseBackground layer) carries the look instead.
            Assert.False(Part(item, "SelectionBackground").IsVisible);
            Assert.False(Part(item, "HoverBackground").IsVisible);
            Assert.Equal(0, item.GetVisualDescendants().OfType<PathIcon>().Single(i => i.Name == "CheckSelected").Opacity);
            var surface = Part(item, "BaseBackground");
            Assert.Equal(Token(list, "AccentColor20"), Colour(surface.Background));
            Assert.Equal(Token(list, "AccentColor"), Colour(surface.BorderBrush));
            Assert.Equal(new Thickness(3, 0, 0, 0), surface.BorderThickness);
            Assert.Null(Part(other, "BaseBackground").Background);

            // The edge must not move the selected item's content.
            double ContentLeft(Visual owner) => owner.GetVisualDescendants().OfType<DockPanel>().First().Bounds.X;
            Assert.Equal(ContentLeft(other), ContentLeft(item));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Destructive_button_has_error_coloured_text_on_a_transparent_background()
    {
        var button = new Button { Classes = { "Destructive" }, Content = "Delete" };
        var window = Show(new Border { Classes = { "Panel" }, Child = button });
        try
        {
            Assert.Equal(Token(button, "DestructiveColor"), Colour(button.Foreground));
            Assert.Equal(Colors.Transparent, Colour(button.Background));
            // ShadUI colours the label through the template's ContentPresenter; ours must win there too.
            var label = button.GetVisualDescendants().OfType<ContentPresenter>().Single(p => Equals(p.Content, "Delete"));
            Assert.Equal(Token(button, "DestructiveColor"), Colour(label.Foreground));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Accent_status_badge_has_the_accent_tint_and_body_coloured_text()
    {
        var text = new TextBlock { Text = "Draft" };
        var badge = new Border { Classes = { "StatusBadge", "Accent" }, Child = text };
        var window = Show(badge);
        try
        {
            Assert.Equal(Token(badge, "AccentColor20"), Colour(badge.Background));
            Assert.Equal(Token(badge, "ForegroundColor"), Colour(text.Foreground));
        }
        finally
        {
            window.Close();
        }
    }

    private static TabControl StripTabs() => new()
    {
        Classes = { "Strip" },
        Items =
        {
            new TabItem { Header = "One", Content = new TextBlock { Text = "a" } },
            new TabItem { Header = "Two", Content = new TextBlock { Text = "b" } },
            new TabItem { Header = "Three", Content = new TextBlock { Text = "c" } },
        },
        SelectedIndex = 0,
    };

    private static Border TabPart(TabItem item, string name) =>
        item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);

    [AvaloniaFact]
    public void Strip_tabs_join_the_content_when_selected_are_muted_otherwise_and_keep_their_width()
    {
        var tabs = StripTabs();
        var window = Show(new Border { Classes = { "Panel" }, Child = tabs });
        try
        {
            var item = tabs.Items.OfType<TabItem>().First();
            var inner = TabPart(item, "PART_TabBorder");
            var sides = TabPart(item, "PART_TabSides");

            Assert.Equal(Token(tabs, "CardBackgroundColor"), Colour(inner.Background));
            Assert.Equal(Token(tabs, "PrimaryColor"), Colour(inner.BorderBrush));
            Assert.Equal(new Thickness(0, 2, 0, 0), inner.BorderThickness);
            Assert.Equal(Token(tabs, "BorderColor"), Colour(sides.BorderBrush));
            Assert.Equal(new Thickness(1, 0, 1, 0), sides.BorderThickness);
            Assert.Equal(Token(tabs, "ForegroundColor"), Colour(item.Foreground));

            var last = tabs.Items.OfType<TabItem>().Last();
            var background = Colour(TabPart(last, "PART_TabBorder").Background);
            Assert.True(background is null || background.Value.A == 0);
            Assert.Equal(Token(tabs, "ForegroundLeadColor"), Colour(last.Foreground));

            double[] Widths() => tabs.Items.OfType<TabItem>().Select(i => i.Bounds.Width).ToArray();
            var before = Widths();
            tabs.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, Widths());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    ///     Eyeball check: set OLYMPUS_PAGE_PREVIEW to an output folder and run this test to save a .png of a
    ///     grid, a list and the main pages (with the demonstration data) in several themes. Skipped otherwise.
    /// </summary>
    [AvaloniaFact]
    public void Preview_png_of_pages_for_eyeballing()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_PAGE_PREVIEW");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_PAGE_PREVIEW to an output folder to run this eyeball check.");
        Directory.CreateDirectory(folder);

        // The demonstration data fills every page: sites, units, tests, follow-ups, QC, dosimetry and designs.
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        DemoDataService.Add(new DateTime(2026, 11, 6));
        var current = UiScaleService.Settings.Theme;
        try
        {
            foreach (var theme in new[] { "Dark", "Light", "Nord Dark" })
            {
                ThemeService.Apply(theme);

                var manager = new EquipmentManagerViewModel();
                manager.SelectSite(GroupedRows.Items(manager.SiteGroups).First().SiteID);
                manager.OpenSelectedSiteCommand.Execute(null);   // the site band and unit tabs, not the picker
                manager.SelectUnit(GroupedRows.Items(manager.UnitGroups).First().id);
                Save(new EquipmentManagerView { DataContext = manager }, 2200, 1300, $"{theme} Equipment Manager");

                var shielding = new ShieldingViewModel();
                GroupedRows.Select(shielding.Source, shielding.SiteGroups, _ => true);
                GroupedRows.Select(shielding.SourceUnit, shielding.UnitGroups, _ => true);
                shielding.SourceDesign.RowSelection!.SelectedIndex = 0;
                Save(new ShieldingView { DataContext = shielding }, 2200, 1300, $"{theme} Shielding");

                if (theme == "Nord Dark") continue; // one page is enough to check a coloured theme

                var dosimetry = new DosimetryViewModel();
                dosimetry.SelectedSite = dosimetry.Sites.FirstOrDefault();
                dosimetry.Source.RowSelection!.SelectedIndex = 0;
                Save(new DosimetryView { DataContext = dosimetry }, 2200, 900, $"{theme} Dosimetry");

                Save(new TestEquipmentView { DataContext = new TestEquipmentViewModel() }, 2200, 900, $"{theme} Test Equipment");

                var qc = new QualityControlViewModel();
                qc.SelectedSite = qc.Sites.FirstOrDefault();
                qc.SelectedUnit = qc.Units.FirstOrDefault();
                qc.SelectedCheck = qc.Checks.FirstOrDefault();
                Save(new QualityControlView { DataContext = qc }, 2200, 900, $"{theme} QC");

                Save(new ResourceView { DataContext = new ResourceViewModel() }, 2200, 900, $"{theme} Resources");

                var followUps = new FollowUpsViewModel();
                followUps.Source.RowSelection!.SelectedIndex = 0;
                Save(new FollowUpsView { DataContext = followUps }, 2200, 900, $"{theme} Follow-ups");

                var source = new FlatTreeDataGridSource<Row>(new ObservableCollection<Row>(Rows))
                    .WithTextColumn("Name", r => r.Name, o => { o.IsReadOnly = true; })
                    .WithTextColumn("Detail", r => r.Detail, o => { o.IsReadOnly = true; });
                source.RowSelection!.SelectedIndex = 1;
                var list = new ListBox { ItemsSource = Rows, SelectedIndex = 1 };
                var sample = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 16, Margin = new Thickness(24) };
                foreach (var (control, column) in new (Control, int)[] { (new TreeDataGrid { Source = source }, 0), (list, 1) })
                {
                    var panel = new Border { Classes = { "Panel" }, Child = control };
                    Grid.SetColumn(panel, column);
                    sample.Children.Add(panel);
                }

                Save(sample, 900, 240, $"{theme} rows");
            }
        }
        finally
        {
            ThemeService.Apply(current);
        }

        void Save(Control content, int width, int height, string name)
        {
            var window = new Window { Width = width, Height = height, Content = content };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
            window.Close();
        }
    }
}
