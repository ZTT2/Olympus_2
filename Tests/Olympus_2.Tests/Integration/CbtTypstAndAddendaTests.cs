using Avalonia.Headless.XUnit;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The second round of the CBT page (D288): Typst texts drawn as white pages with their errors per line, a section's colour,
/// suggested icons and initials, sound recordings, and addenda of any kind under a content block.
/// </summary>
public class CbtTypstAndAddendaTests
{
    [Fact]
    public void Typst_draws_a_text_as_pages_and_names_the_line_of_an_error()
    {
        var good = TypstRenderer.Render("= Dose\nThe dose is $D = E / m$.");
        Assert.True(good.IsSuccess, string.Join("; ", good.Errors.Select(e => e.Text)));
        var page = Assert.Single(good.Pages);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], page.Take(4));                       // a PNG
        Assert.Same(good, TypstRenderer.Render("= Dose\nThe dose is $D = E / m$."));   // kept: the page redraws at once

        var bad = TypstRenderer.Render("Fine line\n#unknown-function()");
        Assert.False(bad.IsSuccess);
        Assert.Empty(bad.Pages);
        Assert.Equal(2, bad.Errors[0].Line);                                         // the user's line, not the hidden set-up line
        Assert.StartsWith("Line 2: ", bad.Errors[0].Text);
    }

    [Fact]
    public void Typst_uses_an_attached_file_by_its_name()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"cbt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var data = Path.Combine(folder, "values.csv");
            File.WriteAllText(data, "a,b\n1,2\n");
            Assert.False(TypstRenderer.Render("#let rows = csv(\"values.csv\")\n#rows.len()").IsSuccess);
            Assert.True(TypstRenderer.Render("#let rows = csv(\"values.csv\")\n#rows.len()", [("values.csv", data)]).IsSuccess);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [AvaloniaFact]
    public async Task The_editor_refuses_to_save_Typst_with_errors_and_keeps_the_last_good_preview()
    {
        using var db = TestDatabase.Create();
        var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, null, CbtKinds.Text) { Title = "Dose" };
        Assert.True(editor.IsSourceOpen);                                            // a new text opens with its source
        editor.IsTypst = true;
        Assert.False(editor.IsMarkdown);
        Assert.Empty(editor.PreviewBlocks);

        editor.Body = "= Dose";
        await editor.DrawTypstNowAsync();
        Assert.True(editor.HasTypstPages);
        Assert.False(editor.HasTypstErrors);

        editor.Body = "= Dose\n#broken(";
        await editor.DrawTypstNowAsync();
        Assert.True(editor.HasTypstErrors);
        Assert.True(editor.TypstOutOfDate);
        Assert.True(editor.HasTypstPages);                                           // the last version that worked stays

        editor.IsSourceOpen = false;
        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.ValidationMessage);
        Assert.True(editor.IsSourceOpen);                                            // the errors are shown with the text
        Assert.Null(editor.Result);

        editor.Body = "= Dose\nFixed.";
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        var saved = editor.Result!;
        Assert.Equal(CbtFormats.Typst, saved.Format);
        Assert.True(saved.IsTypst);

        var reopened = new CbtItemEditorViewModel(new ShadUI.DialogManager(), saved);
        Assert.True(reopened.IsTypst);
        Assert.False(reopened.IsSourceOpen);                                         // preview first for a text with content
        Assert.Equal("Edit Source", reopened.SourceButtonText);
    }

    [Fact]
    public void Only_a_text_keeps_the_Typst_format_and_only_a_section_keeps_a_colour()
    {
        using var db = TestDatabase.Create();
        var ct = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "CT", Color: "Teal", Format: CbtFormats.Typst));
        Assert.Equal("Teal", CbtLibrary.Get(ct)!.Color);
        Assert.Null(CbtLibrary.Get(ct)!.Format);

        var link = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.Link, "Site", Url: "https://example.com", Color: "Teal",
            Format: CbtFormats.Typst));
        Assert.Null(CbtLibrary.Get(link)!.Color);
        Assert.Null(CbtLibrary.Get(link)!.Format);
        Assert.Throws<ArgumentException>(() =>
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "MR", Color: "Chartreuse")));

        // A colour this build does not know (from a newer computer) is kept when the section is saved again.
        using (var connection = Olympus_2.Data.Db.Open())
            Olympus_2.Data.Db.Execute(connection, "UPDATE CbtNodes SET Color = 'Chartreuse' WHERE ID = $id", ("$id", ct));
        CbtLibrary.Update(CbtLibrary.Get(ct)! with { Title = "CT scanners" });
        Assert.Equal("Chartreuse", CbtLibrary.Get(ct)!.Color);
    }

    [AvaloniaFact]
    public void The_section_editor_suggests_icons_from_the_title_and_previews_the_card()
    {
        var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Medical, null, CbtKinds.Section);
        Assert.False(editor.HasSuggestedIcons);
        Assert.True(editor.PreviewShowsInitials);
        Assert.Equal("Section title", editor.PreviewTitle);

        editor.Title = "MRI safety";
        Assert.True(editor.HasSuggestedIcons);
        Assert.Equal(CbtItemViewModel.InitialsOf("MRI safety"), editor.PreviewInitials);
        Assert.DoesNotContain(editor.SuggestedIcons, c => c.Name == "FolderOpen");

        editor.ChooseIconCommand.Execute(editor.SuggestedIcons[0]);
        Assert.True(editor.SuggestedIcons[0].IsChosen);
        Assert.True(editor.PreviewHasIcon);
        Assert.False(editor.PreviewShowsInitials);

        Assert.Equal(CbtColors.All.Count + 1, editor.ColorChoices.Count);           // "No colour" and the theme's eight
        Assert.True(editor.ColorChoices[0].IsChosen);
        editor.ChooseColorCommand.Execute(editor.ColorChoices.Single(c => c.Name == "Purple"));
        Assert.Equal("Purple", editor.Color);
        Assert.True(editor.ColorChoices.Single(c => c.Name == "Purple").IsChosen);
        Assert.Empty(new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Medical, null, CbtKinds.Text).ColorChoices);
    }

    [Theory]
    [InlineData("Nuclear medicine", "NM")]
    [InlineData("Radiography", "RA")]
    [InlineData("CT", "CT")]
    [InlineData("  ", "?")]
    [InlineData("(old) notes", "NO")]
    public void A_section_with_no_icon_shows_its_initials(string title, string expected) =>
        Assert.Equal(expected, CbtItemViewModel.InitialsOf(title));

    [Fact]
    public void Icons_are_suggested_from_the_words_of_the_title()
    {
        Assert.Contains(CbtIcons.Suggest("Cardiac imaging"), e => e.Name == "HeartPulse");
        Assert.Contains(CbtIcons.Suggest("Radiation dose"), e => e.Name == "Radiation");
        Assert.Empty(CbtIcons.Suggest(""));
        Assert.Empty(CbtIcons.Suggest("x"));
        Assert.True(CbtIcons.Suggest("dose safety heart brain scan", 3).Count <= 3);
    }

    [AvaloniaFact]
    public void An_addendum_of_any_kind_goes_under_a_content_block_one_level_only_and_the_page_lists_it_under_its_block()
    {
        using var db = TestDatabase.Create();
        CbtViewModel.ResetLastLocation();
        var folder = Path.Combine(Path.GetTempPath(), $"cbt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var ct = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "CT"));
            var video = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.Link, "Lecture", Url: "https://example.com/v"));
            var sound = Path.Combine(folder, "talk.mp3");
            File.WriteAllBytes(sound, [0x49, 0x44, 0x33, 0x04]);

            var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, video, CbtKinds.Audio) { IsAddendum = true };
            Assert.EndsWith("Addendum", editor.DialogTitle);
            editor.UseFile(sound);
            editor.SaveCommand.Execute(null);
            Assert.Null(editor.ValidationMessage);
            var addendum = editor.Result!;
            Assert.Equal(video, addendum.ParentId);
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, video, CbtKinds.Text, "Notes", "Read this."));

            Assert.Throws<ArgumentException>(() =>
                CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, addendum.Id, CbtKinds.Text, "Too deep", "x")));
            Assert.Throws<ArgumentException>(() =>
                CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, video, CbtKinds.Section, "Not a section", null)));

            using var page = new CbtViewModel();
            page.Navigate(CbtLibraries.Physics, ct);
            var block = Assert.Single(page.Items);
            Assert.True(block.HasAddenda);
            Assert.Equal(["talk", "Notes"], block.Addenda.Select(a => a.Title));
            Assert.True(block.Addenda[0].IsAudio);
            Assert.Equal("Sound", block.Addenda[0].KindLabel);
            Assert.False(block.Addenda[0].CanHaveAddenda);
            Assert.True(block.CanHaveAddenda);
            Assert.Equal("ADDENDA (2)", block.AddendaHeading);

            page.SearchText = "Notes";
            Assert.Contains(page.SearchResults, r => r.Title == "Notes");
        }
        finally
        {
            Directory.Delete(folder, true);
            CbtViewModel.ResetLastLocation();
        }
    }

    [Fact]
    public void Sound_files_are_listed_apart_from_videos()
    {
        Assert.Contains("mp3", AttachableFileTypes.Audio);
        Assert.Contains("wav", AttachableFileTypes.Audio);
        Assert.True(AttachableFileTypes.IsAttachable("talk.M4A"));
        Assert.DoesNotContain(AttachableFileTypes.Audio, AttachableFileTypes.Videos.Contains);
    }

    [Theory]
    [InlineData("EighthNotes")]
    [InlineData("CopyPlus")]
    [InlineData("PanelRightClose")]
    [InlineData("PanelRightOpen")]
    [InlineData("Sigma")]
    [InlineData("Table")]
    [InlineData("ImagePlus")]
    [InlineData("Code")]
    [InlineData("CircleExclamationPoint")]
    [InlineData("SquareArrowUpRightExit")]
    public void The_icons_the_new_CBT_screens_name_exist(string name) =>
        Assert.True(Enum.TryParse<Lucide.Avalonia.LucideIconKind>(name, out _), name);
}
