using System.Text.RegularExpressions;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     Keeps the list pages on the shared layout conventions (CODEBASE.md §14.1 "Page layout") by reading their
///     markup: the patterns below are the ones the pages had drifted into before the layout consistency pass.
/// </summary>
public class PageLayoutGuardTests
{
    public static TheoryData<string> Pages => new()
    {
        "EquipmentManagerView", "ClientReportViewerView", "ShieldingView", "DosimetryView", "TestEquipmentView",
        "QualityControlView", "ResourceView", "FollowUpsView",
        // the open-site band the Equipment Manager and the Client Report Viewer share (WP-65)
        "Shared/OpenSiteBand",
        // the Simulation page (6.10c): its tabs, the study screen and the four workspaces
        "Simulation/SimulationView", "Simulation/StudiesTabView", "Simulation/PhantomsTabView", "Simulation/SimulatedUnitsTabView",
        "Simulation/StudyScreenView", "Simulation/Workspaces/RibbonWorkspaceView", "Simulation/Workspaces/PipelineWorkspaceView",
        "Simulation/Workspaces/InstrumentWorkspaceView", "Simulation/Workspaces/NotebookWorkspaceView"
    };

    private static string Markup(string page)
    {
        return File.ReadAllText(Path.Combine(RepoRoot.Find(), "Views", page + ".axaml"));
    }

    /// <summary>Every element (one tag, which may span lines) of the page's markup.</summary>
    private static IEnumerable<string> Tags(string markup) => Regex.Matches(markup, "<[A-Za-z][^>]*>").Select(m => m.Value);

    [Theory]
    [MemberData(nameof(Pages))]
    public void An_empty_or_nothing_selected_area_is_an_EmptyState_not_a_bare_centred_hint(string page)
    {
        var bare = Tags(Markup(page)).Where(tag => tag.StartsWith("<TextBlock", StringComparison.Ordinal)
                                                   && tag.Contains("Classes=\"Hint\"")
                                                   && tag.Contains("HorizontalAlignment=\"Center\"")
                                                   && tag.Contains("VerticalAlignment=\"Center\""));
        Assert.Empty(bare);
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Filter_boxes_use_the_shared_search_icon(string page)
    {
        var markup = Markup(page);
        Assert.DoesNotContain("<PathIcon", markup);
        Assert.DoesNotContain("Icons.Search", markup);
        // A search icon inside a text box is the SearchIcon (Styles/Controls.axaml gives it its inset), without a margin of its own.
        var searchIcons = Tags(markup).Where(tag => tag.StartsWith("<LucideIcon", StringComparison.Ordinal) && tag.Contains("Kind=\"Search\"")
                                                    && tag.Contains("SearchIcon"));
        Assert.All(searchIcons, tag => Assert.DoesNotContain("Margin=", tag));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void A_double_click_on_a_list_goes_through_ListShortcuts(string page) =>
        Assert.DoesNotContain("DoubleTapped=", Markup(page));

    [Theory]
    [MemberData(nameof(Pages))]
    public void Notes_boxes_are_Callouts_not_padded_photo_frames(string page)
    {
        var padded = Tags(Markup(page)).Where(tag => tag.Contains("Classes=\"PhotoFrame\"") && tag.Contains("Padding="));
        Assert.Empty(padded);
    }
}
