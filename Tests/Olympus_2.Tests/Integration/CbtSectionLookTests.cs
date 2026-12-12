using Avalonia.Headless.XUnit;
using Lucide.Avalonia;
using Olympus_2.Models.Cbt;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>A CBT section's icon and picture (D288), and the text editor's live preview.</summary>
public class CbtSectionLookTests
{
    [Fact]
    public void Every_listed_icon_is_a_Lucide_icon_and_the_search_matches_names_and_words()
    {
        Assert.Empty(CbtIcons.All.Where(e => !Enum.TryParse<LucideIconKind>(e.Name, out _)).Select(e => e.Name));
        Assert.Equal(CbtIcons.All.Count, CbtIcons.All.Select(e => e.Name).Distinct().Count());
        Assert.Contains(CbtIcons.Find("heart"), e => e.Name == "HeartPulse");
        Assert.Contains(CbtIcons.Find("DOSE"), e => e.Name == "Radiation");
        Assert.Empty(CbtIcons.Find("nothing like this"));
        Assert.Equal(CbtIcons.All.Count, CbtIcons.Find("  ").Count);
    }

    [Theory]
    [InlineData("TriangleAlert", "TriangleExclamationPoint")]
    [InlineData("ShieldAlert", "ShieldExclamationPoint")]
    [InlineData("HeartPulse", "HeartPulse")]
    public void A_section_icon_saved_under_its_old_Lucide_name_still_shows(string stored, string shown)
    {
        Assert.True(CbtIcons.IsKnown(stored));
        Assert.Equal(shown, CbtIcons.Current(stored));
        Assert.Equal(Enum.Parse<LucideIconKind>(shown),
            CbtItemViewModel.IconOf(new CbtNode(1, "L", null, CbtKinds.Section, "S") { Icon = stored }));
    }

    [Fact]
    public void A_section_keeps_a_listed_icon_other_items_drop_it_and_an_unknown_one_is_refused()
    {
        using var db = TestDatabase.Create();
        var ct = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "CT", Icon: "Radiation"));
        Assert.Equal("Radiation", CbtLibrary.Get(ct)!.Icon);
        Assert.Equal(LucideIconKind.Radiation, CbtItemViewModel.IconOf(CbtLibrary.Get(ct)!));

        var text = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, ct, CbtKinds.Text, "Noise", "x", Icon: "Radiation"));
        Assert.Null(CbtLibrary.Get(text)!.Icon);
        Assert.Throws<ArgumentException>(() => CbtLibrary.Add(new CbtNode(0, CbtLibraries.Physics, null, CbtKinds.Section, "MR", Icon: "NotAnIcon")));

        CbtLibrary.Update(CbtLibrary.Get(ct)! with { Icon = null });
        Assert.Equal(LucideIconKind.FolderOpen, CbtItemViewModel.IconOf(CbtLibrary.Get(ct)!));
        // An icon this build does not list (from a newer computer) shows as the folder.
        Assert.Equal(LucideIconKind.FolderOpen, CbtItemViewModel.IconOf(CbtLibrary.Get(ct)! with { Icon = "Unknown" }));
    }

    [AvaloniaFact]
    public void The_section_editor_saves_the_chosen_icon_and_a_picture_and_refuses_a_document_as_the_picture()
    {
        using var db = TestDatabase.Create();
        var folder = Path.Combine(Path.GetTempPath(), $"cbt-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var picture = Path.Combine(folder, "ct room.png");
            File.WriteAllBytes(picture, [0x89, 0x50, 0x4E, 0x47]);
            var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, null, CbtKinds.Section) { Title = "CT" };
            Assert.True(editor.ShowsFileField);
            editor.IconSearch = "heart";
            Assert.All(editor.IconChoices, c => Assert.False(c.IsChosen));
            editor.ChooseIconCommand.Execute(editor.IconChoices.First(c => c.Name == "HeartPulse"));
            Assert.True(editor.IconChoices.Single(c => c.Name == "HeartPulse").IsChosen);
            editor.UseFile(picture);
            Assert.Equal("CT", editor.Title);                      // a section's title is not taken from the picture's name
            editor.SaveCommand.Execute(null);
            Assert.Null(editor.ValidationMessage);

            var saved = editor.Result!;
            Assert.Equal("HeartPulse", saved.Icon);
            Assert.True(File.Exists(saved.ResolvedFile));

            var pdf = Path.Combine(folder, "notes.pdf");
            File.WriteAllText(pdf, "x");
            var edit = new CbtItemEditorViewModel(new ShadUI.DialogManager(), saved);
            edit.UseFile(pdf);
            edit.SaveCommand.Execute(null);
            Assert.NotNull(edit.ValidationMessage);

            CbtLibrary.Delete(saved.Id);
            Assert.False(File.Exists(saved.ResolvedFile));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [AvaloniaFact]
    public void The_text_editor_previews_the_text_as_the_page_shows_it()
    {
        var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, null, CbtKinds.Text);
        Assert.True(editor.PreviewEmpty);
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        editor.Body = "## Dose\n- one";
        Assert.Contains(nameof(CbtItemEditorViewModel.PreviewBlocks), changed);
        Assert.False(editor.PreviewEmpty);
        Assert.Equal(CbtMarkdown.Parse(editor.Body).Count, editor.PreviewBlocks.Count);
        Assert.Empty(new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, null, CbtKinds.Section).PreviewBlocks);
    }
}
