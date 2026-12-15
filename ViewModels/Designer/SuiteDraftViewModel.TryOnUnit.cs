using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Try draft on unit: the unit picker side sheet and the trial run's testing dialog (spec section 8.4).</summary>
public partial class SuiteDraftViewModel
{
    /// <summary>
    /// Gives the dialog manager Try This Draft On Unit opens its dialogs on. The Test Suites page sets it; with none (the default)
    /// <see cref="TryOnUnitCommand"/> does nothing.
    /// </summary>
    public Func<ShadUI.DialogManager?>? DialogProvider { get; set; }

    /// <summary>
    /// Builds the testing dialog of a trial run (spec section 8.4) for a unit: the draft's current working definition (<see cref="Definition"/>,
    /// including edits not yet saved, so no save is needed first) resolved for the unit's make, model and unit attributes with the draft's
    /// override layers, on a test session that exists only in memory. Nothing is written to the database: no test session, result or suite version.
    /// </summary>
    /// <param name="dialog">The dialog manager that will show the testing dialog.</param>
    /// <param name="unit">The unit to try the draft on.</param>
    /// <returns>The testing dialog view model in <see cref="SessionMode.Trial"/>.</returns>
    public TestSessionEditorViewModel BuildTrialDialog(ShadUI.DialogManager dialog, Olympus_2.Models.Units unit)
    {
        // A copy, so a later edit of the draft cannot change a dialog that is already open.
        var definition = SuiteDefinition.FromJson(Definition.ToJson());
        var attributes = UnitFeatures.Apply(UnitAttributeReader.ValuesFor(unit), unit, definition);
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, attributes);
        var version = SuiteManager.GetVersion(VersionId) ?? new SuiteVersion { Id = VersionId };
        var suite = SuiteManager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId);
        // For-each tests (D119) repeat for the trial unit's fitted components, as in a real session.
        var snapshot = ForEachExpander.WithComponents(UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(definition)),
            unit, resolved, definition, attributes);
        resolved = ForEachExpander.Expand(resolved, snapshot);
        var assignment = new SuiteAssignment(version, null, TrialSource, resolved.Make, resolved.Model, null, suite, resolved, snapshot);
        var unitType = Olympus_2.Data.Modalities.Normalize(unit.Modality) ?? unit.Modality ?? string.Empty;
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, unitType, TestSession.TestTypes[0], DateTime.Today,
            Olympus_2.Data.GlobalConfig.currentUser?.DisplayName, assignment);
        var site = unit.SiteID is { } siteId ? Olympus_2.Models.EquipmentManager.GetSite(siteId) : null;
        return new TestSessionEditorViewModel(dialog, site ?? new Olympus_2.Models.Sites { Name = string.Empty }, unit, resolved, session,
            false, SessionMode.Trial);
    }

    /// <summary>The assignment source a trial run's in-memory test session carries; it is never stored.</summary>
    private const string TrialSource = "trial";

    /// <summary>The unit picker while it is open as a side sheet in the designer frame (TST-09); null when closed.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsTrySheetOpen))] private TryDraftViewModel? _trying;

    /// <summary>True while the Try draft on unit side sheet is open.</summary>
    public bool IsTrySheetOpen => Trying is not null;

    /// <summary>
    /// Try draft on unit…: opens the unit picker as a side sheet beside the draft (TST-09), then, on Start trial run, the testing dialog
    /// in trial mode on the chosen unit. A draft with problems still opens (the formula engine never throws); the picker notes how many
    /// problems there are. With no dialog manager (the testing dialog has nowhere to open) it does nothing.
    /// </summary>
    [RelayCommand]
    private void TryOnUnit()
    {
        if (DialogProvider?.Invoke() is null) return;
        EnsureValidated();
        TryDraftViewModel? picker = null;
        picker = new TryDraftViewModel(start => CloseTrySheet(picker!, start), Definition, _modality ?? string.Empty, Problems);
        Trying = picker;
    }

    /// <summary>Closes the picker sheet; with <paramref name="start"/> it opens the trial run's testing dialog on the chosen unit.</summary>
    private void CloseTrySheet(TryDraftViewModel picker, bool start)
    {
        if (ReferenceEquals(Trying, picker)) Trying = null;
        if (!start || picker.SelectedUnit is not { } unit || DialogProvider?.Invoke() is not { } dialog) return;
        RegisterDialogs(dialog);
        dialog.CreateDialog(BuildTrialDialog(dialog, unit)).Show();
    }

    /// <summary>Registers the testing dialog before it is opened; a registration the page already made is left as it is.</summary>
    private static void RegisterDialogs(ShadUI.DialogManager dialog)
    {
        try { dialog.Register<Olympus_2.Views.TestSessionEditorView, TestSessionEditorViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
    }
}
