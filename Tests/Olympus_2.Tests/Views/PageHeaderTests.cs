using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     FND-01 (UI/UX unification, standards S1): the PageHeader control (title, lead, scope chip, ⋯ overflow with Refresh,
///     secondary buttons, one primary with its key) and the three header bars (PageBar, PanelBar, GroupBar) with the old
///     header-bar names drawing as before.
/// </summary>
public class PageHeaderTests
{
    private static T Part<T>(Control owner, string name) where T : Control =>
        owner.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Color? Colour(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

    private static object Resource(Control control, string key)
    {
        Assert.True(control.TryFindResource(key, control.ActualThemeVariant, out var value), $"{key} not found");
        return value!;
    }

    // ===== PageHeader =====

    [AvaloniaFact]
    public void A_header_with_only_a_title_and_lead_shows_no_scope_no_overflow_and_no_primary()
    {
        var header = new PageHeader { Title = "Sim Physics", Lead = "What the page is for." };
        var window = TestWindows.Show(header, 1200, 300);
        try
        {
            Assert.Equal("Sim Physics", Part<TextBlock>(header, "PART_Title").Text);
            Assert.Contains("PageTitle", Part<TextBlock>(header, "PART_Title").Classes);
            Assert.True(Part<TextBlock>(header, "PART_Lead").IsEffectivelyVisible);
            Assert.Contains("PageBar", Part<Border>(header, "PART_Bar").Classes);
            Assert.False(Part<Border>(header, "PART_ScopeChip").IsVisible);
            Assert.False(Part<Button>(header, "PART_OverflowButton").IsVisible);
            Assert.False(Part<Button>(header, "PART_PrimaryButton").IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_primary_runs_its_command_and_its_tooltip_names_the_key_from_the_key_map()
    {
        var added = 0;
        var header = new PageHeader
        {
            Title = "Test Equipment", PrimaryText = "Add Instrument", PrimaryKey = nameof(KeyMap.Create),
            PrimaryCommand = new RelayCommand(() => added++)
        };
        var window = TestWindows.Show(header, 1200, 300);
        try
        {
            var primary = Part<Button>(header, "PART_PrimaryButton");
            Assert.True(primary.IsEffectivelyVisible);
            Assert.Contains("Primary", primary.Classes);
            Assert.Equal($"Add Instrument ({KeyMap.FormatKey("Ctrl+N")})", ToolTip.GetTip(primary));

            primary.Command!.Execute(null);
            Assert.Equal(1, added);

            header.PrimaryTip = "Add a test instrument";
            Assert.Equal($"Add a test instrument ({KeyMap.FormatKey("Ctrl+N")})", header.PrimaryToolTip);
            header.PrimaryKey = null;
            Assert.Equal("Add a test instrument", header.PrimaryToolTip);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_unknown_key_name_fails_at_once()
    {
        var header = new PageHeader { PrimaryText = "Add" };
        Assert.Throws<ArgumentException>(() => header.PrimaryKey = "NoSuchKey");
    }

    [AvaloniaFact]
    public void The_overflow_lists_Refresh_with_F5_first_then_the_page_entries()
    {
        var refreshed = 0;
        var header = new PageHeader { Title = "Shielding" };
        var window = TestWindows.Show(header, 1200, 300);
        try
        {
            var overflow = Part<Button>(header, "PART_OverflowButton");
            Assert.False(overflow.IsVisible);

            header.RefreshCommand = new RelayCommand(() => refreshed++);
            Dispatcher.UIThread.RunJobs();
            Assert.True(overflow.IsVisible);
            var refresh = Assert.IsType<MenuItem>(Assert.Single(header.OverflowItems));
            Assert.Equal("Refresh", refresh.Header);
            Assert.Equal(KeyGesture.Parse("F5"), refresh.InputGesture);
            refresh.Command!.Execute(null);
            Assert.Equal(1, refreshed);

            var export = new MenuItem { Header = "Export CSV" };
            header.MenuItems.Add(export);
            Assert.Equal(3, header.OverflowItems.Count);
            Assert.Same(refresh, header.OverflowItems[0]);
            Assert.IsType<Separator>(header.OverflowItems[1]);
            Assert.Same(export, header.OverflowItems[2]);

            header.RefreshCommand = null;
            Assert.Same(export, Assert.Single(header.OverflowItems));
            Assert.IsType<MenuFlyout>(overflow.Flyout);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Actions_sit_on_the_right_in_the_fixed_order_overflow_secondary_primary()
    {
        var secondary = new Button { Classes = { "Secondary" }, Content = "Import" };
        var header = new PageHeader
        {
            Title = "Test Equipment", ScopeText = "All sites", Secondary = secondary, PrimaryText = "Add Instrument",
            PrimaryCommand = new RelayCommand(() => { }), RefreshCommand = new RelayCommand(() => { })
        };
        var window = TestWindows.Show(header, 1200, 300);
        try
        {
            var overflow = Part<Button>(header, "PART_OverflowButton");
            var primary = Part<Button>(header, "PART_PrimaryButton");
            var title = Part<TextBlock>(header, "PART_Title");
            var chip = Part<Border>(header, "PART_ScopeChip");
            double X(Visual v) => v.TranslatePoint(new Point(0, 0), header)!.Value.X;

            Assert.True(chip.IsEffectivelyVisible);
            Assert.True(X(title) < X(chip));
            Assert.True(X(chip) < X(overflow));
            Assert.True(X(overflow) < X(secondary));
            Assert.True(X(secondary) < X(primary));
            Assert.True(X(primary) + primary.Bounds.Width > header.Bounds.Width / 2, "actions sit on the right");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>31 corrections, item 8: a wide scope picker moved under the title instead of running under the ⋯ and the buttons.</summary>
    [AvaloniaFact]
    public void A_scope_too_wide_for_the_title_row_goes_under_the_title_and_never_under_the_actions()
    {
        var scope = new Border { Width = 520, Height = 40 };
        var header = new PageHeader
        {
            Title = "Client Dashboard", Scope = scope, Secondary = new Button { Classes = { "Secondary" }, Content = "Request a Retest" },
            PrimaryText = "Request a Visit", PrimaryCommand = new RelayCommand(() => { }), RefreshCommand = new RelayCommand(() => { })
        };
        var window = TestWindows.Show(header, 1100, 300);
        try
        {
            var overflow = Part<Button>(header, "PART_OverflowButton");
            var title = Part<TextBlock>(header, "PART_Title");
            var scopeAt = scope.TranslatePoint(new Point(0, 0), header)!.Value;
            var overflowAt = overflow.TranslatePoint(new Point(0, 0), header)!.Value;
            Assert.True(scopeAt.X + scope.Bounds.Width <= overflowAt.X, "the scope runs under the header's actions");
            Assert.True(scopeAt.Y >= title.TranslatePoint(new Point(0, 0), header)!.Value.Y + title.Bounds.Height - 0.5, "the scope sits under the title");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Sim_Physics_is_the_proof_page_and_draws_its_header_with_PageHeader()
    {
        var view = new SimPhysicsView { DataContext = new SimPhysicsViewModel() };
        var window = TestWindows.Show(view, 1400, 800);
        try
        {
            var header = view.GetVisualDescendants().OfType<PageHeader>().Single();
            Assert.Equal("Sim Physics", header.Title);
            Assert.Equal(SimPhysicsViewModel.Lead, Part<TextBlock>(header, "PART_Lead").Text);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("ScreenHeader"));
        }
        finally
        {
            window.Close();
        }
    }

    // ===== Header bars =====

    private static (Color? Background, Color? Edge, Thickness Edges, Thickness Padding, double MinHeight) Look(Border b) =>
        (Colour(b.Background), Colour(b.BorderBrush), b.BorderThickness, b.Padding, b.MinHeight);

    private static Border Bar(params string[] classes)
    {
        var border = new Border { Child = new TextBlock { Text = "Heading" } };
        border.Classes.AddRange(classes);
        return border;
    }

    [AvaloniaFact]
    public void Old_header_bar_names_draw_as_their_new_bar()
    {
        var panelBar = Bar("PanelBar");
        var panelHeader = Bar("PanelHeader");
        var pageBar = Bar("PageBar");
        var screenLarge = Bar("ScreenHeader", "Large");
        var groupBar = Bar("GroupBar");
        var workBand = Bar("WorkGroupBand");
        var accent = Bar("GroupBar", "Accent");
        var groupHeading = Bar("GroupHeading");
        var window = TestWindows.Show(new StackPanel
        {
            Children = { panelBar, panelHeader, pageBar, screenLarge, groupBar, workBand, accent, groupHeading }
        }, 800, 800);
        try
        {
            Assert.Equal(Look(panelBar), Look(panelHeader));
            Assert.Equal(Colour((IBrush)Resource(panelBar, "HeaderSurfaceBrush")), Colour(panelBar.Background));
            Assert.Equal(new Thickness(0, 0, 0, 1), panelBar.BorderThickness);
            Assert.Equal(56, panelBar.MinHeight);

            // No edge on a PageBar, so its edge colour does not show (ScreenHeader.Large keeps ScreenHeader's).
            Assert.Equal(Look(pageBar) with { Edge = null }, Look(screenLarge) with { Edge = null });
            Assert.Equal((Thickness)Resource(pageBar, "ScreenHeaderPadding"), pageBar.Padding);
            Assert.Equal(new Thickness(0), pageBar.BorderThickness);

            Assert.Equal(Look(groupBar), Look(workBand));
            Assert.Equal(Colour((IBrush)Resource(groupBar, "GroupRowBrush")), Colour(groupBar.Background));

            Assert.Equal(Look(accent), Look(groupHeading));
            Assert.Equal((Thickness)Resource(accent, "GroupHeadingEdgeThickness"), accent.BorderThickness);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Aliases_that_differ_keep_their_old_look_until_their_page_wave()
    {
        var section = Bar("SectionHeader");
        var screen = Bar("ScreenHeader");
        var list = Bar("ListHeader");
        var groupBar = Bar("GroupBar");
        var window = TestWindows.Show(new StackPanel { Children = { section, screen, list, groupBar } }, 800, 600);
        try
        {
            Assert.Equal((Thickness)Resource(section, "SectionHeaderPadding"), section.Padding);
            Assert.Equal(64, section.MinHeight);
            Assert.Equal(Colour((IBrush)Resource(section, "HeaderSurfaceBrush")), Colour(section.Background));

            Assert.Equal(Colour((IBrush)Resource(screen, "HeaderSurfaceBrush")), Colour(screen.Background));
            Assert.Equal((Thickness)Resource(screen, "PanelHeaderPadding"), screen.Padding);
            Assert.Equal(0, screen.MinHeight);

            Assert.Equal((Thickness)Resource(list, "SectionHeaderPadding"), list.Padding);
            Assert.Equal(Colour(groupBar.Background), Colour(list.Background));
            var listText = (TextBlock)list.Child!;
            var groupText = (TextBlock)groupBar.Child!;
            Assert.Equal((groupText.FontSize, groupText.FontWeight, Colour(groupText.Foreground)),
                (listText.FontSize, listText.FontWeight, Colour(listText.Foreground)));
            Assert.Equal(FontWeight.SemiBold, groupText.FontWeight);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_tools_bar_gives_its_buttons_the_toolbar_height_as_ToolbarBand_does()
    {
        var inBand = new Button { Content = "Data" };
        var inBar = new Button { Content = "Data" };
        var band = new Grid { Classes = { "ToolbarBand" }, Children = { inBand } };
        var bar = new Border { Classes = { "PanelBar", "Tools" }, Child = inBar };
        var window = TestWindows.Show(new StackPanel { Children = { band, bar } }, 800, 400);
        try
        {
            var height = (double)Resource(inBar, "ToolbarControlHeight");
            Assert.Equal(height, inBand.Height);
            Assert.Equal(height, inBar.Height);
        }
        finally
        {
            window.Close();
        }
    }
}
