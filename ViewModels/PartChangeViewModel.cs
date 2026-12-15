using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// New software or parts seen on a unit's images (Q13), on the unit's Overview and the testing dialog's Images tab: what changed, then
/// *Update Unit* (writes the fields), *Plan Post-service Test* (a calendar task for the unit) and *Not a Change*. Nothing is written
/// until one of them is clicked.
/// </summary>
public sealed partial class PartChangeViewModel : ViewModelBase
{
    private Units? _unit;
    private int _request;

    /// <summary>What *Not a Change* and *Update Unit* changed on the unit; the page reads it again.</summary>
    public event Action<Units>? UnitUpdated;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown), nameof(HasChanges), nameof(Title), nameof(Lines), nameof(CanUpdate), nameof(CanPlan))]
    private IReadOnlyList<PartChange> _changes = Array.Empty<PartChange>();

    /// <summary>The changes already written on the unit while the test question is still open.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsShown), nameof(Title), nameof(Lines), nameof(CanPlan), nameof(IsAsking))]
    private IReadOnlyList<PartChange> _written = Array.Empty<PartChange>();

    [ObservableProperty] private DateTime? _testDate = DateTime.Today;

    /// <summary>What the last button did, or why it could not.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsShown))] private string? _message;

    public bool HasChanges => Changes.Count > 0;
    public bool IsShown => HasChanges || Written.Count > 0 || Message is not null;

    /// <summary>The unit was updated and the question is left: is a post-service test due?</summary>
    public bool IsAsking => Written.Count > 0;

    private IReadOnlyList<PartChange> Current => HasChanges ? Changes : Written;

    public string Title => IsAsking && !HasChanges ? "Unit updated. Is a post-service test due?"
        : Current.Any(c => c.IsChange) ? "The images show a change on this unit"
        : Current.Count > 0 ? "The images name parts this unit has no record of" : "Parts of this unit";

    public string Lines => string.Join(Environment.NewLine, Current.Select(c => c.Text));

    public bool CanUpdate => HasChanges && ClientAccess.CanEdit(GlobalConfig.currentUser);
    public bool CanPlan => Current.Any(c => c.IsChange) && ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>Looks at the unit's saved images again (null: no unit shown).</summary>
    public async Task LoadAsync(Units? unit)
    {
        var request = ++_request;
        if (unit?.id != _unit?.id)
        {
            Written = Array.Empty<PartChange>();
            Changes = Array.Empty<PartChange>();
            Message = null;
            TestDate = DateTime.Today;
        }

        _unit = unit;
        if (unit is null) return;
        IReadOnlyList<PartChange>? found = null;
        if (await AttemptAsync(async () => found = await Loader.Heavy(() => ImageSeriesManager.PartChangesOf(unit)), "Could not read the unit's images.") is not null) return;
        if (request == _request && found is not null) Changes = found;
    }

    [RelayCommand]
    private void UpdateUnit()
    {
        if (!CanUpdate || _unit?.id is not { } unitId) return;
        var changes = Changes;
        Units? saved = null;
        Message = Attempt(() => saved = ImageSeriesManager.UpdateUnitParts(unitId, changes), "The unit could not be updated.");
        if (saved is null) return;
        _unit = saved;
        Written = changes.Where(c => c.IsChange).ToList();
        Changes = Array.Empty<PartChange>();
        if (!IsAsking) Message = "Unit updated.";
        UnitUpdated?.Invoke(saved);
    }

    /// <summary>*Plan Post-service Test*: a calendar task for the unit on the chosen day, unless its test is already planned.</summary>
    [RelayCommand]
    private void PlanTest()
    {
        if (!CanPlan || _unit is not { } unit) return;
        if (TestDate is not { } day || day.Date < DateTime.Today)
        {
            Message = "Choose a day from today on.";
            return;
        }

        int? task = null;
        var reason = "Post-service test (test type Post-repair). " + string.Join(" ", Current.Where(c => c.IsChange).Select(c => c.Text));
        var problem = Attempt(() => task = RetestBooking.Book(unit, null, day.Date,
            GlobalConfig.currentUser ?? throw new UnauthorizedAccessException("Sign in to plan the test."), reason), "The test could not be planned.");
        if (problem is null) Written = Array.Empty<PartChange>();
        Message = problem ?? (task is null ? "The unit's test is already on the calendar." : $"Post-service test planned for {day.ToIsoDay()}.");
    }

    /// <summary>*Not a Change* (the values are not asked about again), or *Not Due* once the unit was updated.</summary>
    [RelayCommand]
    private void Dismiss()
    {
        if (HasChanges)
        {
            var changes = Changes;
            Message = Attempt(() => ImageSeriesManager.MarkPartsChecked(changes), "That could not be saved.");
            if (Message is not null) return;
            Changes = Array.Empty<PartChange>();
        }

        Written = Array.Empty<PartChange>();
        Message = null;
    }

    public const string NotAChange = "Not a Change";
}
