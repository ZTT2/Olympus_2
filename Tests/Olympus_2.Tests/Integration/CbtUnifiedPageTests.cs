using Avalonia.Headless.XUnit;
using Olympus_2.Models.Cbt;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The CBT page after the UI/UX unification (CBT-01..08): the filter bar's search, scope and kind chips and view switch, the
/// prebuilt search index, the Browse rail's counts, one selection model with its keys, and the rows' kind pills.
/// </summary>
public class CbtUnifiedPageTests
{
    private static int Section(string title, int? parent = null, string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Section, title));

    private static int Text(string title, int? parent, string body = "Some text.", string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Text, title, body));

    private static int Link(string title, int? parent, string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Link, title, Url: "https://example.com/page"));

    [AvaloniaFact]
    public void The_kind_chip_lists_one_kind_and_This_section_keeps_the_search_under_the_page()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        var mr = Section("MR");
        Text("CT noise", ct, "Noise and **dose** in CT.");
        Link("CT dose guide", ct);
        Text("MR noise", mr, "Noise in MR.");
        Text("Medical noise", null, "Noise.", CbtLibraries.Medical);

        using var page = new CbtViewModel();
        page.Navigate(CbtLibraries.Physics, ct);

        page.Filters.Chip(CbtViewModel.KindChip)!.Choose("Link");
        Assert.True(page.IsSearching);                                       // a kind alone lists that kind
        Assert.Equal("CT dose guide", Assert.Single(page.SearchResults).Title);

        page.Filters.Chip(CbtViewModel.KindChip)!.Choose(null);
        page.SearchText = "noise";
        Assert.Equal(3, page.SearchResults.Count);                             // both libraries
        page.Filters.Chip(CbtViewModel.ThisSectionChip)!.IsActive = true;
        Assert.Equal("CT noise", Assert.Single(page.SearchResults).Title);
        Assert.Equal("1 match", page.Filters.ResultText);

        page.SearchText = "dose";                                            // the index holds the text's plain words
        Assert.Contains(page.SearchResults, r => r.Title == "CT noise");

        page.ClearSearchCommand.Execute(null);
        Assert.False(page.IsSearching);
        Assert.True(page.ShowPage);
    }

    [Fact]
    public void The_index_holds_titles_plain_text_file_names_and_web_addresses()
    {
        var index = CbtViewModel.BuildIndex([
            new CbtNode(1, CbtLibraries.Physics, null, CbtKinds.Text, "Noise", "**Bold** words"),
            new CbtNode(2, CbtLibraries.Physics, null, CbtKinds.File, "Handout", FilePath: "cbt/handout-ct.pdf"),
            new CbtNode(3, CbtLibraries.Physics, null, CbtKinds.Link, "Guide", Url: "https://acr.org/ct")
        ]);
        Assert.Contains("Bold words", index[1]);
        Assert.DoesNotContain("**", index[1]);
        Assert.Contains("handout-ct.pdf", index[2]);
        Assert.Contains("acr.org", index[3]);
    }

    [AvaloniaFact]
    public void The_view_switch_and_the_Cards_flag_follow_each_other()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        using var page = new CbtViewModel();
        page.Navigate(CbtLibraries.Physics, null);
        page.IsCards = false;
        page.Filters.ViewMode = CbtViewModel.CardsMode;
        Assert.True(page.IsCards);
        page.IsCards = false;
        Assert.Equal(CbtViewModel.PageMode, page.Filters.ViewMode);
    }

    [AvaloniaFact]
    public void The_Browse_rail_counts_the_content_under_each_section_and_the_rail_is_kept_for_the_session()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        var dose = Section("Dose", ct);
        Text("Overview", ct);
        Text("CTDIvol", dose);
        Text("DLP", dose);
        Text("Welcome", null);

        using (var page = new CbtViewModel())
        {
            var physics = page.Outline[1];
            Assert.Equal(4, physics.ItemCount);                                // everything in the library
            Assert.Equal(3, physics.Children[0].ItemCount);                    // CT: its own text and the two under Dose
            Assert.Equal("2", physics.Children[0].Children[0].CountText);
            Assert.True(page.IsRailOpen);
            page.ToggleRailCommand.Execute(null);
        }

        using var again = new CbtViewModel();
        Assert.False(again.IsRailOpen);
        CbtViewModel.ResetLastLocation();
    }

    [AvaloniaFact]
    public void A_click_selects_in_both_views_and_the_keys_act_on_the_selected_row()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        var dose = Section("Dose", ct);
        Text("First", ct);
        Text("Second", ct);

        using var page = new CbtViewModel();
        page.IsCards = false;
        page.Navigate(CbtLibraries.Physics, ct);
        var section = page.Items[0];
        page.SelectCommand.Execute(section);
        Assert.True(section.IsSelected);
        Assert.Equal("CT", page.Title);                                      // a click selects, it does not open

        page.OpenSelectedCommand.Execute(null);                              // Enter or a double click opens
        Assert.Equal("Dose", page.Title);
        Assert.Equal(dose, page.SectionId);

        page.Navigate(CbtLibraries.Physics, ct);
        page.SelectCommand.Execute(page.Items.First(i => i.Title == "Second"));
        page.MoveSelectedUpCommand.Execute(null);                            // Alt+Shift+Up
        Assert.Equal(["Dose", "Second", "First"], page.Items.Select(i => i.Title));
        Assert.Equal("Second", page.Selected!.Title);                        // the moved row stays selected

        page.IsCards = true;
        var row = page.ContentRows.First(r => r.Title == "First");
        page.SelectCommand.Execute(row);
        Assert.Same(row, page.InspectedRow);                                 // in Cards the side panel shows the selected row
    }

    [AvaloniaFact]
    public void Add_is_offered_in_a_library_and_the_header_menu_offers_the_section_actions_on_a_section_page()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        using var page = new CbtViewModel();
        page.Navigate(null, null);
        Assert.False(page.ShowAddMenuCommand.CanExecute(null));
        Assert.False(page.CanEditSection);
        var asked = 0;
        page.AddMenuRequested += (_, _) => asked++;
        page.Navigate(CbtLibraries.Physics, ct);
        Assert.True(page.CanEditSection);
        page.ShowAddMenuCommand.Execute(null);                               // the Add button or Ctrl+N
        Assert.Equal(1, asked);
    }

    [AvaloniaFact]
    public async Task Pictures_wait_with_a_skeleton_until_their_block_comes_near_view()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.Picture, "Ring artefact", FilePath: "cbt/ring.png"));

        using var page = new CbtViewModel();
        page.IsCards = false;
        page.Navigate(CbtLibraries.Physics, ct);
        var picture = Assert.Single(page.Items);
        Assert.True(picture.IsWaiting);                                      // opening the page does not load it
        Assert.False(picture.PictureLoaded);

        await picture.LoadPictureAsync();                                    // what LoadWhenSeen starts when the block is near view
        Assert.False(picture.IsWaiting);
        Assert.True(picture.PictureUnavailable);                             // the file is not on this computer
    }

    [AvaloniaFact]
    public void Add_and_Edit_open_in_a_side_sheet_that_marks_changes_and_selects_the_saved_row()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        Text("Existing", ct);

        using var page = new CbtViewModel();
        page.IsCards = false;
        page.Navigate(CbtLibraries.Physics, ct);
        page.AddCommand.Execute(CbtKinds.Link);
        var editor = Assert.IsType<CbtItemEditorViewModel>(page.Sheet.Editor);
        Assert.True(page.Sheet.IsOpen);
        Assert.True(editor.InSheet);
        Assert.False(editor.IsDirty);
        editor.Title = "ACR guidance";
        Assert.True(editor.IsDirty);

        page.AddCommand.Execute(CbtKinds.Text);                              // a changed sheet is not replaced
        Assert.Same(editor, page.Sheet.Editor);

        editor.Url = "https://example.com/acr";
        editor.SaveCommand.Execute(null);
        Assert.False(page.Sheet.IsOpen);
        Assert.Equal("ACR guidance", page.Selected!.Title);                  // the saved row is selected on the page

        page.EditSelectedCommand.Execute(null);                              // F2
        Assert.Equal("ACR guidance", page.Sheet.Editor!.Title);
        page.Sheet.Editor.CancelCommand.Execute(null);
        Assert.False(page.Sheet.IsOpen);
    }

    [AvaloniaFact]
    public void Rows_name_their_kind_in_words_and_Recently_viewed_shows_on_the_start_page()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.File, "AAPM 204", FilePath: "cbt/report-204.pdf"));
        CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.Text, "Typst handout", "= Title", Format: CbtFormats.Typst));

        using var page = new CbtViewModel();
        page.Navigate(CbtLibraries.Physics, ct);
        Assert.Equal("File · PDF", page.Items[0].KindPill);
        Assert.StartsWith("report-204.pdf · Added", page.Items[0].Detail);
        Assert.True(page.Items[0].FileMissing);                              // the row shows "Not on this computer yet"
        Assert.Equal("Text · Typst", page.Items[1].KindPill);

        page.Navigate(null, null);
        Assert.True(page.ShowRecent);
        Assert.Equal("CT", page.Recent[0].Title);
    }
}
