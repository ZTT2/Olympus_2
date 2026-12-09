using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus.Simulation.Phantoms;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>The Studies tab (step 6.2) and the New Study dialog (step 6.3).</summary>
public class StudiesTabTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    private static StudiesTabViewModel Tab(List<int>? opened = null, Action? newStudy = null) =>
        new(id => opened?.Add(id), newStudy ?? (() => { }));

    [AvaloniaFact]
    public async Task Rows_carry_the_name_detail_state_chip_and_date_and_the_footer_counts_the_storage()
    {
        using var db = TestDatabase.Create();
        SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Draft one");
        SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "Done one");
        using var tab = Tab();

        Assert.Equal(["Done one", "Draft one"], tab.Studies.Select(r => r.Name));
        Assert.Equal("Complete", tab.Studies[0].Chip.Label);
        Assert.Equal("acr-ct-464@1 · generic-ct-64@1", tab.Studies[0].Detail);
        Assert.Equal("2 studies", tab.StudySummary);
        // The folder sizes are worked out off the UI thread (6.10b): first a placeholder, then the line.
        await tab.SizesTask;
        Assert.StartsWith("2 studies · ", tab.StorageText);
        Assert.EndsWith("(not backed up)", tab.StorageText);
        Assert.False(tab.HasNoStudies);
        Assert.False(tab.HasQuotaWarning);
        Assert.False(tab.Studies[0].HasThumbnail);   // no reconstruction files on this computer
    }

    [AvaloniaFact]
    public void The_filter_narrows_the_rows_and_a_filter_that_hides_them_all_is_its_own_state()
    {
        using var db = TestDatabase.Create();
        SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Scatter on");
        SimulationPageTests.StudyIn(SimulatedStudyState.Failed, "Scatter off");
        using var tab = Tab();

        tab.FilterText = "failed";
        Assert.Equal(["Scatter off"], tab.Studies.Select(r => r.Name));
        tab.FilterText = "nothing like this";
        Assert.True(tab.NoMatches);
        Assert.False(tab.HasNoStudies);
        tab.ClearFilterCommand.Execute(null);
        Assert.Equal(2, tab.Studies.Count);
        Assert.False(tab.NoMatches);
    }

    [AvaloniaFact]
    public async Task First_run_shows_the_hero_with_the_ACR_phantom_slice_and_New_Study()
    {
        using var db = TestDatabase.Create();
        var asked = 0;
        using var tab = Tab(newStudy: () => asked++);
        Assert.True(tab.HasNoStudies);
        Assert.False(tab.NoMatches);
        Assert.Equal("0 studies", tab.StudySummary);
        for (var i = 0; i < 100 && !tab.HasHeroImage; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(tab.HasHeroImage);
        tab.NewStudyCommand.Execute(null);
        Assert.Equal(1, asked);
    }

    [AvaloniaFact]
    public void A_failed_read_shows_the_banner_and_not_the_first_run_state()
    {
        using var db = TestDatabase.Create();
        db.RenameTable("SimulatedStudies", "SimulatedStudiesGone");
        using var tab = Tab();
        Assert.True(tab.Loading.HasError);
        Assert.False(tab.HasNoStudies);

        db.RenameTable("SimulatedStudiesGone", "SimulatedStudies");
        tab.Loading.RetryCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(tab.Loading.HasError);
        Assert.True(tab.HasNoStudies);
    }

    [AvaloniaFact]
    public void Each_row_carries_its_own_reconstructions_oldest_first_and_the_folder_of_the_shown_one_when_it_is_here()
    {
        // WP-23 (A24-15): the list reads every study's reconstructions in one query; each row still gets only its own.
        using var db = TestDatabase.Create();
        var both = SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "Two reconstructions");
        var none = SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "No reconstruction");
        var one = SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "One reconstruction");
        var (standard, bone, only) = As(() => (
            SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = both, Name = "Standard", SizeBytes = 100 }, by: GlobalConfig.currentUser),
            SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = both, Name = "Bone", SizeBytes = 50, IsDefault = true }, by: GlobalConfig.currentUser),
            SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = one, Name = "Soft", SizeBytes = 7 }, by: GlobalConfig.currentUser)));
        var folder = SimulationStore.Default.ReconstructionFolder(SimulationManager.GetReconstruction(only)!.Uid);
        Directory.CreateDirectory(folder);

        using var tab = Tab();

        StudyRow Row(int id) => tab.Studies.Single(r => r.Study.Id == id);
        Assert.Equal([standard, bone], Row(both).Reconstructions.Select(r => r.Id));
        Assert.Equal(["Standard", "Bone (default)"], Row(both).ReconstructionNames);
        Assert.Null(Row(both).ReconstructionFolder);   // the default's folder is not on this computer
        Assert.Empty(Row(none).Reconstructions);
        Assert.Null(Row(none).ReconstructionFolder);
        Assert.Equal([only], Row(one).Reconstructions.Select(r => r.Id));
        Assert.Equal(folder, Row(one).ReconstructionFolder);
    }

    [AvaloniaFact]
    public void Open_hands_the_selected_study_to_the_page_and_Delete_removes_it()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Mine");
        var opened = new List<int>();
        using var tab = Tab(opened);
        Assert.False(tab.OpenCommand.CanExecute(null));
        tab.SelectedStudy = tab.Studies.Single();
        tab.OpenCommand.Execute(null);
        Assert.Equal([id], opened);

        GlobalConfig.currentUser = Pat;
        try { tab.DeleteCommand.Execute(null); }
        finally { GlobalConfig.currentUser = null; }
        Assert.True(tab.HasNoStudies);
        Assert.Null(SimulationManager.Get(id));
    }

    [AvaloniaFact]
    public void The_preview_pane_shows_the_selected_studys_recipe_and_facts()
    {
        using var db = TestDatabase.Create();
        SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "Done");
        using var tab = Tab();
        tab.SelectedStudy = tab.Studies.Single();
        Assert.Equal(["acr-ct-464@1", "generic-ct-64@1", "120 kV", "200 mAs", "Realistic"], StudyStates.RecipeOf(tab.SelectedStudy.Study).Select(p => p.Text));
        Assert.Equal(["Quality", "Seed", "Duration", "Raw data", "Reconstructions", "Created by", "Created"],
            tab.SelectedStudy.Facts.Select(f => f.Label));
        Assert.Equal("42", tab.SelectedStudy.Facts[1].Value);
        Assert.False(tab.HasPreviewImages);   // its reconstruction has no files here
    }

    [AvaloniaFact]
    public void The_tab_renders_its_list_preview_pane_and_footer()
    {
        using var db = TestDatabase.Create();
        SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Shown");
        using var tab = Tab();
        tab.SelectedStudy = tab.Studies.Single();
        var view = new StudiesTabView { DataContext = tab };
        var window = TestWindows.Show(view, 1600, 1000);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            Assert.True(view.FindControl<FilterBar>("Filters")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<Button>("PreviewOpenButton")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<TextBlock>("StorageLine")!.IsEffectivelyVisible);
            Assert.False(view.FindControl<StackPanel>("FirstRun")!.IsVisible);
            Assert.Equal("Shown", view.FindControl<TextBlock>("PreviewName")!.Text);
        }
        finally { window.Close(); }
    }

    // ------------------------------------------------------------------ New Study

    [AvaloniaFact]
    public void New_Study_offers_the_built_ins_first_preselected_with_a_prefilled_name()
    {
        using var db = TestDatabase.Create();
        var dialog = As(() => new NewStudyViewModel(null));

        Assert.Equal(BuiltInDefinitions.Phantoms.KeysAtVersion.Count, dialog.Phantoms.Count(p => p.BuiltInKey is not null));
        Assert.Equal("acr-ct-464@1", dialog.SelectedPhantom?.BuiltInKey);
        Assert.Equal("generic-ct-64@1", dialog.SelectedUnit?.BuiltInKey);
        Assert.Equal(["CT"], dialog.Modalities.Select(m => m.Name));
        Assert.False(dialog.HasModalityChoice);   // only what exists: one modality, no filter to choose
        Assert.StartsWith($"{dialog.SelectedPhantom!.Name} · {dialog.SelectedUnit!.Name} · ", dialog.Name);
        Assert.True(dialog.CreateCommand.CanExecute(null));

        dialog.SelectedPhantom = dialog.Phantoms.Single(p => p.BuiltInKey == "water-200@1");
        Assert.StartsWith(dialog.SelectedPhantom.Name, dialog.Name);
        dialog.Name = "My own name";
        dialog.SelectedPhantom = dialog.Phantoms[0];
        Assert.Equal("My own name", dialog.Name);
    }

    [AvaloniaFact]
    public void Create_saves_a_Draft_study_with_snapshots_of_the_phantom_and_unit()
    {
        using var db = TestDatabase.Create();
        var dialog = As(() => new NewStudyViewModel(null));
        dialog.Name = "First image";
        As(() => { dialog.CreateCommand.Execute(null); return 0; });

        Assert.Null(dialog.ValidationMessage);
        var study = SimulationManager.Get(dialog.CreatedStudyId!.Value)!;
        Assert.Equal(SimulatedStudyState.Draft, study.State);
        Assert.Equal("First image", study.Name);
        Assert.Equal("acr-ct-464@1", study.BuiltInPhantomKey);
        Assert.Equal("generic-ct-64@1", study.BuiltInUnitKey);
        Assert.Equal("acr-ct-464", PhantomJson.Read(study.PhantomSnapshotJson).Key);
        Assert.Equal("generic-ct-64", SimulatedUnitJson.Read(study.UnitSnapshotJson).Key);
        Assert.True(study.Seed > 0);
        Assert.Equal(["ACR-style CT phantom (464 geometry)", "Generic 64-slice CT", "120 kV", "200 mAs", "Realistic"],
            StudyStates.RecipeOf(study).Select(p => p.Text));
    }

    [AvaloniaFact]
    public void An_empty_name_is_refused_in_the_dialog()
    {
        using var db = TestDatabase.Create();
        var dialog = As(() => new NewStudyViewModel(null));
        dialog.Name = "  ";
        As(() => { dialog.CreateCommand.Execute(null); return 0; });
        Assert.Equal(SimulationManager.EmptyNameMessage, dialog.ValidationMessage);
        Assert.Null(dialog.CreatedStudyId);
    }

    [AvaloniaFact]
    public void A_saved_phantom_is_offered_after_the_built_ins()
    {
        using var db = TestDatabase.Create();
        As(() => PhantomManager.Save(new Phantom
        {
            Name = "My water", BasedOnKey = "water-200@1", DefinitionJson = PhantomJson.Write(BuiltInDefinitions.Phantoms.Latest("water-200")),
        }));
        As(() => PhantomManager.Save(new Phantom { Name = "Broken", DefinitionJson = "{\"a\":1}" }));
        var dialog = As(() => new NewStudyViewModel(null));
        Assert.Equal("My water", dialog.Phantoms[^1].Name);
        Assert.Equal("Mine", dialog.Phantoms[^1].Source);
        Assert.DoesNotContain(dialog.Phantoms, p => p.Name == "Broken");
    }

    [AvaloniaFact]
    public void The_dialog_renders_its_pickers()
    {
        using var db = TestDatabase.Create();
        var dialog = As(() => new NewStudyViewModel(null));
        var view = new NewStudyView { DataContext = dialog };
        var window = TestWindows.Show(view, 1400, 1000);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            Assert.Equal(dialog.Phantoms.Count, view.FindControl<ListBox>("PhantomList")!.ItemCount);
            Assert.Equal(1, view.FindControl<ListBox>("UnitList")!.ItemCount);
        }
        finally { window.Close(); }
    }

    [Theory]   // A24-17: whole seconds are rounded first, so the seconds never read 60
    [InlineData(59.6, "1 min 0 s")]
    [InlineData(119.6, "2 min 0 s")]
    [InlineData(65.2, "1 min 5 s")]
    [InlineData(12.4, "12 s")]
    public void The_duration_fact_never_shows_sixty_seconds(double seconds, string expected)
    {
        var row = StudyRow.From(new SimulatedStudy { Name = "Timed", DurationSeconds = seconds });
        Assert.Equal(expected, row.Facts.Single(f => f.Label == "Duration").Value);
    }
}
