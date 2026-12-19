using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The Compare tab's Other Practices section (B3.34, benchmark commons): asked only when the user presses Compare with Other Practices, and
// only when the commons is on; the request names the reference make and model, nothing else. Failures end up in CommonsMessage.
public partial class UnitTestingViewModel
{
    [ObservableProperty] private IReadOnlyList<CommonsPlace> _commonsPlaces = Array.Empty<CommonsPlace>();
    [ObservableProperty] private string? _commonsMessage;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CompareWithCommonsCommand))] private bool _isReadingCommons;

    /// <summary>The section shows for staff when the benchmark commons is on on this computer.</summary>
    public bool ShowsCommons => (GlobalConfig.currentUser is not { } user || user.CanUsePhysicistApplications) && FleetCommons.Read().Enabled;

    internal BenchmarkCommonsClient CommonsClient { get; set; } = new();

    private void ClearCommons()
    {
        CommonsPlaces = Array.Empty<CommonsPlace>();
        CommonsMessage = null;
        OnPropertyChanged(nameof(ShowsCommons));
    }

    private bool CanCompareWithCommons() => !IsReadingCommons;

    [RelayCommand(CanExecute = nameof(CanCompareWithCommons))]
    private async Task CompareWithCommons()
    {
        if (_unit is not { id: { } unitId } unit) return;
        IsReadingCommons = true;
        try
        {
            if (FleetCommons.ReferenceNameOf(unitId) is not { } reference)
            {
                CommonsMessage = "Link this unit to its reference model to compare it with other practices.";
                return;
            }

            var modality = ModalityGroup.ForModality(unit.Modality)?.Name ?? unit.Modality ?? string.Empty;
            var result = await CommonsClient.ReadAsync(FleetCommons.Read(), modality, reference.Make, reference.Model);
            if (result.Benchmarks is not { } benchmarks)
            {
                CommonsMessage = result.Message;
                return;
            }

            CommonsPlaces = PlaceAmongCommons(UnitResults, benchmarks);
            CommonsMessage = CommonsPlaces.Count == 0 ? "This unit has no numeric results to compare." : null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            CommonsMessage = "Could not read this unit's results.";
        }
        finally
        {
            IsReadingCommons = false;
        }
    }

    /// <summary>The unit's tests with their yearly means and direction, placed among the commons (pure).</summary>
    internal static List<CommonsPlace> PlaceAmongCommons(IEnumerable<ResultPoint> results, CommonsBenchmarks benchmarks)
    {
        var tests = results.Where(r => r.Value is { } v && double.IsFinite(v) && r.ImportedDate is null)
            .GroupBy(r => (Test: BenchmarkCommons.Norm(ForEachKinds.BaseId(r.TestId)), Unit: BenchmarkCommons.Norm(r.Unit)))
            .Select(g =>
            {
                var latest = g.OrderByDescending(r => r.Date).First();
                bool? higherIsBetter = (latest.LimitMin, latest.LimitMax) switch { (null, not null) => false, (not null, null) => true, _ => null };
                return new CommonsUnitTest(g.Key.Test, latest.TestName, g.Key.Unit,
                    g.GroupBy(r => r.Date.Year).ToDictionary(y => y.Key, y => y.Average(r => r.Value!.Value)), higherIsBetter);
            })
            .OrderBy(t => t.TestName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return Services.CommonsPlaces.For(tests, benchmarks);
    }
}
