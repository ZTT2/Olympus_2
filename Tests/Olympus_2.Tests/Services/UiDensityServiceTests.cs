using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Services;

/// <summary>The Density (Settings › Appearance › Density): Compact only makes the listed size tokens smaller.</summary>
public class UiDensityServiceTests
{
    [Theory]
    [InlineData(null, "Comfortable")]
    [InlineData(" compact ", "Compact")]
    [InlineData("Dense", "Comfortable")]
    public void Unknown_densities_fall_back_to_comfortable(string? input, string expected) =>
        Assert.Equal(expected, UiDensityService.Normalize(input));

    [AvaloniaFact]
    public void Compact_makes_each_of_its_tokens_smaller_and_comfortable_puts_them_back()
    {
        var probe = new Border();
        var window = new Window { Width = 400, Height = 300, Content = probe };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        object Find(string key)
        {
            Assert.True(probe.TryFindResource(key, probe.ActualThemeVariant, out var value), $"{key} not found");
            return value!;
        }

        static double Size(object value) => value switch
        {
            double d => d,
            Thickness t => t.Left + t.Top + t.Right + t.Bottom,
            _ => throw new Xunit.Sdk.XunitException($"unexpected token type {value.GetType().Name}")
        };

        try
        {
            UiDensityService.Apply("Comfortable");
            var comfortable = UiDensityService.CompactTokens.Keys.ToDictionary(k => k, Find);
            UiDensityService.Apply("Compact");
            Dispatcher.UIThread.RunJobs();
            foreach (var (key, value) in comfortable)
            {
                var compact = Find(key);
                Assert.Equal(value.GetType(), compact.GetType());
                Assert.True(Size(compact) < Size(value), $"{key}: Compact {compact} is not smaller than {value}");
                Assert.True(Size(compact) >= Size(value) * 0.5, $"{key}: Compact {compact} is less than half of {value}");
            }

            UiDensityService.Apply("Comfortable");
            Dispatcher.UIThread.RunJobs();
            foreach (var (key, value) in comfortable) Assert.Equal(value, Find(key));
        }
        finally
        {
            UiDensityService.Apply(UiScaleService.Settings.Density);
            window.Close();
        }
    }

    /// <summary>
    ///     G7: Compact only shrinks. On every page it cuts off no more text than Comfortable does, and leaves no
    ///     button or field too low to hit.
    /// </summary>
    [AvaloniaFact]
    public void Compact_cuts_off_no_text_and_keeps_controls_large_enough_on_every_page()
    {
        const double minimumHeight = 28;   // reference canvas px: about 17 px on a laptop at 0.6 scale
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        DemoDataService.Add(new DateTime(2026, 11, 6));
        var failures = new List<string>();
        try
        {
            foreach (var (name, page) in RedesignScreenshotTests.Pages())
            {
                UiDensityService.Apply("Comfortable");
                var (cutBefore, lowBefore) = Measure(page());
                UiDensityService.Apply("Compact");
                var (cutAfter, low) = Measure(page());
                if (cutAfter > cutBefore) failures.Add($"{name}: {cutAfter} text blocks cut off, {cutBefore} in Comfortable");
                // Controls that are small by design (a 24 px icon button) are small in Comfortable too: Compact must add none.
                if (low.Count > lowBefore.Count) failures.Add($"{name}: lower than {minimumHeight}: {string.Join(", ", low.Distinct().Take(4))} ({lowBefore.Count} in Comfortable)");
            }
        }
        finally
        {
            UiDensityService.Apply(UiScaleService.Settings.Density);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        static (int Cut, List<string> Low) Measure(Control content)
        {
            var window = new Window { Width = 1920, Height = 1080, Content = content };
            window.Show();
            for (var i = 0; i < 6; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(120);
            }

            Dispatcher.UIThread.RunJobs();
            var visuals = window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
            var cut = visuals.OfType<TextBlock>().Count(t => t.Bounds.Height > 0 && t.DesiredSize.Height > t.Bounds.Height + t.Margin.Top + t.Margin.Bottom + 0.5);
            // A scrollbar's or a number box's own repeat buttons are parts of another control, not something to hit on their own.
            var low = visuals.Where(c => c is (Button and not RepeatButton) or TextBox or ComboBox)
                .Where(c => c.Bounds.Height > 0 && c.Bounds.Height < minimumHeight)
                .Select(c => $"{c.GetType().Name} {c.Bounds.Height:F0}").ToList();
            window.Close();
            return (cut, low);
        }
    }
}
