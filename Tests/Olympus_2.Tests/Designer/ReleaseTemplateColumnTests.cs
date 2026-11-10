using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views.Designer;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>The Template column of the Releases tab: the template version choices per modality, saving them, retired versions and read-only releases.</summary>
public sealed class ReleaseTemplateColumnTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly ReportTemplateManager _templates = new();
    private readonly ReleaseManager _releases = new();

    public ReleaseTemplateColumnTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    private static ReportLayout Layout()
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = "Hello" } });
        return layout;
    }

    private ReportTemplateVersion Draft(string name, string scope)
    {
        var template = _templates.CreateTemplate(name, scope, null);
        var draft = _templates.CreateDraft(template.Id, null);
        _templates.SaveDraft(draft.Id, Layout());
        return draft;
    }

    private int Published(string name, string scope)
    {
        var draft = Draft(name, scope);
        Assert.True(_templates.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    private static ReleasesViewModel OpenNewDraft()
    {
        var vm = new ReleasesViewModel();
        vm.NewDraftCommand.Execute(null);
        return vm;
    }

    private static ReleaseItemRow CtRow(ReleasesViewModel vm) => vm.Items.Single(i => i.Modality == Modalities.CT);

    [AvaloniaFact]
    public void Options_hold_the_published_versions_of_the_modality_and_Any_only()
    {
        var ctId = Published("CT only", Modalities.CT);
        var anyId = Published("Any one", "Any");
        var mriId = Published("MRI only", Modalities.MRI);
        var retiredId = Published("CT retired", Modalities.CT);
        _templates.Retire(retiredId);
        var draftId = Draft("CT draft", Modalities.CT).Id;

        var ids = CtRow(OpenNewDraft()).TemplateOptions.Select(o => o.VersionId).ToList();

        Assert.Contains(ctId, ids);
        Assert.Contains(anyId, ids);
        Assert.DoesNotContain(mriId, ids);
        Assert.DoesNotContain(retiredId, ids);
        Assert.DoesNotContain(draftId, ids);
        Assert.DoesNotContain(_templates.GetStandardVersion1()!.Id, ids);
    }

    [AvaloniaFact]
    public void The_empty_entry_is_first_and_means_null()
    {
        Published("CT only", Modalities.CT);
        var row = CtRow(OpenNewDraft());

        Assert.Null(row.TemplateOptions[0].VersionId);
        Assert.Equal("Standard (default)", row.TemplateOptions[0].Label);
        Assert.Same(row.TemplateOptions[0], row.SelectedTemplate);
        Assert.Equal("CT only v1", row.TemplateOptions.Single(o => o.VersionId is not null).Label);
    }

    [AvaloniaFact]
    public void Selecting_a_template_and_saving_passes_its_id_and_null_to_the_items()
    {
        var ctId = Published("CT only", Modalities.CT);
        var vm = OpenNewDraft();
        var releaseId = vm.SelectedRelease!.Release.Id;
        var row = vm.Items.First(i => i.Options.Count > 1);
        var modality = row.Modality;
        row.SelectedOption = row.Options[1];
        var template = row.TemplateOptions.FirstOrDefault(o => o.VersionId == ctId);
        if (template is not null) row.SelectedTemplate = template;
        else
        {
            // The first modality with a suite is not CT: use the CT row instead.
            row = CtRow(vm);
            modality = row.Modality;
            row.SelectedOption = row.Options[1];
            row.SelectedTemplate = row.TemplateOptions.Single(o => o.VersionId == ctId);
        }

        vm.SaveDraftCommand.Execute(null);
        Assert.Equal(ctId, _releases.GetItems(releaseId).Single(i => i.Modality == modality).TemplateVersionID);

        var again = vm.Items.Single(i => i.Modality == modality);
        Assert.Equal(ctId, again.SelectedTemplate.VersionId);
        again.SelectedTemplate = again.TemplateOptions[0];
        vm.SaveDraftCommand.Execute(null);
        Assert.Null(_releases.GetItems(releaseId).Single(i => i.Modality == modality).TemplateVersionID);
    }

    [AvaloniaFact]
    public void A_retired_stored_version_stays_selected_with_retired_in_its_label()
    {
        var versionId = Published("CT old", Modalities.CT);
        var draft = _releases.CreateDraftRelease("Pinned template", null, null);
        var suiteVersion = new SuiteManager().GetLatestPublished(new SuiteManager().GetSuiteByModality(Modalities.CT)!.Id)!.Id;
        _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = Modalities.CT, SuiteVersionId = suiteVersion, TemplateVersionID = versionId } });
        _templates.Retire(versionId);

        var vm = new ReleasesViewModel();
        vm.SelectedRelease = vm.Releases.Single(r => r.Release.Id == draft.Id);
        var row = CtRow(vm);

        Assert.Equal(versionId, row.SelectedTemplate.VersionId);
        Assert.Contains("(retired)", row.SelectedTemplate.Label);
        Assert.Contains("CT old v1", row.SelectedTemplate.Label);
        Assert.Contains(row.SelectedTemplate, row.TemplateOptions);
    }

    private ReleaseItemRow CtRowStoring(int templateVersionId)
    {
        var draft = _releases.CreateDraftRelease("Stored " + templateVersionId, null, null);
        var suiteVersion = new SuiteManager().GetLatestPublished(new SuiteManager().GetSuiteByModality(Modalities.CT)!.Id)!.Id;
        _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = Modalities.CT, SuiteVersionId = suiteVersion, TemplateVersionID = templateVersionId } });
        var vm = new ReleasesViewModel();
        vm.SelectedRelease = vm.Releases.Single(r => r.Release.Id == draft.Id);
        return CtRow(vm);
    }

    [AvaloniaFact]
    public void A_published_stored_version_of_another_modality_is_labelled_not_available_not_retired()
    {
        var row = CtRowStoring(Published("MRI only", Modalities.MRI));

        Assert.Contains("MRI only v1", row.SelectedTemplate.Label);
        Assert.Contains("(not available for this modality)", row.SelectedTemplate.Label);
        Assert.DoesNotContain("retired", row.SelectedTemplate.Label);
    }

    [AvaloniaFact]
    public void A_stored_version_whose_row_is_missing_is_labelled_with_its_id()
    {
        var row = CtRowStoring(987654);

        Assert.Equal(987654, row.SelectedTemplate.VersionId);
        Assert.Equal("Template version 987654 (missing)", row.SelectedTemplate.Label);
    }

    [AvaloniaFact]
    public void The_Template_picker_is_disabled_while_the_suite_version_is_None()
    {
        var vm = OpenNewDraft();
        var row = CtRow(vm);
        row.SelectedOption = row.Options[0];
        Assert.Null(row.SelectedOption.VersionId);
        Assert.False(row.IsTemplateEditable);

        row.SelectedOption = row.Options[1];

        Assert.True(row.IsTemplateEditable);
    }

    [AvaloniaFact]
    public void Saving_with_no_template_selected_stores_null_instead_of_throwing()
    {
        var vm = OpenNewDraft();
        var releaseId = vm.SelectedRelease!.Release.Id;
        var row = CtRow(vm);
        row.SelectedOption = row.Options[1];
        row.SelectedTemplate = null!;

        vm.SaveDraftCommand.Execute(null);

        Assert.Null(_releases.GetItems(releaseId).Single(i => i.Modality == Modalities.CT).TemplateVersionID);
    }

    [AvaloniaFact]
    public void A_published_release_is_read_only()
    {
        var versionId = Published("CT only", Modalities.CT);
        var draft = _releases.CreateDraftRelease("Final", null, null);
        var suiteVersion = new SuiteManager().GetLatestPublished(new SuiteManager().GetSuiteByModality(Modalities.CT)!.Id)!.Id;
        _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = Modalities.CT, SuiteVersionId = suiteVersion } });
        Assert.True(_releases.PublishRelease(draft.Id).Published);

        var vm = new ReleasesViewModel();
        vm.SelectedRelease = vm.Releases.Single(r => r.Release.Id == draft.Id);
        var row = CtRow(vm);
        Assert.False(row.IsEditable);

        row.SelectedTemplate = row.TemplateOptions.Single(o => o.VersionId == versionId);
        vm.SaveDraftCommand.Execute(null);

        Assert.Null(_releases.GetItems(draft.Id).Single().TemplateVersionID);
    }

    [AvaloniaFact]
    public void The_pane_draws_a_Template_combo_for_a_row()
    {
        Published("CT only", Modalities.CT);
        var vm = OpenNewDraft();
        var pane = new ReleasesPane { DataContext = vm };
        var window = new Window { Width = 1400, Height = 800, Content = pane };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var combos = pane.GetVisualDescendants().OfType<ComboBox>()
            .Where(c => c.ItemsSource is IEnumerable<ReleaseTemplateOption>).ToList();
        Assert.NotEmpty(combos);
        Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
        Assert.True(combos[0].Bounds.Width > 0, $"combo bounds {combos[0].Bounds}");
        window.Close();
    }
}
