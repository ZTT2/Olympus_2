using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The page header's scope picker (Dashboard: All sites / My units / a physicist) wears the header's light chip only while
/// closed. Its open list keeps the theme's solid popup and readable item text: before, the chip's see-through colour and the
/// header's white text reached the list, so the items could not be read over the header.
/// </summary>
public class HeaderScopeDropdownTests
{
    private static double Luminance(Color c)
    {
        static double Channel(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    [AvaloniaTheory]
    [InlineData("Light", ColourCodingLevel.Balanced)]
    [InlineData("Dark", ColourCodingLevel.Balanced)]
    [InlineData("Light", ColourCodingLevel.Bold)]
    [InlineData("Dark", ColourCodingLevel.Bold)]
    public void The_open_list_is_solid_with_readable_items(string variant, ColourCodingLevel level)
    {
        var before = ColourCodingService.Level;
        try
        {
            ThemeService.Apply(variant, "Olympus");
            var combo = new ComboBox { ItemsSource = new[] { "All sites", "My units", "Zack Thompson" }, SelectedIndex = 2 };
            var header = new PageHeader { Title = "Dashboard", Lead = "How your sites stand today", Scope = combo };
            ColourCoding.SetPage(header, "Dashboard");
            var window = new Window { Content = header, Width = 900, Height = 600 };
            window.Show();
            ColourCodingService.Apply(level);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("ccRich", window.Classes);

            // Closed: the chip and its text keep the header's colours
            Assert.True(header.TryFindResource("PageHueHeaderForegroundColor", window.ActualThemeVariant, out var headerInk));
            var shown = combo.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Zack Thompson");
            Assert.Equal(((ISolidColorBrush)headerInk!).Color, ((ISolidColorBrush)shown.Foreground!).Color);

            combo.IsDropDownOpen = true;
            for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();

            var popup = combo.GetVisualDescendants().OfType<Popup>().Single();
            var list = ((Visual)popup.Child!).GetVisualDescendants().OfType<Border>().First(b => b.Background is ISolidColorBrush);
            var surface = ((ISolidColorBrush)list.Background!).Color;
            Assert.Equal(255, surface.A);   // solid: the header does not show through

            var items = ((Visual)popup.Child!).GetVisualDescendants().OfType<ComboBoxItem>().ToList();
            Assert.Equal(3, items.Count);
            foreach (var item in items.Where(i => !i.IsSelected))
            {
                var text = item.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text is { Length: > 0 });
                var ink = ((ISolidColorBrush)text.Foreground!).Color;
                Assert.True(Contrast(ink, surface) >= 4.5, $"{text.Text}: {ink} on {surface} ({variant}, {level})");
            }
            window.Close();
        }
        finally
        {
            ColourCodingService.Apply(before);
            ThemeService.Apply("Dark", "Olympus");
        }
    }
}
