using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>CBT-09: Done marks per account, a section's "8 of 12 done" and the New pill since the last visit.</summary>
public class CbtProgressTests
{
    [Fact]
    public void Count_takes_content_blocks_only_and_scopes_to_a_section()
    {
        var all = new List<CbtNode>
        {
            new(1, CbtLibraries.Medical, null, CbtKinds.Section, "Trauma"),
            new(2, CbtLibraries.Medical, 1, CbtKinds.Text, "Primary survey"),
            new(3, CbtLibraries.Medical, 1, CbtKinds.Video, "Log roll"),
            new(4, CbtLibraries.Medical, 2, CbtKinds.Attachment, "Card.pdf"),
            new(5, CbtLibraries.Medical, 2, CbtKinds.Text, "Addendum"),
            new(6, CbtLibraries.Medical, null, CbtKinds.Link, "Guideline"),
        };
        var done = new HashSet<int> { 2, 5, 6 };

        Assert.Equal((1, 2), CbtProgress.Count(all, CbtLibraries.Medical, 1, done));
        Assert.Equal((2, 3), CbtProgress.Count(all, CbtLibraries.Medical, null, done));
    }

    [Fact]
    public void New_means_added_by_someone_else_since_the_last_visit()
    {
        var since = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var later = new CbtNode(1, CbtLibraries.Medical, null, CbtKinds.Text, "T", CreatedBy: "Sam", CreatedDate: since.AddHours(1));

        Assert.True(CbtViewModel.IsNew(later, since, "Admin"));
        Assert.False(CbtViewModel.IsNew(later, null, "Admin"));                       // first visit: nothing is New
        Assert.False(CbtViewModel.IsNew(later, since, "sam"));                        // your own block
        Assert.False(CbtViewModel.IsNew(later with { CreatedDate = since.AddHours(-1) }, since, "Admin"));
        Assert.False(CbtViewModel.IsNew(later with { Kind = CbtKinds.Section }, since, "Admin"));
    }

    [Fact]
    public void Done_marks_are_per_account_kept_once_and_deleted_with_the_item()
    {
        using var db = TestDatabase.Create();
        var section = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Section, "Trauma"));
        var text = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, section, CbtKinds.Text, "Primary survey"));

        CbtProgress.SetDone(1, text, true);
        CbtProgress.SetDone(1, text, true);
        Assert.Equal(1, Db.Query("SELECT COUNT(*) FROM CbtProgress", r => r.GetInt32(0)).Single());
        Assert.Contains(text, CbtProgress.DoneBy(1));
        Assert.Empty(CbtProgress.DoneBy(2));

        CbtProgress.SetDone(1, text, false);
        Assert.Empty(CbtProgress.DoneBy(1));

        CbtProgress.SetDone(1, text, true);
        CbtLibrary.Delete(text);
        Assert.Empty(CbtProgress.DoneBy(1));
    }

    [AvaloniaFact]
    public void Add_shows_where_the_new_item_lands_until_the_sheet_closes()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        using var page = new CbtViewModel();
        page.Navigate(CbtLibraries.Physics, null);
        page.IsCards = false;
        Assert.False(page.ShowLandsHere);

        page.AddCommand.Execute(CbtKinds.Text);
        Assert.True(page.ShowLandsHere);
        Assert.Equal("New text lands here", page.LandsHereText);

        page.Sheet.Close(saved: false);
        Assert.False(page.ShowLandsHere);
    }
}
