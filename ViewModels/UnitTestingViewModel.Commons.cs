using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The Compare tab's Other Practices section (B3.34, benchmark commons): asked only when the user presses Compare with Other Practices, and
// only when the commons is on; the request names the make and model, nothing else.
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
        if (_unit is not { } unit || string.IsNullOrWhiteSpace(unit.Make) || string.IsNullOrWhiteSpace(unit.Model)) return;
        var modality = ModalityGroup.ForModality(unit.Modality)?.Name ?? unit.Modality ?? string.Empty;
        IsReadingCommons = true;
        try
        {
            var result = await CommonsClient.ReadAsync(FleetCommons.Read(), modality, unit.Make, unit.Model);
            if (result.Benchmarks is not { } benchmarks)
            {
                CommonsMessage = result.Message;
                return;
            }

            CommonsPlaces = PlaceAmongCommons(UnitResults, benchmarks);
            CommonsMessage = CommonsPlaces.Count == 0 ? "This unit has no numeric results in the last year with a value to compare." : null;
        }
        finally
        {
            IsReadingCommons = false;
        }
    }

    /// <summary>The unit's mean per test in its latest year with results, placed among the commons (pure apart from the lookup).</summary>
    internal static List<CommonsPlace> PlaceAmongCommons(IEnumerable<ResultPoint> results, Olympus.Sync.Contracts.CommonsBenchmarks benchmarks)
    {
        var values = results.Where(r => r.Value is { } v && double.IsFinite(v) && r.ImportedDate is null)
            .GroupBy(r => ForEachKinds.BaseId(r.TestId), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var year = g.Max(r => r.Date.Year);
                var latest = g.Where(r => r.Date.Year == year).ToList();
                return (TestId: g.Key, TestName: latest[0].TestName, Value: latest.Average(r => r.Value!.Value));
            })
            .OrderBy(v => v.TestName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return Services.CommonsPlaces.For(values, benchmarks);
    }
}
