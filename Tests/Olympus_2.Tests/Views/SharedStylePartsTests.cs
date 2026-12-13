using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Services;
using Olympus_2.Tests.Services;
using Olympus_2.Tests.TestSupport;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     FND-02 (UI/UX unification): the shared parts in Styles/Controls.axaml that every page uses: the type ramp and
///     its old names, the five button roles, the one underline tab style with count pills, and the status pill's five
///     tones with their old names.
/// </summary>
public class SharedStylePartsTests
{
    private static Window Show(Control content) => TestWindows.Show(content, 800, 400);

    private static Color Token(Control control, string key)
    {
        Assert.True(control.TryFindResource(key, control.ActualThemeVariant, out var value), $"{key} not found");
        return ((ISolidColorBrush)value!).Color;
    }

    private static double Size(Control control, string key)
    {
        Assert.True(control.TryFindResource(key, control.ActualThemeVariant, out var value), $"{key} not found");
        return (double)value!;
    }

    private static Color? Colour(IBrush? brush) => (brush as ISolidColorBrush)?.Color;

    private static ContentPresenter Label(Button button, string text) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().Single(p => Equals(p.Content, text));

    // ===== Type ramp =====

    [AvaloniaFact]
    public void Old_text_names_draw_the_same_as_the_ramp_names_and_FormLabel_has_a_style()
    {
        TextBlock Text(string classes) => new() { Text = "Text", Classes = { classes } };
        var item = Text("ItemTitle");
        var row = Text("RowTitle");
        var hint = Text("Hint");
        var caption = Text("Caption");
        var secondary = Text("Secondary");
        var field = Text("FieldLabel");
        var form = Text("FormLabel");
        var window = Show(new StackPanel { Children = { item, row, hint, caption, secondary, field, form } });
        try
        {
            Assert.Equal((item.FontSize, item.FontWeight, Colour(item.Foreground)), (row.FontSize, row.FontWeight, Colour(row.Foreground)));
            Assert.Equal((hint.FontSize, Colour(hint.Foreground)), (caption.FontSize, Colour(caption.Foreground)));
            Assert.Equal(Size(hint, "FontSizeCaption"), caption.FontSize);
            Assert.Equal((secondary.FontSize, Colour(secondary.Foreground)), (field.FontSize, Colour(field.Foreground)));

            Assert.Equal(Size(form, "FontSizeSmall"), form.FontSize);
            Assert.Equal(FontWeight.Medium, form.FontWeight);
            Assert.Equal(Token(form, "ForegroundColor"), Colour(form.Foreground));
        }
        finally
        {
            window.Close();
        }
    }

    // ===== Buttons =====

