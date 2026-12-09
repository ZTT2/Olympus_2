using System.Text.RegularExpressions;
using Avalonia;
using Olympus_2.Models;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels.Tour;
using Olympus_2.Views;

namespace Olympus_2.Tests.Tour;

/// <summary>The first-run tour's catalogue: every target is a named control of its view, and each account gets its tour.</summary>
public class TourStepsTests
{
    public static TheoryData<string, string> Targets()
    {
        var data = new TheoryData<string, string>();
        foreach (var step in TourSteps.Physicist.Concat(TourSteps.Client)) data.Add(step.View, step.Target);
        return data;
    }

    [Theory]
    [MemberData(nameof(Targets))]
    public void Every_target_names_a_control_in_its_view(string view, string target)
    {
        var path = Path.Combine(RepoRoot.Find(), "Views", view + ".axaml");
        Assert.True(File.Exists(path), $"{view}.axaml was not found");
        var markup = File.ReadAllText(path);
        Assert.True(Regex.IsMatch(markup, $"""(?<=\s)(x:)?Name="{Regex.Escape(target)}"(?=\s|/|>)"""),
            $"{view}.axaml has no control named {target}");
    }

    [Fact]
    public void The_physicist_tour_has_7_to_9_steps_and_the_client_tour_3()
    {
        Assert.InRange(TourSteps.Physicist.Count, 7, 9);
        Assert.Equal(3, TourSteps.Client.Count);
        Assert.Equal(TourSteps.Physicist.Count, TourSteps.Physicist.Select(s => s.Target).Distinct().Count());
        // The first step opens the start page, so a tour taken again from Settings starts in the right place.
        Assert.NotNull(TourSteps.Physicist[0].Page);
        Assert.NotNull(TourSteps.Client[0].Page);
    }

    [Fact]
    public void Each_account_gets_its_tour()
    {
        Assert.Same(TourSteps.Physicist, TourSteps.For(new User { UserId = 1, AccessLevel = AccessLevels.Administrator }));
        Assert.Same(TourSteps.Physicist, TourSteps.For(new User { UserId = 2, AccessLevel = AccessLevels.Physicist }));
        Assert.Same(TourSteps.Client, TourSteps.For(new User { UserId = 3, AccessLevel = AccessLevels.Client }));
        Assert.Empty(TourSteps.For(new User { UserId = 4, AccessLevel = AccessLevels.Trainee }));
        Assert.Empty(TourSteps.For(null));
    }

    [Fact]
    public void The_callout_goes_right_of_the_target_then_below_then_above_and_stays_inside()
    {
        var card = new Size(400, 200);
        var area = new Size(1600, 900);

        Assert.Equal((112.0, 100.0), TourLayerView.CalloutPosition(new Rect(0, 100, 100, 40), card, area, 12));
        // No room at the right: below, kept inside the window.
        Assert.Equal((1188.0, 152.0), TourLayerView.CalloutPosition(new Rect(1400, 100, 180, 40), card, area, 12));
        // No room at the right or below: above.
        Assert.Equal((1188.0, 588.0), TourLayerView.CalloutPosition(new Rect(1400, 800, 180, 40), card, area, 12));
        // A target near the bottom keeps the card inside the window.
        Assert.Equal((112.0, 688.0), TourLayerView.CalloutPosition(new Rect(0, 850, 100, 40), card, area, 12));
    }
}
