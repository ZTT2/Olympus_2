using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Plan 6.10c's hit-tests and contrast (review finding 2 of 6B): in every workspace, state and size the shared Primary, Cancel, Preview
/// Image and ⋯ are on screen (not clipped or scrolled away) and take the click (the window's hit-test at their centre lands on them); at
/// most one Primary per panel; every text's contrast against what is actually behind it is at least 4.5:1 with the theme's brushes, dark
/// and light.
/// </summary>
public partial class StudyScreenLayoutTests
{
    /// <summary>WCAG 2.2 AA for body text (1.4.3): 4.5:1.</summary>
    private const double MinContrast = 4.5;

    /// <summary>The study's acquisition, running at Scatter (as the jobs report it), so Cancel is live.</summary>
    internal static SimulationJobInfo RunningJob(StudyScreenViewModel study) =>
        new(1, study.StudyUid!, study.Name, SimulationJobKind.Acquisition, SimulationJobState.Running, "scatter", 0.5, DateTime.UtcNow, null);

    /// <summary>
    /// The shared commands of the state (Primary while there is one, Cancel while a job runs, Preview Image in Draft, ⋯ always): at least
    /// one visible control of each is wholly on screen (inside the window and every scroll viewer around it) and the window's hit-test
    /// at its centre lands on it.
    /// </summary>
    internal static void AssertSharedCommandsTakeTheClick(StudyScreenView view, StudyScreenViewModel study, Window window, string where)
    {
        var shared = new List<(string Name, ICommand? Command, Button? Button)>
        {
            ("⋯", null, view.FindControl<Button>("MoreButton")),
        };
        if (study.HasPrimary) shared.Add(("the Primary " + study.PrimaryLabel, study.RunPrimaryCommand, null));
        if (study.ShowsJobStrip) shared.Add(("Cancel", study.CancelJobCommand, null));
        if (study.IsDraftStudy) shared.Add(("Preview Image", study.PreviewImageCommand, null));
        foreach (var (name, command, named) in shared)
        {
            var candidates = named is not null ? [named]
                : view.GetVisualDescendants().OfType<Button>().Where(b => ReferenceEquals(b.Command, command) && b.IsEffectivelyVisible).ToList();
            Assert.True(candidates.Count > 0, $"{where}: {name} has no visible control");
            var reasons = candidates.Select(b => WhyNotClickable(b, window)).ToList();
            Assert.True(reasons.Any(r => r is null), $"{where}: {name} does not take the click: " + string.Join("; ", reasons));
        }
    }

    /// <summary>
    /// Null when <paramref name="button"/> is wholly on screen and the hit-test at its centre lands on it; otherwise why not. With
    /// <paramref name="requireEnabled"/> false a disabled button only has to be wholly on screen (the hit-test passes over it).
    /// </summary>
    internal static string? WhyNotClickable(Button button, Window window, bool requireEnabled = true)
    {
        if (!button.IsEffectivelyVisible) return $"{button.Name} is hidden";
        if (requireEnabled && !button.IsEffectivelyEnabled) return $"{button.Name} is disabled";
        var rect = BoundsIn(button, window);
        var shown = OnScreen(button, window);
        if (rect.Width < 1 || rect.Height < 1) return $"{button.Name} has no size";
        if (shown.Width < rect.Width - 0.5 || shown.Height < rect.Height - 0.5)
            return $"{button.Name} is cut: {shown.Width:0} × {shown.Height:0} of {rect.Width:0} × {rect.Height:0} on screen (at {rect}; window "
                + $"{window.Bounds.Size}; scroll viewers " + string.Join(", ", button.GetVisualAncestors().OfType<ScrollViewer>()
                    .Select(sv => $"{sv.Name} {new Rect(sv.TranslatePoint(default, window)!.Value, sv.Viewport)} offset {sv.Offset}")) + ")";
        if (!button.IsEffectivelyEnabled) return null;
        var hit = window.InputHitTest(rect.Center) as Visual;
        if (hit is null) return $"{button.Name}: nothing at its centre";
        return ReferenceEquals(hit, button) || button.IsVisualAncestorOf(hit) ? null
            : $"{button.Name} at {rect}: the click lands on {hit.GetType().Name} {(hit as StyledElement)?.Name} at {BoundsIn((Control)hit, window)} in "
                + string.Join(" < ", hit.GetVisualAncestors().OfType<Control>().Where(c => !string.IsNullOrEmpty(c.Name)).Take(4).Select(c => c.Name));
    }

