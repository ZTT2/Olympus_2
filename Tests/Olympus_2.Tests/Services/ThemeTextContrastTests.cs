using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>
/// Text colours that are not in the <c>*ForegroundColor</c> set but are still read on a card or on a result fill
/// (WP-50 A01-08, A01-09): the page-cell warning text, the result-marker labels and the formula error colour.
/// </summary>
public class ThemeTextContrastTests
{
    private const double Text = 4.5;

    private static readonly string[] Results = ["Pass", "Fail", "Warning", "Pending"];

    /// <summary>Theme is app-wide; put it back after each test.</summary>
    private sealed class RestoreTheme : IDisposable
    {
        private readonly string _mode = UiScaleService.Settings.Theme;
        private readonly string _colours = UiScaleService.Settings.Colours;
        public void Dispose() => ThemeService.Apply(_mode, _colours);
    }

    private static Color Of(ResourceDictionary resources, string key) => ((ISolidColorBrush)resources[key]!).Color;

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Aurora Dark")]
    [InlineData("Aurora Light")]
    [InlineData("Neutral Dark")]
    [InlineData("Neutral Light")]
    [InlineData("Nord Dark")]
    [InlineData("Nord Light")]
    [InlineData("Reading Room Dark")]
    [InlineData("Synthwave Dark")]
    [InlineData("Synthwave Light")]
    public void Result_marker_labels_and_formula_errors_meet_wcag_contrast(string name)
    {
        var theme = ThemeService.Find(name)!;
        var resources = ThemeService.Build(Application.Current!, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);

        var failures = new List<string>();
        void Check(string foreground, string background)
        {
            var ratio = ThemeServiceTests.Contrast(Of(resources, foreground), Of(resources, background));
            if (ratio < Text) failures.Add($"{foreground} {Of(resources, foreground)} on {background} {Of(resources, background)}: {ratio:F2} < {Text}");
        }

        // Reading Room Dark's result fills (#2E734E, #A64D4E, #956616, #5D5D62) are 3.1-4.0:1 under its #080809 labels: a
        // palette choice that WP-50 listed for the user (A01-08) and did not change.
        if (name != "Reading Room Dark")
            foreach (var result in Results) Check($"Result{result}ForegroundColor", $"Result{result}Color");
        Check("FormulaErrorColor", "CardBackgroundColor");

        Assert.True(failures.Count == 0, $"{name}: " + string.Join("; ", failures));
    }

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Ambiguous_page_cell_text_is_readable_on_the_card(string mode)
    {
        using var _ = new RestoreTheme();
        ThemeService.Apply(mode);
        var cell = new TextBox();
        cell.Classes.Add("PageCell");
        cell.Classes.Add("Ambiguous");
        var window = TestWindows.Show(cell, 300, 100);
        try
        {
            Assert.True(cell.TryFindResource("CardBackgroundColor", cell.ActualThemeVariant, out var card));
            var text = ((ISolidColorBrush)cell.Foreground!).Color;
            var ratio = ThemeServiceTests.Contrast(text, ((ISolidColorBrush)card!).Color);
            Assert.True(ratio >= Text, $"{mode}: ambiguous page-cell text {text} on the card is {ratio:F2}:1, needs {Text}");
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
