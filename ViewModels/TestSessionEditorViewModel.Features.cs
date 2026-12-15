using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Unit features in the testing dialog (Q11, glossary "Unit feature"): a test that needs something the unit lacks is Not applicable with the
/// reason, leaves the list until asked for, and needs no note. The ticks can be changed from here; an open draft then follows.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Shows the tests that don't apply to this unit too (they start hidden).</summary>
    [ObservableProperty] private bool _showMissingFeatureTests;

    private IEnumerable<TestEntryViewModel> MissingFeatureTests => Tests.Where(t => t.MissingFeature is not null);

    public bool HasMissingFeatures => MissingFeatureTests.Any();

    /// <summary>
    /// "4 tests don't apply to this unit: no AEC on the table, no tomosynthesis. No note is needed.", and the tests with readings that still
    /// need a note.
    /// </summary>
    public string MissingFeatureSummary
    {
        get
        {
            var tests = MissingFeatureTests.ToList();
            if (tests.Count == 0) return string.Empty;
            var reasons = string.Join(", ", tests.Select(t => t.MissingFeature!).Distinct(StringComparer.Ordinal));
            return $"{tests.Count.Plural("test")} {(tests.Count == 1 ? "doesn't" : "don't")} apply to this unit: {reasons}. " + (tests.Where(t => t.NeedsUnusedReadingsNote).Select(t => t.Name).ToList() is { Count: > 0 } entered
                ? $"{string.Join(", ", entered)} {(entered.Count == 1 ? "has" : "have")} readings: add a note that says why they don't count."
                : "No note is needed.");
        }
    }

    /// <summary>The ticks can change this test: an editable, unsigned test on a stored suite version that is not a trial run or an amendment.</summary>
    public bool CanChangeFeatures => CanEdit && !IsTrial && !IsSigned && _stamp?.SuiteVersionId is not null && Unit.id is not null;

    partial void OnShowMissingFeatureTestsChanged(bool value)
    {
        foreach (var entry in Tests) entry.RefreshReviewFocus();
    }

    /// <summary>Called when the results were worked out again: the summary line and each hidden card follow.</summary>
    internal void RefreshMissingFeatures()
    {
        OnPropertyChanged(nameof(HasMissingFeatures));
        OnPropertyChanged(nameof(MissingFeatureSummary));
        foreach (var entry in MissingFeatureTests) entry.RefreshReviewFocus();
    }

    /// <summary>Unit Features…: the ticks of this unit, over the testing dialog.</summary>
    [RelayCommand]
    private void OpenUnitFeatures()
    {
        if (!CanChangeFeatures) return;
        InnerDialog.Register<Views.UnitFeaturesDialogView, UnitFeaturesDialogViewModel>();
        Units? fresh = null;
        SuiteDefinition? definition = null;
        if (Attempt(() => (fresh, definition) = (EquipmentManager.GetUnit(Unit.id!.Value), StoredDefinition()), "The unit could not be read.") is { } problem || fresh is null)
        {
            InfoMessage = "The unit could not be read, so its features can't be changed now.";
            return;
        }

        InnerDialog.CreateDialog(new UnitFeaturesDialogViewModel(InnerDialog, fresh, definition, Tests.Where(t => t.HasReadings).Select(t => t.Definition.Id).ToHashSet())).WithSuccessCallback(vm => UseFeatures(vm.Saved)).Dismissible().Show();
    }

    /// <summary>The card's "This Unit Has It": ticks the missing feature on the unit, and the test applies again.</summary>
    internal void TickFeatureOf(TestEntryViewModel entry)
    {
        if (!CanChangeFeatures || entry.MissingFeature is not { } reason) return;
        string? features = null;
        InfoMessage = Attempt(() =>
        {
            var unit = EquipmentManager.GetUnit(Unit.id!.Value) ?? throw new InvalidOperationException("That unit no longer exists.");
            unit.Features = UnitFeatures.WithFeature(unit, reason, StoredDefinition()?.Tests);
            EquipmentManager.EditUnit(unit);
            features = unit.Features;
        }, "The unit's features could not be saved.");
        if (InfoMessage is null) UseFeatures(features);
    }

    /// <summary>The card's "Test It Anyway": this test only; the unit's features stay as they are.</summary>
    internal void TestAnyway(TestEntryViewModel entry)
    {
        if (!entry.CanTestAnyway || _stamp is null) return;
        _stamp.UnitAttributes = UnitFeatures.WithoutReason(_stamp.UnitAttributes, entry.Definition.Id);
        ReadSnapshotAgain();
    }

    private SuiteDefinition? StoredDefinition() => SuiteManager.GetVersion(_stamp?.SuiteVersionId)?.ParseDefinition();

    /// <summary>The unit's features changed while its draft is open: the draft's snapshot and results follow (nothing else of the snapshot changes).</summary>
    internal void UseFeatures(string? features)
    {
        Unit.Features = features;
        if (_stamp is null) return;
        var failure = Attempt(() =>
        {
            if (StoredDefinition() is not { } definition) return;
            var attributes = UnitFeatures.Apply(UnitAttributeReader.ValuesFor(Unit), Unit, definition);
            _stamp.UnitAttributes = UnitFeatures.Restamp(_stamp.UnitAttributes, attributes, Unit.Modality);
        }, "This test could not be updated for the unit's features.");
        if (failure is not null) InfoMessage = failure;
        ReadSnapshotAgain();
    }

    private void ReadSnapshotAgain()
    {
        _unitAttributes = UnitAttributeReader.FromSnapshot(_stamp!.UnitAttributes, _stamp.UnitType);
        EvaluateAll();
        RefreshMissingFeatures();
        OnPropertyChanged(nameof(VisibleTests));
    }
}

