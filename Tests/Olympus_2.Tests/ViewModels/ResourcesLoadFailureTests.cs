using Avalonia.Headless.XUnit;
using ShadUI;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Resources page and its child view models on the one error path (Loader, LoadState, Attempt).</summary>
public class ResourcesLoadFailureTests
{
    private static void Seed()
    {
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.MRI, Make = "Siemens", Model = "Vida" });
        ReferenceDataManager.AddResource(new ResourceItem
        {
            Modality = ModalityGroup.CT, Title = "CT manual", SubType = ResourceSubTypes.For(ModalityGroup.CT)[0], Url = "https://example.org/ct"
        });
    }

    [AvaloniaFact]
    public void Resources_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();
        var ct = page.Tabs.Single(t => t.Name == ModalityGroup.CT);
        Assert.Single(ct.Models);
        Assert.Single(ct.Resources);
        Assert.False(page.Loading.HasError);

        db.RenameTable("ReferenceUnitModels", "ReferenceUnitModels_x");
        page.ReloadCommand.Execute(null);

        Assert.Single(ct.Models);
        Assert.Single(ct.Resources);
        Assert.True(page.Loading.HasError);

        db.RenameTable("ReferenceUnitModels_x", "ReferenceUnitModels");
        page.Loading.RetryCommand.Execute(null);

        Assert.Single(ct.Models);
        Assert.Single(ct.Resources);
        Assert.False(page.Loading.HasError);
    }

    [AvaloniaFact]
    public void Resources_shows_an_error_instead_of_an_empty_page_when_the_first_load_fails()
    {
        using var db = TestDatabase.Create();
        Seed();
        db.RenameTable("Resources", "Resources_x");

        var page = new ResourceViewModel();
        Assert.True(page.Loading.HasError);
        Assert.Empty(page.Tabs.Single(t => t.Name == ModalityGroup.CT).Models);

        db.RenameTable("Resources_x", "Resources");
        page.Loading.RetryCommand.Execute(null);

        Assert.False(page.Loading.HasError);
        Assert.Single(page.Tabs.Single(t => t.Name == ModalityGroup.CT).Models);
        Assert.Single(page.Tabs.Single(t => t.Name == ModalityGroup.CT).Resources);
    }

    [Fact]
    public void Resources_names_the_view_Reference_Models()
    {
        Assert.Equal("Reference Models", ResourceViewModel.ModelsView);
    }

    [AvaloniaFact]
    public void Performance_averages_show_a_failed_read_and_recover_on_retry()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();                    // Siemens Ysio
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));

        db.RenameTable("Units", "Units_x");
        var vm = PerformanceAveragesViewModel.For(ModalityGroup.XRay, "Siemens", "Ysio");

        Assert.True(vm.Loading.HasError);
        Assert.True(vm.IsEmpty);
        Assert.False(string.IsNullOrWhiteSpace(vm.EmptyMessage));   // a dialog has no banner: the empty state says why

        db.RenameTable("Units_x", "Units");
        vm.Loading.RetryCommand.Execute(null);

        Assert.False(vm.Loading.HasError);
        Assert.True(vm.HasSummary);
        Assert.Equal("Siemens Ysio", vm.Title);
        Assert.Equal(4, vm.Tiles.Count);
    }

    [AvaloniaFact]
    public void The_resource_editor_shows_a_plain_message_when_the_save_fails()
    {
        using var db = TestDatabase.Create();
        var editor = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.CT, null)
        {
            Title = "CT manual",
            Url = "https://example.org/ct"
        };
        db.RenameTable("Resources", "Resources_x");

        editor.SaveCommand.Execute(null);

        Assert.Equal("Could not save the resource.", editor.ValidationMessage);
        Assert.Null(editor.Result);
    }

    [AvaloniaFact]
    public void The_reference_model_editor_keeps_the_message_of_a_refused_save()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, null) { Make = "ge", Model = "REVOLUTION" };   // case does not matter

        editor.SaveCommand.Execute(null);

        Assert.Contains("already in", editor.ValidationMessage);   // the manager's own message reaches the user
        Assert.Null(editor.Result);
    }
}