    [AvaloniaFact]
    public void Secondary_button_draws_exactly_as_Outline()
    {
        var secondary = new Button { Classes = { "Secondary" }, Content = "Export" };
        var outline = new Button { Classes = { "Outline" }, Content = "Import" };
        var window = Show(new Border { Classes = { "Panel" }, Child = new StackPanel { Children = { secondary, outline } } });
        try
        {
            Assert.Equal(Colour(outline.Background), Colour(secondary.Background));
            Assert.Equal(Colour(outline.BorderBrush), Colour(secondary.BorderBrush));
            Assert.Equal(outline.BorderThickness, secondary.BorderThickness);
            Assert.Equal(outline.FontSize, secondary.FontSize);
            Assert.Equal(outline.Height, secondary.Height);
            Assert.Equal(Colour(Label(outline, "Import").Foreground), Colour(Label(secondary, "Export").Foreground));
            Assert.Equal(Token(secondary, "ForegroundColor"), Colour(Label(secondary, "Export").Foreground));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Link_button_is_accent_text_with_no_face_edge_or_padding()
    {
        var link = new Button { Classes = { "Link" }, Content = "Open in Site Workspace" };
        var window = Show(new Border { Classes = { "Panel" }, Child = link });
        try
        {
            Assert.Equal(Colors.Transparent, Colour(link.Background));
            Assert.Equal(default, link.BorderThickness);
            Assert.Equal(default, link.Padding);
            Assert.Equal(Token(link, "AccentColor"), Colour(Label(link, "Open in Site Workspace").Foreground));
            Assert.True(link.Bounds.Height < 40, $"A link is one line of text high, not a button: {link.Bounds.Height}");
        }
        finally
        {
            window.Close();
        }
    }

    // ===== Tabs =====

    private static TabControl Tabs(string? classes)
    {
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "Overview", Content = new TextBlock { Text = "a" } },
                new TabItem
                {
                    Header = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4,
                        Children = { new TextBlock { Text = "Units" }, new Border { Classes = { "TabCount" }, Child = new TextBlock { Text = "13" } } }
                    },
                    Content = new TextBlock { Text = "b" }
                },
                new TabItem { Header = "Tests", Content = new TextBlock { Text = "c" } },
            },
            SelectedIndex = 0,
        };
        if (classes is not null) tabs.Classes.Add(classes);
        return tabs;
    }

    private static Border Part(Visual visual, string name) =>
        visual.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);

    [AvaloniaTheory]
    [InlineData("Tabs")]
    [InlineData("SubTabs")]
    [InlineData(null)]
    public void Every_tab_control_but_a_strip_has_the_one_underline_style(string? classes)
    {
        var tabs = Tabs(classes);
        var window = Show(new Border { Classes = { "Panel" }, Child = tabs });
        try
        {
            var items = tabs.Items.OfType<TabItem>().ToList();
            var selected = Part(items[0], "PART_TabUnderline");
            var other = Part(items[2], "PART_TabUnderline");

            Assert.Equal(Token(tabs, "AccentColor"), Colour(selected.BorderBrush));
            Assert.Equal(new Thickness(0, 0, 0, 2), selected.BorderThickness);
            Assert.Equal(Token(tabs, "ForegroundColor"), Colour(items[0].Foreground));
            Assert.Equal(Token(tabs, "MutedColor"), Colour(items[2].Foreground));
            Assert.True(Colour(other.BorderBrush) is not { A: > 0 }, "Only the selected tab is underlined");

            // ShadUI's sliding pill and its tray are gone; one divider runs under the strip.
            Assert.DoesNotContain(tabs.GetVisualDescendants().OfType<Border>(), b => b.Name == "PART_SelectionPill");
            Assert.Equal(new Thickness(0, 0, 0, 1), Part(tabs, "PART_TabStrip").BorderThickness);

            // The selected tab's count takes the accent tint; another tab's the raised surface.
            var count = items[1].GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("TabCount"));
            Assert.Equal(Token(tabs, "SurfaceRaisedColor"), Colour(count.Background));
            tabs.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Token(tabs, "AccentColor20"), Colour(count.Background));
            Assert.Equal(Token(tabs, "AccentColor"), Colour(Part(items[1], "PART_TabUnderline").BorderBrush));

            var content = tabs.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
            Assert.Contains("b", content);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Tabs_built_from_items_source_take_the_underline_style()
    {
        var tabs = new TabControl
        {
            Classes = { "Tabs" },
            ItemsSource = new ObservableCollection<string> { "Overview", "Units", "Tests" },
            SelectedIndex = 1,
        };
        var window = Show(new Border { Classes = { "Panel" }, Child = tabs });
        try
        {
            var containers = tabs.GetVisualDescendants().OfType<TabItem>().ToList();
            Assert.Equal(3, containers.Count);
            Assert.Equal(Token(tabs, "AccentColor"), Colour(Part(containers[1], "PART_TabUnderline").BorderBrush));
            Assert.Equal(Token(tabs, "MutedColor"), Colour(containers[0].Foreground));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_strip_inside_underline_tabs_keeps_its_own_look()
    {
        var strip = new TabControl
        {
            Classes = { "Strip" },
            Items = { new TabItem { Header = "One", Content = new TextBlock { Text = "x" } }, new TabItem { Header = "Two" } },
            SelectedIndex = 0,
        };
        var outer = new TabControl { Classes = { "Tabs" }, Items = { new TabItem { Header = "Outer", Content = strip } }, SelectedIndex = 0 };
        var window = Show(new Border { Classes = { "Panel" }, Child = outer });
        try
        {
            var inner = strip.Items.OfType<TabItem>().First();
            Assert.Contains(inner.GetVisualDescendants().OfType<Border>(), b => b.Name == "PART_TabBorder");
            Assert.DoesNotContain(inner.GetVisualDescendants().OfType<Border>(), b => b.Name == "PART_TabUnderline");
        }
        finally
        {
            window.Close();
        }
    }

    // ===== Status pill =====

    [AvaloniaTheory]
    [InlineData("Ok", "Pass", "Success")]
    [InlineData("Warn", "Warning", "Warning")]
    [InlineData("Bad", "Fail", "Error")]
    [InlineData("Info", "Info", "Info")]
    public void Pill_tones_take_the_status_pairs_and_the_old_names_draw_the_same(string tone, string oldName, string status)
    {
        Border Pill(params string[] classes)
        {
            var border = new Border { Child = new TextBlock { Text = "Due soon" } };
            border.Classes.AddRange(classes);
            return border;
        }

        var pill = Pill("Pill", tone);
        var badgeTone = Pill("StatusBadge", tone);
        var legacy = Pill("StatusBadge", oldName);
        // The soft pills: Off and Quiet colour coding (Balanced and Bold draw them solid, ColourCodingTests).
        using var quiet = ColourCodingTests.At(ColourCodingLevel.Quiet);
        var window = Show(new StackPanel { Children = { pill, badgeTone, legacy } });
        try
        {
            foreach (var border in new[] { pill, badgeTone, legacy })
            {
                Assert.Equal(Token(border, $"{status}BackgroundColor"), Colour(border.Background));
                Assert.Equal(Token(border, $"{status}ForegroundColor"), Colour(((TextBlock)border.Child!).Foreground));
                Assert.Equal(Size(border, "FontSizeSmall"), ((TextBlock)border.Child!).FontSize);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Neutral_pill_is_the_raised_surface()
    {
        var pill = new Border { Classes = { "Pill", "Neutral" }, Child = new TextBlock { Text = "Draft" } };
        // The soft pills: Off and Quiet colour coding (Balanced and Bold draw them solid, ColourCodingTests).
        using var quiet = ColourCodingTests.At(ColourCodingLevel.Quiet);
        var window = Show(pill);
        try
        {
            Assert.Equal(Token(pill, "SurfaceRaisedColor"), Colour(pill.Background));
            Assert.Equal(Token(pill, "ForegroundLeadColor"), Colour(((TextBlock)pill.Child!).Foreground));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void StatusPill_control_draws_its_tone_with_the_tone_icon_and_follows_a_change()
    {
        var pill = new StatusPill { Tone = StatusBadgeCell.Warn, Text = "Due soon" };
        // The soft pills: Off and Quiet colour coding (Balanced and Bold draw them solid, ColourCodingTests).
        using var quiet = ColourCodingTests.At(ColourCodingLevel.Quiet);
        var window = Show(pill);
        try
        {
            var root = pill.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_Root");
            var icon = pill.GetVisualDescendants().OfType<LucideIcon>().Single();
            Assert.Equal(Token(pill, "WarningBackgroundColor"), Colour(root.Background));
            Assert.True(icon.IsVisible);
            Assert.Equal(LucideIconKind.TriangleExclamationPoint, icon.Kind);

            pill.Tone = StatusBadgeCell.Info;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Token(pill, "InfoBackgroundColor"), Colour(root.Background));
            Assert.DoesNotContain(StatusBadgeCell.Warn, root.Classes);
            Assert.False(icon.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(StatusBadgeCell.Ok, StatusBadgeCell.Ok)]
    [InlineData(StatusBadgeCell.Warn, StatusBadgeCell.Warn)]
    [InlineData(StatusBadgeCell.Bad, StatusBadgeCell.Bad)]
    [InlineData(StatusBadgeCell.Info, StatusBadgeCell.Info)]
    [InlineData(StatusBadgeCell.Pass, StatusBadgeCell.Pass)]
    [InlineData("Unknown", StatusBadgeCell.Neutral)]
    [InlineData(null, StatusBadgeCell.Neutral)]
    public void Grid_cell_badges_accept_the_tones(string? kind, string expected)
    {
        Assert.Equal(expected, StatusBadgeCell.Normalize(kind));
    }

    /// <summary>
    ///     Eyeball check: set OLYMPUS_PAGE_PREVIEW to an output folder and run this test to save a .png of the shared
    ///     parts (type ramp, buttons, tabs, pills) in the Dark and Light themes. Skipped otherwise.
    /// </summary>
    [AvaloniaFact]
    public void Preview_png_of_shared_parts_for_eyeballing()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_PAGE_PREVIEW");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_PAGE_PREVIEW to an output folder to run this eyeball check.");
        Directory.CreateDirectory(folder);

        var current = UiScaleService.Settings.Theme;
        try
        {
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                var ramp = new StackPanel { Spacing = 6 };
                foreach (var role in new[] { "PageTitle", "PanelTitle", "ItemTitle", "Body", "FieldLabel", "Caption", "SectionLabel", "FormLabel" })
                    ramp.Children.Add(new TextBlock { Classes = { role }, Text = role == "SectionLabel" ? "SECTIONLABEL" : role });

                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                foreach (var role in new[] { "Primary", "Secondary", "Outline", "Ghost", "Destructive", "Link" })
                    buttons.Children.Add(new Button { Classes = { role }, Content = role, VerticalAlignment = VerticalAlignment.Center });

                var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                foreach (var (tone, text) in new[] { ("Ok", "In date"), ("Warn", "Due soon"), ("Bad", "Overdue"), ("Info", "Waiting"), ("Neutral", "Draft") })
                    pills.Children.Add(new StatusPill { Tone = tone, Text = text });

                var sheet = new StackPanel
                {
                    Spacing = 24,
                    Margin = new Thickness(24),
                    Children = { ramp, buttons, Tabs("Tabs"), Tabs(null), pills }
                };
                var window = new Window { Width = 1400, Height = 1100, Content = new Border { Classes = { "Panel" }, Child = sheet } };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame.Save(Path.Combine(folder, $"{theme} shared parts.png"), new PngBitmapEncoderOptions());
                window.Close();
            }
        }
        finally
        {
            ThemeService.Apply(current);
        }
    }
}
