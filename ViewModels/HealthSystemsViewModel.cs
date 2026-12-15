using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One health system in the list on the left.</summary>
public sealed record HealthSystemItem(SystemCompliance Compliance)
{
    public string Name => Compliance.System.Name;
    public string Caption => Compliance.Sites.Count.Plural("site") + (Compliance.Percent is { } p ? $" · {p} % up to date" : "");
}

/// <summary>One site of the chosen health system with its part of the units up to date.</summary>
public sealed record SystemSiteItem(SystemSiteRow Row)
{
    public string Name => Row.Name;
    public int Percent => Row.Percent ?? 0;
    public bool HasPercent => Row.Percent is not null;
    public string PercentText => Row.Percent is { } p ? $"{p} %" : "Not scheduled";
    public string Detail => string.Join(" · ", new[]
    {
        Row.Units.Plural("unit"), Row.Scheduled > 0 ? $"{Row.UpToDate} of {Row.Scheduled} up to date" : null, Row.Overdue > 0 ? $"{Row.Overdue} overdue" : null,
        Row.DueSoon > 0 ? $"{Row.DueSoon} due soon" : null, Row.OpenFollowUps > 0 ? Row.OpenFollowUps.Plural("open follow-up") : null,
        Row.Overdue == 0 && Row.NextDue is { } due ? $"next due {due.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : null
    }.OfType<string>());

    public bool IsGood => Row.Percent >= 95;
    public bool IsWarn => Row.Percent is >= 80 and < 95;
    public bool IsBad => Row.Percent < 80;
    public string AccessibleName => $"{Name}: {PercentText}, {Detail}";
}

/// <summary>
/// Health Systems (Q31): the parent organisations that group sites, and the compliance of one of them: overall, and for each site.
/// Staff only. The annual summary and the exports of this page cover every site of the system.
/// </summary>
public sealed partial class HealthSystemsViewModel : PageViewModel, IKeptPage
{
    /// <summary>The page's dialog layer (Edit Health System, Annual Summary).</summary>
    public DialogManager Dialog { get; } = new();

    public ToastManager Toast { get; } = new();

    protected override ToastManager? Toasts => Toast;

    public const string Lead = "Sites that belong to one organisation, and how many of their units are up to date";

    private List<SystemCompliance> _all = [];

    public HealthSystemsViewModel() => Refresh();

    public ObservableCollection<HealthSystemItem> Systems { get; } = [];

