using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The Make and Model dropdowns of a manufacturer note offer the reference makes and models of the suite's modality.</summary>
public class ManufacturerNoteChoicesTests
{
    private static WalkthroughEditorContext Context() => new()
    {
        Choices = new MakeModelChoices(new[] { ("Siemens", "Somatom"), ("Siemens", "Definition"), ("GE", "Revolution") })
    };

    private static (ManufacturerNoteRowViewModel Row, ManufacturerNote Note, List<int> Edits) RowOf(string make, string? model = null)
    {
        var note = new ManufacturerNote { Make = make, Model = model, Note = "n" };
        var edits = new List<int>();
        return (new ManufacturerNoteRowViewModel(note, () => edits.Add(1), Context()), note, edits);
    }

    [Fact]
    public void The_make_choices_are_the_reference_makes_in_order()
    {
        var (row, _, _) = RowOf("");

        Assert.Equal(new[] { "GE", "Siemens" }, row.MakeChoices.ToArray());
    }

    [Fact]
    public void The_model_choices_are_All_models_and_the_models_of_the_make()
    {
        var (row, _, _) = RowOf("Siemens");

        Assert.Equal(new[] { "All models", "Definition", "Somatom" }, row.ModelChoices.ToArray());
    }

    [Fact]
    public void A_make_or_model_that_is_not_a_reference_model_is_still_shown()
    {
        var (row, _, _) = RowOf("Acme", "Zed");

        Assert.Contains("Acme", row.MakeChoices);
        Assert.Contains("Zed", row.ModelChoices);
    }

    [Fact]
    public void Changing_the_make_refreshes_the_models_and_resets_a_model_of_the_old_make()
    {
        var (row, note, edits) = RowOf("Siemens", "Somatom");
        Assert.Contains("Somatom", row.ModelChoices);   // loads the choices

        row.Make = "GE";

        Assert.Equal(new[] { "All models", "Revolution" }, row.ModelChoices.ToArray());
        Assert.Null(note.Model);
        Assert.Equal(ManufacturerNoteRowViewModel.AllModelsText, row.ModelText);
        Assert.NotEmpty(edits);
    }

    [Fact]
    public void A_dropdown_that_clears_its_selection_does_not_erase_the_model()
    {
        var (row, note, edits) = RowOf("Siemens", "Somatom");

        row.ModelText = null!;

        Assert.Equal("Somatom", note.Model);
        Assert.Empty(edits);
    }
}
