using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Simulation;
using Olympus_2.Models.Training;

namespace Olympus_2.ViewModels.SimPhysics;

/// <summary>
/// The Cases tab of Sim Physics: built-in cases and the ones instructors made (SPH.15), filtered by modality family, and the case being
/// worked (<see cref="CaseSessionViewModel"/>). "Show the case file first" (SPH.03) is a view option, on by default. Physicists and
/// administrators make, edit and delete cases with the case builder (<see cref="Builder"/>).
/// </summary>
public sealed partial class CasesTabViewModel : ObservableObject
{
    public static IReadOnlyList<string> Families { get; } = ["All", "CT", "X-ray"];

    private readonly Action<string, string, bool> _notify;
    private List<PhysicsCase> _all = [];

    public CasesTabViewModel(Action<string, string, bool>? notify = null)
    {
        _notify = notify ?? ((_, _, _) => { });
        CanEditCases = GlobalConfig.currentUser?.CanUsePhysicistApplications == true;
        Reload();
    }

    public ObservableCollection<PhysicsCase> Cases { get; } = new();
    public bool CanEditCases { get; }

    [ObservableProperty] private string _family = "All";
    [ObservableProperty] private bool _caseFileFirst = true;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanChangeSelected))] private PhysicsCase? _selectedCase;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSession))] private CaseSessionViewModel? _session;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsBuilding))] private CaseBuilderViewModel? _builder;

    public bool HasSession => Session is not null && Builder is null;
    public bool IsBuilding => Builder is not null;
    public bool CanChangeSelected => CanEditCases && SelectedCase is { IsBuiltIn: false };

    /// <summary>Raised with each answered case (right or not), so the page records it toward the competencies.</summary>
    public event Action<bool>? CaseAnswered;

    partial void OnFamilyChanged(string value) => ApplyFilter();
    partial void OnCaseFileFirstChanged(bool value) => StartSession();
    partial void OnSelectedCaseChanged(PhysicsCase? value) => StartSession();
    partial void OnBuilderChanged(CaseBuilderViewModel? value) => OnPropertyChanged(nameof(HasSession));

    public void Reload()
    {
        var saved = new List<PhysicsCase>();
        try
        {
            saved = TrainingCaseStore.GetAll();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // No training tables yet (an old database before its schema step): built-in cases only.
        }

        _all = [.. PhysicsCases.BuiltIn, .. saved];
        ApplyFilter();
    }

    /// <summary>Every case, built in and saved (for the look-alike button and tests).</summary>
    public IReadOnlyList<PhysicsCase> AllCases => _all;

    private void ApplyFilter()
    {
        var key = SelectedCase?.Key;
        Cases.Clear();
        foreach (var c in _all.Where(c => Family == "All" || (Family == "CT") == (PhysicsCases.Family(c.Modality) == "CT")))
            Cases.Add(c);
        SelectedCase = Cases.FirstOrDefault(c => c.Key == key) ?? Cases.FirstOrDefault();
    }

    /// <summary>Selects the case with <paramref name="key"/> (SPH.01's look-alike); shows every family first when it is filtered out.</summary>
    public bool Select(string key)
    {
        if (_all.All(c => c.Key != key)) return false;
        if (Cases.All(c => c.Key != key)) Family = "All";
        Builder = null;
        SelectedCase = Cases.First(c => c.Key == key);
        return true;
    }

    private void StartSession()
    {
        if (Session is not null) Session.Answered -= OnAnswered;
        Session = SelectedCase is { } c ? new CaseSessionViewModel(c, CaseFileFirst) : null;
        if (Session is not null) Session.Answered += OnAnswered;
    }

    private void OnAnswered(bool right) => CaseAnswered?.Invoke(right);

    [RelayCommand]
    private void Restart() => StartSession();

    [RelayCommand]
    private void NewCase()
    {
        if (!CanEditCases) return;
        Builder = new CaseBuilderViewModel(null, SuggestedUnits(), SuggestedPhantoms(), SaveFromBuilder, () => Builder = null);
    }

    [RelayCommand]
    private void EditCase()
    {
        if (!CanChangeSelected) return;
        Builder = new CaseBuilderViewModel(SelectedCase, SuggestedUnits(), SuggestedPhantoms(), SaveFromBuilder, () => Builder = null);
    }

    [RelayCommand]
    private void DeleteCase()
    {
        if (!CanChangeSelected || SelectedCase?.Id is not { } id) return;
        var title = SelectedCase.Title;
        try
        {
            TrainingCaseStore.Delete(id);
            _notify("Delete Case", $"\"{title}\" was deleted.", true);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            _notify("Delete Case", "Could not delete the case.", false);
        }
        catch (InvalidOperationException)
        {
            _notify("Delete Case", "Could not delete the case.", false);
        }

        Reload();
    }

    private void SaveFromBuilder(PhysicsCase physicsCase)
    {
        var id = TrainingCaseStore.Save(physicsCase);
        Builder = null;
        Reload();
        Select(TrainingCaseStore.KeyOf(id));
        _notify("Save Case", $"\"{physicsCase.Title}\" is saved; other staff get it when they sync.", true);
    }

    private static IReadOnlyList<string> SuggestedUnits()
    {
        try
        {
            return SimulatedUnitManager.All().Select(u => u.Name).Concat(["CT 1 · 16-slice", "CT 2 · 64-slice", "DX room 1 · table", "Mobile X-ray"])
                .Distinct().ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return ["CT 1 · 16-slice", "CT 2 · 64-slice", "DX room 1 · table", "Mobile X-ray"];
        }
    }

    private static IReadOnlyList<string> SuggestedPhantoms()
    {
        try
        {
            return PhantomManager.All().Select(p => p.Name).Concat(["Water phantom 20 cm", "ACR CT 464", "Flat-field (no phantom)"]).Distinct().ToList();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return ["Water phantom 20 cm", "ACR CT 464", "Flat-field (no phantom)"];
        }
    }
}
