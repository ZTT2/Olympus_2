using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The CBT page as Zack chose it (D286): text attachments, drag-to-place, Search, Recently viewed, the Shelves view and the video
/// player's clock.
/// </summary>
public class CbtPageViewsTests
{
    private static int Section(string title, int? parent = null, string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Section, title));

    private static int Text(string title, int? parent, string body = "Some text.", string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Text, title, body));

    private static string TempFile(string name)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"cbt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void Files_attach_only_to_a_text_item_of_the_same_library_and_go_with_it()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var text = Text("Noise", ct);
        var source = TempFile("handout.pdf");
        try
        {
            var stored = CbtLibrary.CopyIntoLibrary(source, CbtKinds.Attachment);
            var attachment = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, text, CbtKinds.Attachment, "handout.pdf", FilePath: stored));
            var file = CbtLibrary.Get(attachment)!.ResolvedFile!;
            Assert.True(File.Exists(file));

            Assert.Throws<ArgumentException>(() => CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.Attachment, "x", FilePath: stored)));
            Assert.Throws<ArgumentException>(() => CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Attachment, "x", FilePath: stored)));
            Assert.Throws<ArgumentException>(() => CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, text, CbtKinds.Attachment, "x", FilePath: stored)));
            Assert.Throws<ArgumentException>(() => Text("Inside a text", text));

            Assert.Equal(2, CbtLibrary.Delete(text));
            Assert.Null(CbtLibrary.Get(attachment));
            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, true);
        }
    }

    [AvaloniaFact]
    public void The_text_editor_attaches_and_removes_files_and_the_page_shows_them_under_the_text()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        var first = TempFile("handout.pdf");
        var second = TempFile("clip.mp4");
        try
        {
            var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, ct, CbtKinds.Text) { Title = "Noise", Body = "Read this." };
            editor.AttachFiles([first, second]);
            editor.SaveCommand.Execute(null);
            Assert.Null(editor.ValidationMessage);

            using var page = new CbtViewModel();
            page.Navigate(CbtLibraries.Physics, ct);
            var item = Assert.Single(page.Items);
            Assert.Equal(["handout.pdf", "clip.mp4"], item.Attachments.Select(a => a.FileName));
            Assert.True(item.Attachments[1].IsVideo);
            Assert.Equal("1 section · 1 item", page.Libraries[1].Counts);   // attached files count with their text

            var edit = new CbtItemEditorViewModel(new ShadUI.DialogManager(), item.Node, item.Attachments.Select(a => a.Node));
            edit.RemoveAttachmentCommand.Execute(edit.Attachments[0]);
            edit.SaveCommand.Execute(null);
            page.Reload();
            Assert.Equal(["clip.mp4"], Assert.Single(page.Items).Attachments.Select(a => a.FileName));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(first)!, true);
            Directory.Delete(Path.GetDirectoryName(second)!, true);
            CbtViewModel.ResetLastLocation();
        }
    }

    [Fact]
    public void A_dragged_block_takes_its_new_place_and_the_others_close_up()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var a = Text("A", ct);
        Text("B", ct);
        Text("C", ct);
        Text("D", ct);

        Assert.True(CbtLibrary.MoveToPlace(a, 2));
        Assert.Equal(["B", "C", "A", "D"], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.Title));
        Assert.True(CbtLibrary.MoveToPlace(a, 99));                 // past the end: last
        Assert.Equal(["B", "C", "D", "A"], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.Title));
        Assert.False(CbtLibrary.MoveToPlace(a, 3));
        Assert.Equal([0, 1, 2, 3], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.SortOrder));
    }

    [AvaloniaFact]
    public void Search_finds_words_in_titles_text_and_file_names_and_a_result_opens_the_page_that_shows_it()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        var dose = Section("Dose", ct);
        var text = Text("CTDIvol", dose, "The **average dose** in a phantom.");
        var source = TempFile("pencil-chamber.pdf");
        try
        {
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, text, CbtKinds.Attachment, "pencil-chamber.pdf",
                FilePath: CbtLibrary.CopyIntoLibrary(source, CbtKinds.Attachment)));
            Text("Consent", null, "Ask before the scan.", CbtLibraries.Medical);

            using var page = new CbtViewModel();
            page.SearchText = "average phantom";
            var hit = Assert.Single(page.SearchResults);
            Assert.Equal("CTDIvol", hit.Title);
            Assert.Equal("Physics › CT › Dose", hit.Where);
            Assert.False(page.ShowHome);

            page.SearchText = "PENCIL";
            Assert.Equal("Attached file", Assert.Single(page.SearchResults).KindLabel);

            page.SearchText = "dose";
            Assert.Equal("Dose", page.SearchResults[0].Title);          // a title match comes first
            page.OpenSearchResultCommand.Execute(page.SearchResults[0]);
            Assert.False(page.IsSearching);
            Assert.Equal("Dose", page.Title);

            page.SearchText = "nothing like this";
            Assert.Empty(page.SearchResults);
            Assert.StartsWith("Nothing matches", page.SearchSummary);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, true);
            CbtViewModel.ResetLastLocation();
        }
    }

    [AvaloniaFact]
    public void Recently_viewed_lists_the_last_pages_newest_first_and_is_kept_for_the_account()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        CbtViewModel.ResetLastLocation();
        try
        {
            using (var connection = Db.Open())   // the settings table as the app has it at start-up (made by the suite seeder)
            {
                Db.Execute(connection, AppSettings.TableSql);
                Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
            }
            var ct = Section("CT");
            var mr = Section("MR");
            using (var page = new CbtViewModel())
            {
                page.Navigate(CbtLibraries.Physics, null);
                page.Navigate(CbtLibraries.Physics, ct);
                page.Navigate(CbtLibraries.Physics, mr);
                Assert.Equal(["CT", "Physics"], page.Recent.Select(r => r.Title));   // the page shown is not listed
                Assert.Equal("Physics", page.Recent[0].Where);
            }

            Assert.Equal(3, CbtViewStore.LoadRecent().Count);   // kept in AppSettings
            CbtLibrary.Delete(ct);
            using var again = new CbtViewModel();
            Assert.Equal(["Physics"], again.Recent.Select(r => r.Title));             // a deleted section drops out
        }
        finally
        {
            GlobalConfig.currentUser = null;
            CbtViewModel.ResetLastLocation();
        }
    }

    [Fact]
    public void The_recent_list_reads_back_what_it_wrote_and_skips_bad_entries()
    {
        var text = CbtViewStore.FormatRecent([(CbtLibraries.Physics, 12), (CbtLibraries.Medical, null), (CbtLibraries.Physics, 12)]);
        Assert.Equal("Physics:12;Medical:", text);
        Assert.Equal([(CbtLibraries.Physics, (int?)12), (CbtLibraries.Medical, (int?)null)], CbtViewStore.ParseRecent(text));
        Assert.Equal([(CbtLibraries.Medical, (int?)3)], CbtViewStore.ParseRecent("Chemistry:1;Medical:3;Physics:x;junk"));
    }

    [AvaloniaFact]
    public void Shelves_show_the_page_content_first_then_one_shelf_per_section()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        Text("Welcome", null);
        var dose = Section("Dose", ct);
        Section("Empty", ct);
        Text("CTDIvol", dose);
        Text("Overview", ct);

        using var page = new CbtViewModel();
        page.Navigate(CbtLibraries.Physics, ct);
        page.IsShelves = true;
        Assert.True(page.ShowShelves);
        Assert.False(page.ShowPage);
        Assert.Equal(["On this page", "Dose", "Empty"], page.Shelves.Select(s => s.Title));
        Assert.Equal(["Overview"], page.Shelves[0].Tiles.Select(t => t.Title));
        Assert.Equal(["CTDIvol"], page.Shelves[1].Tiles.Select(t => t.Title));
        Assert.True(page.Shelves[2].IsEmpty);

        page.OpenShelfCommand.Execute(page.Shelves[1]);
        Assert.Equal("Dose", page.Title);
        page.IsPageView = true;
        Assert.False(page.IsShelves);
        CbtViewModel.ResetLastLocation();
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65_000, "1:05")]
    [InlineData(3_725_000, "1:02:05")]
    [InlineData(-5, "0:00")]
    public void The_player_clock_reads_minutes_and_seconds(long ms, string expected) =>
        Assert.Equal(expected, VideoPlayerViewModel.Clock(ms));
}
