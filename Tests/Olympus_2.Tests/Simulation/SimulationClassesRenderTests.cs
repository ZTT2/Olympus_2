using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The Simulation classes and controls of step 6.0b, each rendered headless in dark and light: no text under Caption 16,
/// labels that wrap instead of trimming, nothing animated, and the stage stepper announcing stage changes only.
/// </summary>
public class SimulationClassesRenderTests
{
    private const double Caption = 16;
    private const string LongLabel = "A label much longer than its segment so that it has to wrap to a second line";

    public static TheoryData<string, string> Samples()
    {
        var data = new TheoryData<string, string>();
        foreach (var sample in new[] { "Segmented", "StageStepper", "RecipeLine", "JobsIndicator", "WorklistRow", "ColourBar", "SimulatedChip" })
        foreach (var variant in new[] { "Dark", "Light" })
            data.Add(sample, variant);
        return data;
    }

    private static Control Build(string sample) => sample switch
    {
        "Segmented" => new Border
        {
            Classes = { "Segmented" },
            Child = new StackPanel
            {
                Children =
                {
                    new RadioButton { Classes = { "Segment" }, GroupName = "quality", Content = "Preview", IsChecked = true },
                    new RadioButton { Classes = { "Segment" }, GroupName = "quality", Content = new TextBlock { Text = LongLabel }, Width = 160 },
                }
            }
        },
        "StageStepper" => new StageStepper { Steps = Steps(42), Width = 360 },
        "RecipeLine" => new ItemsControl
        {
            Classes = { "RecipeLine" }, Width = 360,
            ItemsSource = new[] { "ACR CT 464 (simulated)", "Generic 64-slice CT", "120 kV", "200 mAs", "Realistic" },
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((text, _) => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Classes = { "RecipeSeparator" }, Text = "·" },
                    new Button { Classes = { "Ghost", "RecipePart" }, Content = new TextBlock { Text = text } },
                }
            }),
        },
        "JobsIndicator" => new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new Button { Classes = { "JobsIndicator" }, Content = Indicator() },
                new Button { Classes = { "JobsIndicator", "Compact" }, Content = Indicator() },
            }
        },
        "WorklistRow" => new Border
        {
            Classes = { "WorklistRow" }, Width = 420,
            Child = new Grid
            {
                ColumnDefinitions = ColumnDefinitions.Parse("Auto,*"),
                Children =
                {
                    new Border { Classes = { "WorklistThumbnail" } },
                    new StackPanel
                    {
                        [Grid.ColumnProperty] = 1,
                        Children =
                        {
                            new TextBlock { Classes = { "ItemTitle" }, Text = LongLabel },
                            new TextBlock { Classes = { "Secondary" }, Text = "ACR CT 464 · Generic 64-slice CT" },
                        }
                    },
                }
            }
        },
        "ColourBar" => new ColourBar { LowLabel = "−50 HU", MidLabel = "0", HighLabel = "+50 HU", Width = 300 },
        "SimulatedChip" => new Border
        {
            Classes = { "StatusBadge", "Info" },
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { new LucideIcon { Kind = LucideIconKind.FlaskConical }, new TextBlock { Text = "SIMULATED" } }
            }
        },
        _ => throw new ArgumentOutOfRangeException(nameof(sample), sample, null)
    };

    private static StackPanel Indicator() => new()
    {
        Classes = { "ButtonContent" },
        Children = { new LucideIcon { Kind = LucideIconKind.FlaskConical }, new TextBlock { Text = "Simulation 42 %" } }
    };

    private static IReadOnlyList<StageStep> Steps(int percent) =>
    [
        new("Rasterise", StageStepState.Done), new("Primary", StageStepState.Done),
        new("Scatter", StageStepState.Running, percent), new("Reconstruct", StageStepState.Pending),
    ];

    private static Window Show(Control content, string variant)
    {
        var window = new Window
        {
            Width = 800, Height = 400, Content = content,
            RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light,
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Color Token(Control control, string key)
    {
        Assert.True(control.TryFindResource(key, control.ActualThemeVariant, out var value), $"{key} not found");
        return value switch { Color c => c, ISolidColorBrush b => b.Color, _ => throw new InvalidOperationException(key) };
    }

    [AvaloniaTheory]
    [MemberData(nameof(Samples))]
    public void Each_class_renders_with_no_text_under_caption_and_no_trimmed_text(string sample, string variant)
    {
        var control = Build(sample);
        var window = Show(control, variant);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            var texts = control.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            Assert.NotEmpty(texts);
            Assert.All(texts, t => Assert.True(t.FontSize >= Caption, $"{sample}: '{t.Text}' is {t.FontSize} px"));
            Assert.All(texts, t => Assert.Equal(TextTrimming.None, t.TextTrimming));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void A_long_segment_label_wraps_to_a_second_line_and_the_checked_segment_takes_the_accent(string variant)
    {
        var control = (Border)Build("Segmented");
        var window = Show(control, variant);
        try
        {
            var segments = control.GetVisualDescendants().OfType<RadioButton>().ToList();
            var label = segments[1].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == LongLabel);
            Assert.Equal(TextWrapping.Wrap, label.TextWrapping);
            Assert.True(label.Bounds.Height > 1.5 * label.FontSize * 1.1, $"one line only: {label.Bounds.Height}");
            Assert.Equal(Token(control, "AccentColor20"), (segments[0].Background as ISolidColorBrush)?.Color);
            Assert.Equal(Token(control, "AccentColor"), (segments[0].BorderBrush as ISolidColorBrush)?.Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_compact_jobs_indicator_is_its_icon_and_the_full_one_shows_its_text()
    {
        var panel = (StackPanel)Build("JobsIndicator");
        var window = Show(panel, "Dark");
        try
        {
            var buttons = panel.Children.OfType<Button>().ToList();
            Assert.True(buttons[0].GetVisualDescendants().OfType<TextBlock>().Single().IsEffectivelyVisible);
            Assert.False(buttons[1].GetVisualDescendants().OfType<TextBlock>().Single().IsEffectivelyVisible);
            Assert.True(buttons[1].GetVisualDescendants().OfType<LucideIcon>().Single().IsEffectivelyVisible);
            Assert.Equal(Token(panel, "InfoBackgroundColor"), (buttons[0].Background as ISolidColorBrush)?.Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void The_colour_bar_draws_the_theme_diverging_colours(string variant)
    {
        var bar = (ColourBar)Build("ColourBar");
        var window = Show(bar, variant);
        try
        {
            var stops = bar.Gradient!.GradientStops;
            Assert.Equal([Token(bar, ColourBar.LowKey), Token(bar, ColourBar.MidKey), Token(bar, ColourBar.HighKey)], stops.Select(s => s.Color));
            Assert.Equal([0.0, 0.5, 1.0], stops.Select(s => s.Offset));
            Assert.Contains("−50 HU", AutomationProperties.GetName(bar));

            // A theme change redraws the strip.
            window.RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Light : ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Token(bar, ColourBar.LowKey), bar.Gradient!.GradientStops[0].Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_stage_stepper_announces_a_new_stage_but_not_a_new_percent()
    {
        var stepper = new StageStepper { Steps = Steps(10) };
        var window = Show(stepper, "Dark");
        try
        {
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(stepper));
            var first = AutomationProperties.GetName(stepper);
            Assert.Equal("Scatter, stage 3 of 4", first);

            stepper.Steps = Steps(55);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(first, AutomationProperties.GetName(stepper));
            Assert.Contains(stepper.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Scatter 55 %");

            stepper.Steps =
            [
                new("Rasterise", StageStepState.Done), new("Primary", StageStepState.Done),
                new("Scatter", StageStepState.Done), new("Reconstruct", StageStepState.Running, 0),
            ];
            Assert.Equal("Reconstruct, stage 4 of 4", AutomationProperties.GetName(stepper));
            Dispatcher.UIThread.RunJobs();

            // The stages themselves are not read out one by one (only the stepper's name is a live region).
            Assert.All(stepper.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("StageStep")),
                p => Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(p)));
            // The first stage has no chevron before it; the others do.
            var separators = stepper.GetVisualDescendants().OfType<LucideIcon>().Where(i => i.Classes.Contains("StageSeparator")).ToList();
            Assert.Equal([false, true, true, true], separators.Select(s => s.IsEffectivelyVisible));
        }
        finally { window.Close(); }
    }

    [Fact]
    public void The_stage_stepper_says_when_every_stage_is_done_or_where_it_stopped()
    {
        Assert.Equal("All 2 stages done", StageStepper.AnnouncementFor([new("A", StageStepState.Done), new("B", StageStepState.Done)]));
        Assert.Equal("Stopped at B, stage 2 of 2", StageStepper.AnnouncementFor([new("A", StageStepState.Done), new("B", StageStepState.Failed)]));
        Assert.Equal("Waiting for A, stage 1 of 2", StageStepper.AnnouncementFor([new("A", StageStepState.Pending), new("B", StageStepState.Pending)]));
        Assert.Equal(string.Empty, StageStepper.AnnouncementFor([]));
        Assert.Equal("Scatter 42 %", new StageStep("Scatter", StageStepState.Running, 42).Text);
        Assert.Equal("Scatter", new StageStep("Scatter", StageStepState.Pending, 42).Text);
    }

    [AvaloniaFact]
    public void No_simulation_style_animates()
    {
        string[] markers = ["StageStep", "Segment", "RecipeLine", "RecipePart", "JobsIndicator", "Worklist", "ColourBar", "StatusBadge.Info"];
        var found = 0;
        void Walk(IEnumerable<IStyle> styles)
        {
            foreach (var style in styles)
            {
                if (style is Style s && s.Selector?.ToString() is { } selector && markers.Any(m => selector.Contains(m, StringComparison.Ordinal)))
                {
                    found++;
                    Assert.True(s.Animations.Count == 0, $"{selector} animates");
                }
                if (style is Styles group) Walk(group);
                else if (style is Avalonia.Markup.Xaml.Styling.StyleInclude { Loaded: { } loaded }) Walk([loaded]);
                else if (style is Style withChildren) Walk(withChildren.Children);
            }
        }
        Walk(Application.Current!.Styles);
        Assert.True(found >= 10, $"only {found} simulation styles found");
    }
}
