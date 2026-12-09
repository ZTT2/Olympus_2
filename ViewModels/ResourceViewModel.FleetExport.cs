using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The header's Fleet Export…: anonymised results by make and model, as a CSV file (administrators and physicists).</summary>
public partial class ResourceViewModel
{
    /// <summary>Fleet Export is for administrators and physicists (nobody signed in is the test suite).</summary>
    public bool CanExportFleet => GlobalConfig.currentUser is not { } user || user.CanUsePhysicistApplications;

    /// <summary>Asks for the modality, months and Aggregate by model, then where to save the CSV file.</summary>
    [RelayCommand]
    private void ExportFleet()
    {
        if (!CanExportFleet) return;
        var request = new FleetExportViewModel(Dialog, DateTime.Today);
        Dialog.CreateDialog(request)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is { } chosen) _ = SaveFleetExportAsync(chosen);
            })
            .Dismissible()
            .Show();
    }

    private Task SaveFleetExportAsync(FleetExportRequest request) =>
        TryAsync("Fleet Export", async () =>
        {
            var suppressed = 0;
            var saved = await ExportService.SaveAsync(null, "Fleet Export",
                FleetCsv.FileName(request.ModalityGroup, request.FirstMonth, request.LastMonth, request.Aggregate), ExportService.CsvFile,
                () => Task.Run(() =>
                {
                    var results = FleetExport.Read(request.ModalityGroup, request.FirstMonth, request.LastMonth);
                    if (!request.Aggregate) return BillingCsv.Bytes(FleetCsv.Build(FleetExport.Anonymise(results, Random.Shared)));
                    var aggregate = FleetExport.Aggregate(results);
                    suppressed = aggregate.SuppressedGroups;
                    return BillingCsv.Bytes(FleetCsv.BuildAggregate(aggregate.Rows));
                }));
            if (saved is null) return;
            NotifyUser("Fleet Export", suppressed == 0
                ? $"Saved {saved}"
                : $"Saved {saved}. {Models.TextTools.Plural(suppressed, "model and test group")} left out (results from fewer than {FleetExport.MinimumUnits} units).");
        }, failure: "Could not export the fleet results.");
}