    /// <summary>At most one visible Primary in each panel (the header, each side panel or cell, each dialog-like surface).</summary>
    private static void AssertAtMostOnePrimaryPerPanel(Window window, string where)
    {
        var primaries = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("Primary")
            && b.FindAncestorOfType<DicomViewerView>() is null).ToList();
        foreach (var group in primaries.GroupBy(PanelOf))
            Assert.True(group.Count() <= 1, $"{where}: {group.Count()} Primary buttons in {group.Key.GetType().Name} {group.Key.Name}: "
                + string.Join(", ", group.Select(b => b.Name)));
        // the study screen's header and its workspace together: the one Primary of the study
        Assert.True(primaries.Count(b => b.FindAncestorOfType<StudyScreenView>() is not null) <= 1,
            $"{where}: more than one Primary on the study screen: " + string.Join(", ", primaries.Select(b => b.Name)));
    }

    /// <summary>The panel a control sits in: the nearest panel surface (a Border.Panel or Callout) or user control around it.</summary>
    private static Visual PanelOf(Control control) =>
        control.GetVisualAncestors().FirstOrDefault(a => a is UserControl || a is Border b && (b.Classes.Contains("Panel") || b.Classes.Contains("Callout")))
        ?? (Visual?)TopLevel.GetTopLevel(control) ?? control;

    public static TheoryData<SimulationLayout, SimulatedStudyState, string> ContrastCases()
    {
        var data = new TheoryData<SimulationLayout, SimulatedStudyState, string>();
        foreach (var layout in LayoutParityTests.BuiltLayouts)
        foreach (var state in Enum.GetValues<SimulatedStudyState>())
        foreach (var theme in new[] { "Dark", "Light" })
            data.Add(layout, state, theme);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(ContrastCases))]
    public async Task Every_text_has_at_least_4_5_to_1_contrast_against_its_background(SimulationLayout layout, SimulatedStudyState state, string theme)
    {
        using var db = TestDatabase.Create();
        var (study, view, window) = Open(layout, state, 1366, 768, theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark);
        using (study)
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            if (state == SimulatedStudyState.Running) study.Job = RunningJob(study);
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
            var failures = new List<string>();
            foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)
                         && t.Bounds.Width > 0 && t.IsEffectivelyEnabled && t.FindAncestorOfType<DicomViewerView>() is null))
            {
                // an empty box's placeholder is the shared text box theme's (app-wide, not this screen's: Later in the review report)
                if (text.TemplatedParent is TextBox box && text.Text == box.PlaceholderText) continue;
                if (Contrast(text) is not { } ratio) continue;
                if (ratio < MinContrast - 0.005) failures.Add($"\"{Short(text.Text!)}\" {ratio:0.00}:1");
            }
            Assert.True(failures.Count == 0, $"{layout} {state} {theme}: {failures.Count} text(s) under {MinContrast}:1: " + string.Join("; ", failures.Distinct().Take(12)));
        }
        finally { window.Close(); }
    }

    private static string Short(string text) => text.Length <= 40 ? text : text[..40] + "…";

    /// <summary>
    /// The contrast of <paramref name="text"/>'s colour (its foreground, with the opacity of everything above the background) against the
    /// background it is drawn on (the semi-transparent fills above the first opaque one composited over it); null when a brush is not a
    /// solid colour (a gradient or an image).
    /// </summary>
    internal static double? Contrast(TextBlock text)
    {
        if (text.Foreground is not ISolidColorBrush fore) return null;
        var opacity = fore.Opacity;
        var layers = new List<Color>();
        Color? floor = null;
        for (Visual? v = text; v is not null; v = v.GetVisualParent())
        {
            if (!ReferenceEquals(v, text) && BackgroundOf(v) is { } brush)
            {
                if (brush is not ISolidColorBrush solid) return null;
                var c = WithAlpha(solid.Color, solid.Color.A / 255.0 * solid.Opacity * v.Opacity);
                if (c.A >= 254) { floor = c; break; }
                if (c.A > 0) layers.Add(c);
            }
            if (floor is null) opacity *= v.Opacity;
        }
        if (floor is not { } background) return null;
        for (var i = layers.Count - 1; i >= 0; i--) background = Over(layers[i], background);
        var colour = Over(WithAlpha(fore.Color, fore.Color.A / 255.0 * opacity), background);
        var (l1, l2) = (Luminance(colour), Luminance(background));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static IBrush? BackgroundOf(Visual v) => v switch
    {
        Panel p => p.Background,
        Border b => b.Background,
        ContentPresenter c => c.Background,
        TemplatedControl t => t.Background,
        TextPresenter => null,
        _ => null,
    };

    private static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);

    /// <summary><paramref name="top"/> composited over an opaque <paramref name="bottom"/>.</summary>
    private static Color Over(Color top, Color bottom)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte b) => (byte)Math.Round(t * a + b * (1 - a));
        return Color.FromRgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
    }

    /// <summary>WCAG relative luminance of an sRGB colour.</summary>
    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
