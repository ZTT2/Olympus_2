using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Cbt;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>The CBT library: sections and content blocks in Medical and Physics, nesting, order, moves, deletes, files, access and the page.</summary>
public class CbtLibraryTests
{
    private static int Section(string title, int? parent = null, string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Section, title));

    private static int Text(string title, int? parent, string body = "Some **text**.", string library = CbtLibraries.Physics) =>
        CbtLibrary.Add(new CbtNode(0, library, parent, CbtKinds.Text, title, body));

    [Fact]
    public void Sections_nest_without_a_depth_limit_and_the_path_runs_from_the_top()
    {
        using var db = TestDatabase.Create();
        int? parent = null;
        var ids = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            var id = Section($"Level {i}", parent);
            ids.Add(id);
            parent = id;
        }

        var path = CbtLibrary.PathTo(ids[^1]);
        Assert.Equal(Enumerable.Range(0, 12).Select(i => $"Level {i}"), path.Select(p => p.Title));
        Assert.Null(path[0].ParentId);
        Assert.Single(CbtLibrary.GetChildren(CbtLibraries.Physics, ids[5]));
        Assert.Empty(CbtLibrary.GetChildren(CbtLibraries.Medical, null));
    }

    [Fact]
    public void New_items_go_last_and_move_up_and_down_among_their_siblings()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var a = Text("A", ct);
        var b = Text("B", ct);
        var c = Section("C", ct);
        Assert.Equal(["A", "B", "C"], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.Title));

        Assert.True(CbtLibrary.Move(c, -1));
        Assert.Equal(["A", "C", "B"], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.Title));
        Assert.False(CbtLibrary.Move(a, -1));                     // already first
        Assert.True(CbtLibrary.Move(a, +1));
        Assert.Equal(["C", "A", "B"], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.Title));
        Assert.Equal([0, 1, 2], CbtLibrary.GetChildren(CbtLibraries.Physics, ct).Select(n => n.SortOrder));
        _ = b;
    }

    [Fact]
    public void An_item_moves_into_another_section_but_a_section_never_into_its_own_sections()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var dose = Section("Dose", ct);
        var ssde = Section("SSDE", dose);
        var text = Text("Noise", ct);

        CbtLibrary.MoveTo(text, ssde);
        Assert.Equal(ssde, CbtLibrary.Get(text)!.ParentId);
        Assert.Throws<ArgumentException>(() => CbtLibrary.MoveTo(ct, ssde));
        Assert.Throws<ArgumentException>(() => CbtLibrary.MoveTo(ct, ct));
        var medical = Section("Safety", library: CbtLibraries.Medical);
        Assert.Throws<ArgumentException>(() => CbtLibrary.MoveTo(dose, medical));   // another library
    }

    [Fact]
    public void Items_go_only_inside_a_section_of_the_same_library()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var text = Text("Noise", ct);
        Assert.Throws<ArgumentException>(() => Text("Inside an addendum", Text("Addendum", text)));   // addenda go one level only (D288)
        Assert.Throws<ArgumentException>(() => Text("Wrong library", ct, library: CbtLibraries.Medical));
        Assert.Throws<ArgumentException>(() => Text("Gone", 9999));
    }

    [Fact]
    public void Deleting_a_section_deletes_everything_in_it_and_audits_each_item()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var dose = Section("Dose", ct);
        Text("CTDIvol", dose);
        Text("DLP", dose);
        var keep = Text("Keep me", null);

        Assert.Equal(4, CbtLibrary.Delete(ct));
        Assert.Equal([keep], CbtLibrary.GetAll().Select(n => n.Id));
        Assert.Contains(AuditTrail.For(CbtLibrary.Entity, dose.ToString()), e => e.Action == AuditTrail.Deleted);
    }

    [Fact]
    public void Validation_names_what_is_missing()
    {
        using var db = TestDatabase.Create();
        Assert.Contains("title", Assert.Throws<ArgumentException>(() => Text("  ", null)).Message);
        Assert.Contains("web address", Assert.Throws<ArgumentException>(() =>
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Link, "ACR"))).Message);
        Assert.Contains("https://", Assert.Throws<ArgumentException>(() =>
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Link, "ACR", Url: "javascript:alert(1)"))).Message);
        Assert.Contains("file or a web address", Assert.Throws<ArgumentException>(() =>
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Video, "Lesson"))).Message);
        Assert.Throws<ArgumentException>(() => CbtLibrary.Add(new CbtNode(0, "Chemistry", null, CbtKinds.Section, "X")));
        var video = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Video, " Lesson ", Url: "https://example.org/v"));
        Assert.Equal("Lesson", CbtLibrary.Get(video)!.Title);
    }

    [Fact]
    public void Trainees_and_clients_read_but_cannot_change_the_library()
    {
        using var db = TestDatabase.Create();
        var ct = Section("CT");
        var trainee = TestUsers.AddAccount("trainee1", 3);
        var physicist = TestUsers.AddAccount("phys1", 1);
        try
        {
            GlobalConfig.currentUser = trainee;
            Assert.Single(CbtLibrary.GetAll());
            Assert.Throws<UnauthorizedAccessException>(() => Text("Nope", ct));
            Assert.Throws<UnauthorizedAccessException>(() => CbtLibrary.Delete(ct));
            Assert.False(new CbtViewModel().CanEdit);

            GlobalConfig.currentUser = physicist;
            Text("Yes", ct);
            Assert.True(new CbtViewModel().CanEdit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_copied_file_lives_in_the_CBT_folder_and_goes_when_no_item_names_it()
    {
        using var db = TestDatabase.Create();
        var source = Path.Combine(Path.GetTempPath(), $"cbt-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(source, "%PDF-1.4 test");
        try
        {
            var stored = CbtLibrary.CopyIntoLibrary(source, CbtKinds.File);
            Assert.StartsWith("Cbt/", stored);
            var id = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.File, "Checklist", FilePath: stored));
            var file = CbtLibrary.Get(id)!.ResolvedFile!;
            Assert.True(File.Exists(file));
            Assert.False(CbtLibrary.Get(id)!.FileMissing);

            CbtLibrary.Delete(id);
            Assert.False(File.Exists(file));
        }
        finally
        {
            File.Delete(source);
        }
    }

    [Fact]
    public void DICOM_files_and_files_of_the_wrong_type_are_refused()
    {
        using var db = TestDatabase.Create();
        var folder = Path.Combine(Path.GetTempPath(), $"cbt-types-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string Make(string name)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllText(path, "x");
                return path;
            }

            Assert.Contains("patient details", Assert.Throws<ArgumentException>(() => CbtLibrary.CopyIntoLibrary(Make("case.DCM"), CbtKinds.File)).Message);
            Assert.Throws<ArgumentException>(() => CbtLibrary.CopyIntoLibrary(Make("setup.exe"), CbtKinds.File));
            Assert.Throws<ArgumentException>(() => CbtLibrary.CopyIntoLibrary(Make("notes.pdf"), CbtKinds.Video));
            Assert.Throws<ArgumentException>(() => CbtLibrary.CopyIntoLibrary(Make("clip.mp4"), CbtKinds.Picture));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_copied_file_never_takes_the_name_of_a_pulled_file_not_yet_downloaded()
    {
        using var db = TestDatabase.Create();
        var pending = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Video, "Pulled", FilePath: "Cbt/lesson.mp4"));
        Assert.True(CbtLibrary.Get(pending)!.FileMissing);
        var source = Path.Combine(Path.GetTempPath(), $"cbt-name-{Guid.NewGuid():N}", "lesson.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "x");
        try
        {
            Assert.Equal("Cbt/lesson (2).mp4", CbtLibrary.CopyIntoLibrary(source, CbtKinds.Video).Replace('\\', '/'));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(source)!, true);
        }
    }

    [Fact]
    public void A_stored_path_outside_the_CBT_folder_is_never_read()
    {
        using var db = TestDatabase.Create();
        var outside = Path.Combine(Path.GetTempPath(), $"cbt-outside-{Guid.NewGuid():N}.png");
        File.WriteAllText(outside, "x");
        try
        {
            var node = new CbtNode(1, CbtLibraries.Physics, null, CbtKinds.Picture, "P", FilePath: outside);
            Assert.Null(node.ResolvedFile);
            Assert.True(node.FileMissing);
        }
        finally
        {
            File.Delete(outside);
        }
    }

    // ------------------------------------------------------------------ the page

    [AvaloniaFact]
    public void The_page_opens_on_the_two_libraries_and_the_breadcrumb_follows_navigation()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        var dose = Section("Dose", ct);
        Text("CTDIvol", dose);
        Text("Welcome", null, library: CbtLibraries.Medical);

        using var page = new CbtViewModel();
        Assert.True(page.IsHome);
        Assert.Equal([CbtLibraries.Medical, CbtLibraries.Physics], page.Libraries.Select(l => l.Library));
        Assert.Equal("2 sections · 1 item", page.Libraries[1].Counts);   // the whole library
        Assert.Equal("1 item", page.Libraries[0].Counts);

        page.OpenLibraryCommand.Execute(CbtLibraries.Physics);
        Assert.Equal(["CBT", "Physics"], page.Crumbs.Select(c => c.Title));
        Assert.Equal("CT", Assert.Single(page.Items).Title);
        Assert.Equal("1 section · 1 item", page.Items[0].Summary);

        page.OpenSectionCommand.Execute(page.Items[0]);
        page.OpenSectionCommand.Execute(page.Items[0]);
        Assert.Equal(["CBT", "Physics", "CT", "Dose"], page.Crumbs.Select(c => c.Title));
        Assert.True(page.Crumbs[^1].IsCurrent);
        Assert.Equal("Dose", page.Title);
        Assert.Equal("CTDIvol", Assert.Single(page.Items).Title);
        Assert.Equal(dose, page.SelectedOutline!.SectionId);
        Assert.True(page.Outline[1].Children[0].IsExpanded);       // Physics › CT is open down to the page

        page.OpenCrumbCommand.Execute(page.Crumbs[2]);
        Assert.Equal("CT", page.Title);
        page.GoUpCommand.Execute(null);
        Assert.Equal("Physics", page.Title);

        page.SelectedOutline = page.Outline[0];                     // choosing an outline line opens it
        Assert.Equal(CbtLibraries.Medical, page.Library);
        Assert.Equal("Welcome", Assert.Single(page.Items).Title);
    }

    [AvaloniaFact]
    public void A_deleted_section_falls_back_to_its_library_and_the_next_visit_opens_where_the_last_one_left()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var ct = Section("CT");
        using (var page = new CbtViewModel())
        {
            page.Navigate(CbtLibraries.Physics, ct);
            Assert.Equal("CT", page.Title);
            Assert.True(page.ShowEmptyState);
        }
        using (var again = new CbtViewModel())
            Assert.Equal("CT", again.Title);

        CbtLibrary.Delete(ct);
        using var after = new CbtViewModel();
        Assert.Equal(CbtLibraries.Physics, after.Title);
        Assert.Null(after.SectionId);
        CbtViewModel.ResetLastLocation();
    }
}
