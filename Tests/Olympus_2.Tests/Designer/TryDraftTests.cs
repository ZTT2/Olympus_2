using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>Try This Draft On Unit (a trial run on the draft's working definition) and Add To Release at the end of publish.</summary>
public sealed class TryDraftTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Sites _site;

    public TryDraftTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        _site = _db.AddSiteAndUnit().Site;
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private Units AddCt(string make, string model, string serial)
    {
        EquipmentManager.AddUnit(new Units { SiteID = _site.SiteID, Modality = Modalities.CT, Make = make, Model = model, SerialNumber = serial });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private SuiteVersion NewCtDraft()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        return SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)!.Id);
    }

    private SuiteDraftViewModel OpenDraft(SuiteVersion draft) =>
        new(draft.Id, SuiteDefinition.FromJson(draft.Definition));

    private long Count(string table) => SuiteTestHelpers.Scalar(_db, $"SELECT COUNT(*) FROM {table}");

    // ------------------------------------------------------------------ Try This Draft On Unit

    [AvaloniaFact]
    public void The_trial_dialog_is_a_trial_with_the_drafts_tests_including_an_unsaved_limit_edit_and_saves_nothing()
    {
        var unit = AddCt("Siemens", "Somatom", "CT-1");
        var draft = NewCtDraft();
        var vm = OpenDraft(draft);
        var test = vm.Definition.Tests.First(t => t.Limits is { } l && (l.Min != null || l.Max != null));
        test.Limits!.Max = "123";
        vm.MarkEdited(null);
        Assert.True(vm.IsDirty);
        var before = (Count("TestSessions"), Count("TestResults"), Count("TestSuiteVersions"));

        var editor = vm.BuildTrialDialog(new DialogManager(), unit);

        Assert.True(editor.IsTrial);
        Assert.Equal(SessionMode.Trial, editor.Mode);
        var shown = editor.Tests.Select(t => t.SuiteTest!.Id).ToList();
        Assert.Equal(vm.Definition.Tests.Select(t => t.Id), shown);
        Assert.Equal("123", editor.Tests.Single(t => t.SuiteTest!.Id == test.Id).SuiteTest!.Limits!.Max);
        Assert.Equal(before, (Count("TestSessions"), Count("TestResults"), Count("TestSuiteVersions")));
        // The edit is still unsaved: the stored draft has the old limit.
        Assert.NotEqual("123", SuiteDefinition.FromJson(SuiteManager.GetVersion(draft.Id)!.Definition).Find(test.Id)!.Limits!.Max);
    }

    [AvaloniaFact]
    public void A_make_layer_in_the_draft_applies_to_a_unit_of_that_make_but_not_to_another()
    {
        var siemens = AddCt("Siemens", "Somatom", "CT-S");
        var ge = AddCt("GE", "Revolution", "CT-G");
        var draft = NewCtDraft();
        var vm = OpenDraft(draft);
        var removedId = vm.Definition.Tests[0].Id;
        vm.Definition.Overrides.Add(new OverrideLayer { Make = "Siemens", Ops = { new OverrideOp { Op = OverrideOp.Remove, Id = removedId } } });

        var forSiemens = vm.BuildTrialDialog(new DialogManager(), siemens);
        var forGe = vm.BuildTrialDialog(new DialogManager(), ge);

        Assert.DoesNotContain(forSiemens.Tests, t => t.SuiteTest!.Id == removedId);
        Assert.Contains(forGe.Tests, t => t.SuiteTest!.Id == removedId);
        Assert.Equal(forGe.Tests.Count - 1, forSiemens.Tests.Count);
    }

    [AvaloniaFact]
    public void A_draft_with_problems_still_opens_and_the_picker_counts_them()
    {
        var unit = AddCt("Siemens", "Somatom", "CT-1");
        var draft = NewCtDraft();
        var vm = OpenDraft(draft);
        vm.Definition.Overrides.Add(new OverrideLayer { Make = string.Empty });
        vm.Revalidate();
        Assert.True(vm.ErrorCount > 0);

        var editor = vm.BuildTrialDialog(new DialogManager(), unit);
        var picker = new TryDraftViewModel(new DialogManager(), vm.Definition, "CT", vm.Problems);

        Assert.True(editor.IsTrial);
        Assert.True(picker.HasProblemsNote);
        Assert.Contains("error", picker.ProblemsNote);
    }

    [AvaloniaFact]
    public void The_picker_lists_only_units_of_the_modality_filters_them_and_needs_a_choice_to_start()
    {
        AddCt("Siemens", "Somatom", "CT-S");
        AddCt("GE", "Revolution", "CT-G");
        var picker = new TryDraftViewModel(new DialogManager(), new SuiteDefinition(), "CT");

        Assert.Equal(2, picker.Rows.Count);   // the X-ray room unit made by the test setup is not listed
        Assert.False(picker.HasProblemsNote);
        Assert.False(picker.StartCommand.CanExecute(null));
        picker.SearchText = "revolution";
        Assert.Single(picker.Rows);
        picker.SelectedRow = picker.Rows[0];
        Assert.True(picker.StartCommand.CanExecute(null));
        Assert.Equal("CT-G", picker.SelectedUnit!.SerialNumber);
        picker.SearchText = "nothing like it";
        Assert.True(picker.IsEmpty);
        Assert.Null(picker.SelectedUnit);
    }

    [AvaloniaFact]
    public void Try_on_unit_without_a_dialog_manager_does_nothing()
    {
        var vm = OpenDraft(NewCtDraft());
        vm.TryOnUnitCommand.Execute(null);
        Assert.NotNull(vm.TryOnUnitCommand);
    }

    // ------------------------------------------------------------------ Add To Release

    private PublishSuiteViewModel PublishDraft(SuiteVersion draft)
    {
        var vm = new PublishSuiteViewModel(new DialogManager(), draft.Id) { ChangeNote = "Second version" };
        foreach (var w in vm.Warnings) w.IsAcknowledged = true;
        vm.PublishCommand.Execute(null);
        Assert.True(vm.HasPublished);
        return vm;
    }

    [AvaloniaFact]
    public void Add_to_release_puts_the_published_version_into_the_chosen_draft_release_and_keeps_its_other_items()
    {
        var ct = SuiteManager.GetSuiteByModality("CT")!;
        var other = SuiteManager.GetSuites().First(s => s.Modality != "CT");
        var oldCt = SuiteManager.GetLatestPublished(ct.Id)!;
        var otherVersion = SuiteManager.GetLatestPublished(other.Id)!;
        var spring = ReleaseManager.CreateDraftRelease("Spring 2027", "Spring notes", null);
        ReleaseManager.SaveDraftRelease(spring.Id, spring.Name, spring.Notes, spring.ReportTemplate, new[]
        {
            new ReleaseItem { Modality = "CT", SuiteVersionId = oldCt.Id },
            new ReleaseItem { Modality = other.Modality, SuiteVersionId = otherVersion.Id }
        });
        var draft = NewCtDraft();

        var vm = PublishDraft(draft);

        Assert.Contains(vm.AvailableDraftReleases, c => c.Release?.Id == spring.Id);
        Assert.True(vm.AvailableDraftReleases.Last().IsCreateNext);
        vm.SelectedRelease = vm.AvailableDraftReleases.Single(c => c.Release?.Id == spring.Id);
        Assert.False(vm.CreateNextRelease);
        vm.AddToReleaseCommand.Execute(null);

        var items = ReleaseManager.GetItems(spring.Id);
        Assert.Equal(2, items.Count);
        Assert.Equal(draft.Id, items.Single(i => i.Modality == "CT").SuiteVersionId);
        Assert.Equal(otherVersion.Id, items.Single(i => i.Modality == other.Modality).SuiteVersionId);
        var saved = ReleaseManager.GetRelease(spring.Id)!;
        Assert.Equal("Spring notes", saved.Notes);
        Assert.Equal(spring.ReportTemplate, saved.ReportTemplate);
        Assert.Equal(SuiteStates.Draft, saved.State);
        Assert.Contains("Spring 2027", vm.ReleaseNotice);
        Assert.True(vm.HasReleaseNotice);
        Assert.False(vm.AddToReleaseCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Create_next_release_makes_a_new_draft_release_holding_the_published_version()
    {
        var releasesBefore = ReleaseManager.GetReleases().Count;
        var draft = NewCtDraft();

        var vm = PublishDraft(draft);

        Assert.True(vm.CreateNextRelease);   // no draft release exists yet, so the create entry is chosen
        vm.AddToReleaseCommand.Execute(null);

        var all = ReleaseManager.GetReleases();
        Assert.Equal(releasesBefore + 1, all.Count);
        var created = all.Last();
        Assert.Equal(SuiteStates.Draft, created.State);
        Assert.StartsWith("Release ", created.Name);
        Assert.Equal(draft.Id, ReleaseManager.GetItems(created.Id).Single(i => i.Modality == "CT").SuiteVersionId);
        Assert.Contains(created.Name, vm.ReleaseNotice);
    }

    [AvaloniaFact]
    public void Nothing_is_added_to_a_release_unless_add_to_release_is_clicked()
    {
        var spring = ReleaseManager.CreateDraftRelease("Spring 2027", null, null);
        var releasesBefore = ReleaseManager.GetReleases().Count;
        var itemsBefore = Count("ReleaseItems");
        var draft = NewCtDraft();

        var vm = PublishDraft(draft);
        vm.CancelCommand.Execute(null);

        Assert.Equal(releasesBefore, ReleaseManager.GetReleases().Count);
        Assert.Equal(itemsBefore, Count("ReleaseItems"));
        Assert.Empty(ReleaseManager.GetItems(spring.Id));
        Assert.Empty(vm.ReleaseNotice);
        Assert.False(vm.IsAddedToRelease);
        Assert.Equal(SuiteStates.Published, SuiteManager.GetVersion(draft.Id)!.State);
    }

    // ------------------------------------------------------------------ Renders

    [AvaloniaFact]
    public void The_try_draft_sheet_body_draws_its_unit_list_with_the_scope_line()
    {
        AddCt("Siemens", "Somatom", "CT-S");
        AddCt("GE", "Revolution", "CT-G");
        var vm = new TryDraftViewModel(_ => { }, new SuiteDefinition(), "CT");
        var view = new TryDraftView { DataContext = vm };
        var window = TestWindows.Show(view, 480, 700);

        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "UnitList");
        Assert.Equal(2, list.GetVisualDescendants().OfType<ListBoxItem>().Count());
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Siemens Somatom · CT-S", texts);
        Assert.Contains(texts, t => t is not null && t.StartsWith("Showing units at: All sites."));
        Assert.Single(view.GetVisualDescendants().OfType<FilterBar>());
        window.Close();
    }

    [AvaloniaFact]
    public void The_picker_lists_recently_tested_units_first_and_the_site_chip_scopes_it()
    {
        var never = AddCt("Siemens", "Somatom", "CT-S");
        EquipmentManager.AddUnit(new Units { SiteID = _site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "CT-G",
            LastTested = DateTime.Today.AddDays(-3) });
        var north = _db.AddSiteAndUnit("North Clinic", "XR-N").Site;
        EquipmentManager.AddUnit(new Units { SiteID = north.SiteID, Modality = Modalities.CT, Make = "Canon", Model = "Aquilion", SerialNumber = "CT-N" });

        var picker = new TryDraftViewModel(_ => { }, new SuiteDefinition(), "CT");
        Assert.Equal("CT-G", picker.Rows[0].Unit.SerialNumber);   // tested three days ago
        Assert.Equal("Never tested", picker.Rows.Single(r => r.Unit.SerialNumber == never.SerialNumber).LastTested);
        Assert.Equal(3, picker.Rows.Count);
        Assert.Equal("All sites", picker.ScopeText);

        picker.Filters.Chip(TryDraftViewModel.SiteKey)!.Choose("North Clinic");
        Assert.Equal("North Clinic", picker.ScopeText);
        Assert.Equal("CT-N", Assert.Single(picker.Rows).Unit.SerialNumber);
        picker.Filters.ClearAll();
        Assert.Equal(3, picker.Rows.Count);
    }

    [AvaloniaFact]
    public void Try_on_unit_opens_the_picker_as_a_side_sheet_and_Cancel_or_Start_closes_it()
    {
        var unit = AddCt("Siemens", "Somatom", "CT-S");
        var vm = OpenDraft(NewCtDraft());
        var dialog = new DialogManager();
        vm.DialogProvider = () => dialog;

        vm.TryOnUnitCommand.Execute(null);
        Assert.True(vm.IsTrySheetOpen);
        vm.Trying!.CancelCommand.Execute(null);
        Assert.False(vm.IsTrySheetOpen);

        vm.TryOnUnitCommand.Execute(null);
        var picker = vm.Trying!;
        picker.SelectedRow = picker.Rows.Single(r => r.Unit.SerialNumber == unit.SerialNumber);
        picker.StartCommand.Execute(null);
        Assert.False(vm.IsTrySheetOpen);
        Assert.Null(vm.Trying);
    }

    [AvaloniaFact]
    public void The_publish_dialog_shows_the_add_to_release_section_after_a_publish()
    {
        var spring = ReleaseManager.CreateDraftRelease("Spring 2027", null, null);
        var draft = NewCtDraft();
        var vm = new PublishSuiteViewModel(new DialogManager(), draft.Id) { ChangeNote = "Second version" };
        foreach (var w in vm.Warnings) w.IsAcknowledged = true;
        var view = new PublishSuiteView { DataContext = vm };
        var window = TestWindows.Show(view, 800, 800);

        var section = view.GetVisualDescendants().OfType<Border>().Single(p => p.Name == "AddToReleaseSection");
        Assert.False(section.IsEffectivelyVisible);

        vm.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
        Assert.True(section.IsEffectivelyVisible);
        Assert.True(section.Bounds.Height > 0, $"section bounds {section.Bounds}");
        var combo = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ReleaseCombo");
        Assert.Equal(2, combo.ItemCount);   // Spring 2027 and "Create next release"
        Assert.Equal(spring.Id, ((ReleaseChoice)combo.SelectedItem!).Release!.Id);
        var add = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AddToReleaseButton");
        Assert.Contains("Add To Release", add.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.True(add.IsEffectivelyVisible && add.IsEffectivelyEnabled);
        // The sheet around the body (TST-08) shows Close and no Publish once published.
        Assert.Equal("Close", vm.CancelText);
        Assert.Null(vm.SheetPrimaryCommand);
        window.Close();
    }
}
