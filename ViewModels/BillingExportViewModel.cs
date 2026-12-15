using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One month of the Billing Export dialog's month lists.</summary>
public sealed record MonthChoice(DateTime Month, string Label)
{
    public override string ToString() => Label;
}

/// <summary>What the Billing Export dialog asked for: the months (first days) and whether only signed test sessions count.</summary>
public sealed record BillingExportRequest(DateTime FirstMonth, DateTime LastMonth, bool SignedOnly)
{
    /// <summary>The sites of the chosen site group (<see cref="Group"/>) and of the groups in it; null for every site.</summary>
    public IReadOnlySet<int>? SiteIds { get; init; }

    public string? Group { get; init; }

    public bool Holds(int? siteId) => SiteIds is null || siteId is { } id && SiteIds.Contains(id);
}

/// <summary>
/// The Billing Export dialog: a range of months (last month by default) and Signed only (on by default). Export closes it with
/// <see cref="Result"/>; the page then asks where to save the CSV file. The Mileage Export uses the same dialog without Signed only.
/// </summary>
public partial class BillingExportViewModel : ViewModelBase
{
    /// <summary>How many months back the lists reach (this month included).</summary>
    public const int MonthsListed = 36;

    private readonly DialogManager _dialog;

    /// <param name="mileage">True: the Mileage Export (travel of site visits); Signed only does not apply.</param>
    public BillingExportViewModel(DialogManager dialog, DateTime today, bool mileage = false)
    {
        _dialog = dialog;
        IsMileage = mileage;
        var thisMonth = new DateTime(today.Year, today.Month, 1);
        Months = Enumerable.Range(0, MonthsListed)
            .Select(i => thisMonth.AddMonths(-i))
            .Select(m => new MonthChoice(m, m.ToString("MMMM yyyy", CultureInfo.CurrentCulture)))
            .ToList();
        _firstMonth = Months[1];   // last month: the one usually invoiced
        _lastMonth = Months[1];
    }

    /// <summary>The Mileage Export rather than the Billing Export.</summary>
    public bool IsMileage { get; }

    public bool ShowsSignedOnly => !IsMileage;

    public string Title => IsMileage ? "Mileage Export" : "Billing Export";

    public string Lead => IsMileage
        ? "Save the travel recorded on site visits as a spreadsheet (CSV): one row per visit with its odometer readings, miles and travel time, then the totals per month."
        : "Save the completed test sessions of every site as a spreadsheet (CSV) for invoicing: one row per test session, then a count per month, site and modality.";

    /// <summary>This month and the months before it, newest first.</summary>
    public IReadOnlyList<MonthChoice> Months { get; }

    [ObservableProperty] private MonthChoice? _firstMonth;
    [ObservableProperty] private MonthChoice? _lastMonth;
    [ObservableProperty] private bool _signedOnly = true;

    [ObservableProperty] private string? _validationMessage;

    partial void OnFirstMonthChanged(MonthChoice? value) => ValidationMessage = null;
    partial void OnLastMonthChanged(MonthChoice? value) => ValidationMessage = null;

    /// <summary>Exports only the sites of one site group, and of the groups in it.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    public BillingExportRequest? Result { get; private set; }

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

        Result = new BillingExportRequest(first.Month, last.Month, SignedOnly) { SiteIds = GroupChoice.Sites, Group = GroupChoice.Chosen };
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog.Close(this);
    }
}
