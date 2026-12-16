using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The schedule's Export menu: Export to Calendar (.ics), Billing Export and Mileage Export (CSV).</summary>
public partial class DashboardViewModel
{
    /// <summary>Billing Export is for administrators and physicists.</summary>
    public bool CanExportBilling => Permissions.Has(CurrentUser, Permission.ExportBilling);

    private void RegisterExportDialogs()
    {
        Dialog.Register<CalendarExportView, CalendarExportViewModel>();
        Dialog.Register<BillingExportView, BillingExportViewModel>();
    }

    /// <summary>Asks for the range and options, then where to save the calendar file.</summary>
    [RelayCommand]
    private void ExportCalendar()
    {
        var options = new CalendarExportViewModel(Dialog, IsAdmin);
        options.GroupChoice.Use(Groups);
        options.GroupChoice.Key = GroupChoice.Key;
        Dialog.CreateDialog(options)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is { } chosen) _ = SaveCalendarAsync(chosen);
            })
            .Dismissible()
            .Show();
    }

    private Task SaveCalendarAsync(CalendarExportOptions options)
    {
        var viewer = CurrentUser;
        return TryAsync("Export to Calendar", async () =>
        {
            var saved = await ExportService.SaveAsync(null, "Export to Calendar", CalendarExport.FileName(DateTime.Today), ExportService.IcsFile,
                () => Task.Run(() => Encoding.UTF8.GetBytes(CalendarExport.Build(viewer, options, DateTime.UtcNow))));
            if (saved is not null) NotifyUser("Export to Calendar", $"Saved {saved}");
        }, failure: "Could not export the calendar.");
    }

    /// <summary>Schedule Billing Export…: last month's billing as a CSV or PDF, emailed on a schedule.</summary>
    [RelayCommand]
    private void ScheduleBilling() => ScheduleList(ExportSource.Billing, "Billing", CanExportBilling);

    /// <summary>Schedule Mileage Export…: last month's mileage, emailed on a schedule.</summary>
    [RelayCommand]
    private void ScheduleMileage() => ScheduleList(ExportSource.Mileage, "Mileage", CanExportBilling);

    private void ScheduleList(ExportSource source, string name, bool allowed)
    {
        if (!allowed) return;
        if (ScheduleExportViewModel.OpenForSource(Dialog, source, name) is { } problem) NotifyUser("Schedule this list", problem, false);
    }

    /// <summary>Asks for the months and Signed only, then where to save the billing CSV.</summary>
    [RelayCommand]
    private void ExportBilling()
    {
        if (!CanExportBilling) return;
        var request = new BillingExportViewModel(Dialog, DateTime.Today);
        request.GroupChoice.Use(Groups);
        request.GroupChoice.Key = GroupChoice.Key;   // the visits that the Unbilled visits tile counts
        Dialog.CreateDialog(request)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is { } chosen) _ = SaveBillingAsync(chosen);
            })
            .Dismissible()
            .Show();
    }

    internal static string BillingText(BillingExportRequest request) =>
        BillingCsv.Build(BillingRecords.Read(request.FirstMonth, request.LastMonth, request.SignedOnly).Where(r => request.Holds(r.SiteId)).ToList());

    internal static string MileageText(BillingExportRequest request, double? rate) =>
        MileageCsv.Build(MileageCsv.Read(request.FirstMonth, request.LastMonth).Where(r => request.Holds(r.SiteId)).ToList(), rate,
            MileageCsv.ReadExpenses(request.FirstMonth, request.LastMonth).Where(e => request.Holds(e.SiteId)).ToList());

    /// <summary>The site groups as the Dashboard read them, for a dialog.</summary>
    private HealthSystemTree Groups => _inputs?.Groups ?? HealthSystemTree.Empty;

    private Task SaveBillingAsync(BillingExportRequest request) =>
        TryAsync("Billing Export", async () =>
        {
            var saved = await ExportService.SaveAsync(null, "Billing Export", BillingCsv.FileName(request.FirstMonth, request.LastMonth, request.Group),
                ExportService.CsvFile,
                () => Task.Run(() => BillingCsv.Bytes(BillingText(request))));
            if (saved is null) return;
            NotifyUser("Billing Export", $"Saved {saved}");
            // The Unbilled visits tile counts the months a saved export covered (DSH.13); kept on this computer only. One site
            // group's file does not cover a month: the other sites are still to bill.
            if (request.SiteIds is not null) return;
            BillingExportLog.Default.Record(request.FirstMonth, request.LastMonth, request.SignedOnly, DateTime.Now);
            LoadUnbilled();
        }, failure: "Could not export the billing file.");

    /// <summary>Asks for the months, then where to save the CSV of the site visits' travel (who may: as Billing Export).</summary>
    [RelayCommand]
    private void ExportMileage()
    {
        if (!CanExportBilling) return;
        var request = new BillingExportViewModel(Dialog, DateTime.Today, mileage: true);
        request.GroupChoice.Use(Groups);
        request.GroupChoice.Key = GroupChoice.Key;
        Dialog.CreateDialog(request)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is { } chosen) _ = SaveMileageAsync(chosen);
            })
            .Dismissible()
            .Show();
    }

    private Task SaveMileageAsync(BillingExportRequest request) =>
        TryAsync("Mileage Export", async () =>
        {
            var saved = await ExportService.SaveAsync(null, "Mileage Export", MileageCsv.FileName(request.FirstMonth, request.LastMonth, request.Group),
                ExportService.CsvFile,
                () => Task.Run(() => BillingCsv.Bytes(MileageText(request, Models.AccountPreferences.Work().MileageRate))));   // the exporting account's mileage rate (SET.09)
            if (saved is not null) NotifyUser("Mileage Export", $"Saved {saved}");
        }, failure: "Could not export the mileage file.");
}
