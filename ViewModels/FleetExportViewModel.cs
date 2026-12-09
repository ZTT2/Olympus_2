using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>What the Fleet Export dialog asked for: the modality group (null: all), the months (first days) and Aggregate by model.</summary>
public sealed record FleetExportRequest(string? ModalityGroup, DateTime FirstMonth, DateTime LastMonth, bool Aggregate);

/// <summary>
/// The Fleet Export dialog (Resources page; administrators and physicists): a modality, a range of months (the last 12 full months
/// by default) and Aggregate by model. Export closes it with <see cref="Result"/>; the page then asks where to save the CSV file.
/// </summary>
public partial class FleetExportViewModel : ViewModelBase
{
    /// <summary>How many months back the lists reach (this month included).</summary>
    public const int MonthsListed = 120;

    public const string AllModalities = "All modalities";

    private readonly DialogManager _dialog;

    public FleetExportViewModel(DialogManager dialog, DateTime today)
    {
        _dialog = dialog;
        var thisMonth = new DateTime(today.Year, today.Month, 1);
        Months = Enumerable.Range(0, MonthsListed)
            .Select(i => thisMonth.AddMonths(-i))
            .Select(m => new MonthChoice(m, m.ToString("MMMM yyyy", CultureInfo.CurrentCulture)))
            .ToList();
        _firstMonth = Months[12];
        _lastMonth = Months[1];
        Modalities = ModalityGroup.Names.Prepend(AllModalities).ToList();
        _modality = AllModalities;
    }

    /// <summary>This month and the months before it, newest first.</summary>
    public IReadOnlyList<MonthChoice> Months { get; }

    /// <summary>All modalities, then each modality group.</summary>
    public IReadOnlyList<string> Modalities { get; }

    [ObservableProperty] private string? _modality;
    [ObservableProperty] private MonthChoice? _firstMonth;
    [ObservableProperty] private MonthChoice? _lastMonth;
    [ObservableProperty] private bool _aggregate;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>The note under Aggregate by model.</summary>
    public static string AggregateHint =>
        $"One row per model and test: units, results, mean, SD, min, max and pass rate. A model and test with results from fewer than {FleetExport.MinimumUnits} units is left out.";

    partial void OnFirstMonthChanged(MonthChoice? value) => ValidationMessage = null;
    partial void OnLastMonthChanged(MonthChoice? value) => ValidationMessage = null;

    public FleetExportRequest? Result { get; private set; }

    [RelayCommand]
    private void Export()
    {
        ValidationMessage = null;
        if (FirstMonth is not { } first || LastMonth is not { } last)
        {
            ValidationMessage = "Choose the first and the last month.";
            return;
        }

        if (first.Month > last.Month)
        {
            ValidationMessage = "The first month must not be after the last month.";
            return;
        }

        var modality = Modality is null or AllModalities ? null : Modality;
        Result = new FleetExportRequest(modality, first.Month, last.Month, Aggregate);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog.Close(this);
    }
}