    public ObservableCollection<SystemSiteItem> Sites { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SystemName), nameof(OverallText), nameof(OverallDetail), nameof(OverallPercent), nameof(Notes), nameof(HasNoSites))]
    private HealthSystemItem? _selected;

    private bool _showing;

    partial void OnSelectedChanged(HealthSystemItem? value)
    {
        if (!_showing) ShowSites();
    }

    public bool HasSelected => Selected is not null;
    public bool HasNoSystems => Loading.HasLoaded && Systems.Count == 0;
    public bool HasNoSites => Selected is { Compliance.Sites.Count: 0 };
    public string SystemName => Selected?.Name ?? string.Empty;
    public string? Notes => Selected?.Compliance.System.Notes;
    public int OverallPercent => Selected?.Compliance.Percent ?? 0;
    public string OverallText => Selected?.Compliance is not { } c ? string.Empty : c.Percent is { } p ? $"{p} % up to date" : "No scheduled units";

    public string OverallDetail => Selected?.Compliance is not { } c ? string.Empty : string.Join(" · ", new[]
    {
        c.Sites.Count.Plural("site"), c.Units.Plural("unit"), c.Scheduled > 0 ? $"{c.UpToDate} of {c.Scheduled} up to date" : null, c.Overdue > 0 ? $"{c.Overdue} overdue" : null,
        c.OpenFollowUps > 0 ? c.OpenFollowUps.Plural("open follow-up") : null, c.ArchivedSites > 0 ? c.ArchivedSites.Plural("archived site") + " left out" : null
    }.OfType<string>());

    [RelayCommand]
    private void Refresh() => Load(Selected?.Compliance.System.Id);

    /// <inheritdoc />
    public void RefreshOnReturn() => Refresh();

    private void Load(int? select) => _ = Loading.Run("the health systems", () => HealthSystemCompliance.ReadAll(DateTime.Today), read =>
    {
        _all = read;
        _showing = true;
        Systems.Clear();
        foreach (var system in _all) Systems.Add(new HealthSystemItem(system));
        Selected = Systems.FirstOrDefault(s => s.Compliance.System.Id == select) ?? Systems.FirstOrDefault();
        _showing = false;
        ShowSites();
        OnPropertyChanged(nameof(HasNoSystems));
    });

    private void ShowSites()
    {
        Sites.Clear();
        foreach (var site in Selected?.Compliance.Sites ?? []) Sites.Add(new SystemSiteItem(site));
    }

    /// <summary>Shows one health system (the badge on a site's record).</summary>
    public void Show(int systemId) => Load(systemId);

    [RelayCommand]
    private void AddSystem() => Edit(null);

    [RelayCommand]
    private void EditSystem()
    {
        if (Selected is { } selected) Edit(selected.Compliance.System);
    }

    private void Edit(HealthSystem? system) => Try("Health Systems", () => HealthSystemEditorViewModel.Open(Dialog, system, id =>
    {
        NotifyUser("Health Systems", system is null ? "Health system added" : "Health system saved");
        Load(id);
    }), failure: "Could not read the sites.");

    [RelayCommand]
    private void DeleteSystem()
    {
        if (Selected?.Compliance.System is not { } system) return;
        Dialog.CreateDialog($"Delete {system.Name}?", "Its sites stay as they are, without a health system.")
            .WithPrimaryButton("Delete", () =>
            {
                Dialog.Close(true);
                if (Try("Health Systems", () => HealthSystems.Delete(system.Id), "Health system deleted", "Could not delete the health system.")) Load(null);
            }, ShadUI.DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void OpenSite(SystemSiteItem? site)
    {
        if (site is not null) SiteWorkspaceNavigator.Open(site.Row.SiteId);
    }

    [RelayCommand]
    private void AnnualSummary()
    {
        if (Selected?.Compliance.System is { } system) SiteAnnualExportViewModel.Show(Dialog, system, (title, message) => NotifyUser(title, message));
    }

    /// <summary>The table on the page as a spreadsheet.</summary>
    [RelayCommand]
    private Task ExportCompliance() => Export("Export compliance", "compliance", c => HealthSystemCompliance.Csv(c));

    /// <summary>The unit list of every site of the system.</summary>
    [RelayCommand]
    private Task ExportUnits() => Export("Export units", "units", c => CsvWriter.UnitList(UnitsOf(c)));

    /// <summary>Every completed result of every unit of the system, one row per result.</summary>
    [RelayCommand]
    private Task ExportResults() => Export("Export test results", "results", c => CsvWriter.Results(UnitsOf(c).Select(u => u.id!.Value).ToList()));

    /// <summary>Test seam: where a file is saved (<see cref="ExportService.SaveAsync"/>).</summary>
    internal Func<string, string, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } =
        (title, name, produce) => ExportService.SaveAsync(null, title, name, ExportService.CsvFile, produce);

    private static List<Units> UnitsOf(SystemCompliance compliance)
    {
        var sites = compliance.Sites.Select(s => (int?)s.SiteId).ToHashSet();
        return EquipmentManager.GetUnits().Where(u => u.id is not null && sites.Contains(u.SiteID)).ToList();
    }

    private Task Export(string title, string what, Func<SystemCompliance, string> csv)
    {
        if (Selected?.Compliance is not { } compliance) return Task.CompletedTask;
        return TryAsync("Export", async () =>
        {
            var saved = await SaveFile(title, $"{GlobalConfig.SafeFileName(compliance.System.Name, "Health system")}_{what}.csv",
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv(compliance))).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not export.");
    }
}