public partial class TestEntryViewModel
{
    /// <summary>What the unit lacks for this test ("no dual focal spot"), or null when the test applies (Q11).</summary>
    public string? MissingFeature => SuiteResult?.MissingFeature;

    public bool IsFeatureMissing => MissingFeature is not null;

    /// <summary>The test holds a reading or answer of its own, or an input page has one that it reads.</summary>
    internal bool HasReadings => TestResult.HasReading(Values()) || PageReadings.Entered(Values(), _owner.ItemsReadBy(this));

    /// <summary>It has readings that don't count because the unit lacks a feature, and no note says why (the check before signing asks for one).</summary>
    internal bool NeedsUnusedReadingsNote => IsFeatureMissing && HasReadings && string.IsNullOrWhiteSpace(Notes);

    partial void OnNotesChanged(string? value)
    {
        if (IsFeatureMissing) _owner.RefreshMissingFeatures();
    }

    /// <summary>"N/A · no dual focal spot".</summary>
    public string MissingFeatureText => MissingFeature is { } reason ? UnitFeatures.NotApplicableText(reason) : string.Empty;

    public bool CanTickFeature => IsFeatureMissing && _owner.CanChangeFeatures;
    public bool CanTestAnyway => IsFeatureMissing && CanEdit && !_owner.IsSigned;

    /// <summary>The test asks for readings: not marked Not performed and the unit has what it needs.</summary>
    public bool TakesReadings => !NotPerformed && !IsFeatureMissing;

    [RelayCommand]
    private void TickFeature() => _owner.TickFeatureOf(this);

    [RelayCommand]
    private void TestAnyway() => _owner.TestAnyway(this);

    private void RefreshMissingFeature(string? before)
    {
        if (before == MissingFeature) return;
        foreach (var name in new[]
                 {
                     nameof(MissingFeature), nameof(IsFeatureMissing), nameof(MissingFeatureText), nameof(CanTickFeature), nameof(CanTestAnyway),
                     nameof(TakesReadings), nameof(IsShownInReview), nameof(ShowPropagatedReason)
                 }) OnPropertyChanged(name);
        _owner.RefreshMissingFeatures();
    }

    /// <summary>The "why not performed" line, except for a missing feature, which has its own.</summary>
    public bool ShowPropagatedReason => IsPropagatedNotPerformed && !IsFeatureMissing;
}
