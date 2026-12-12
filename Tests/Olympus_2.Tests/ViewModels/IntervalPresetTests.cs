using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Interval presets (ADM.08): what a preset changes, applying it in one step, and its Undo.</summary>
public class IntervalPresetTests
{
    [Fact]
    public void A_preset_changes_only_the_modalities_it_names_that_differ()
    {
        var current = new Dictionary<string, int> { [Modalities.CT] = 24, [Modalities.MRI] = 12, [Modalities.XRayRoom] = 6 };
        var changes = IntervalPresets.ChangesFor(IntervalPresets.AcrAnnual, current);

        Assert.Contains(changes, c => c is { Modality: Modalities.CT, Was: 24, Months: 12 });
        Assert.DoesNotContain(changes, c => c.Modality == Modalities.MRI);         // already 12
        Assert.DoesNotContain(changes, c => c.Modality == Modalities.XRayRoom);    // not in the preset
        Assert.Equal("CT: 24 → 12 months", changes.Single(c => c.Modality == Modalities.CT).Text);
    }

    [Fact]
    public void The_built_in_presets_are_federal_and_accreditation_rules_only()
    {
        Assert.Equal(new[] { IntervalPresets.Mqsa, IntervalPresets.AcrAnnual }, IntervalPresets.BuiltIn);
        Assert.Equal(new[] { Modalities.MammoRoom }, IntervalPresets.Mqsa.Months.Keys);
        Assert.All(IntervalPresets.BuiltIn.SelectMany(p => p.Months.Keys), m => Assert.Contains(m, Modalities.All));
    }

    [Fact]
    public void Applying_a_preset_saves_audits_and_restores()
    {
        using var db = TestDatabase.Create();
        TestSchedule.SetInterval(Modalities.CT, 24);
        TestSchedule.SetInterval(Modalities.XRayRoom, 6);

        var changes = IntervalPresets.Apply(IntervalPresets.AcrAnnual);
        var after = TestSchedule.GetIntervals();
        Assert.Equal(12, after[Modalities.CT]);
        Assert.Equal(6, after[Modalities.XRayRoom]);                                // custom edits outside the preset remain
        Assert.Single(changes);                                                     // the others were already 12 (the default)
        Assert.Contains(AuditTrail.For(TestSchedule.AuditEntity, Modalities.CT), e => e.NewValue == "12");

        IntervalPresets.Restore(changes);
        Assert.Equal(24, TestSchedule.GetIntervals()[Modalities.CT]);
        Assert.Empty(IntervalPresets.Apply(IntervalPresets.Mqsa));                  // mammography is already 12
    }

    [AvaloniaFact]
    public void The_practice_tab_previews_and_applies_a_preset_with_undo()
    {
        using var db = TestDatabase.Create();
        IUndoableAction? offered = null;
        var previousToast = UndoOffers.Toast;
        UndoOffers.Toast = a => offered = a;
        try
        {
            SignInAsAdmin(db);
            TestSchedule.SetInterval(Modalities.MRI, 36);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.PracticeTab;
            Assert.False(page.ApplyIntervalPresetCommand.CanExecute(null));

            page.SelectedIntervalPreset = IntervalPresets.AcrAnnual;
            Assert.Equal("MRI: 36 → 12 months", Assert.Single(page.IntervalPresetChanges).Text);
            Assert.StartsWith("Changes 1 interval.", page.IntervalPresetSummary, StringComparison.Ordinal);
            Assert.True(page.ApplyIntervalPresetCommand.CanExecute(null));

            page.ApplyIntervalPresetCommand.Execute(null);
            Assert.Equal(12, TestSchedule.GetIntervals()[Modalities.MRI]);
            Assert.NotNull(offered);

            offered!.Undo();
            Assert.Equal(36, TestSchedule.GetIntervals()[Modalities.MRI]);
            page.Dispose();
        }
        finally
        {
            UndoOffers.Toast = previousToast;
            GlobalConfig.currentUser = null;
        }
    }
}
