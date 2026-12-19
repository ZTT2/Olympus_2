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

/// <summary>One site group in the tree on the left.</summary>
public sealed record HealthSystemItem(SystemCompliance Compliance)
{
    public int Id => Compliance.System.Id;
    public string Key => Compliance.Node.Key;
    public string Name => Compliance.System.Name;
    public int Level => Compliance.Node.Level;
    public string Caption => Compliance.Sites.Count.Plural("site") + (Compliance.Percent is { } p ? $" · {p} %" : "") + (Compliance.Overdue > 0 ? $" · {Compliance.Overdue} overdue" : "");
    public string AccessibleName => $"{Name}, level {Level}: {Caption}";
}

/// <summary>One line of the roll-up: a site, or a group in the chosen one with the totals over every site below it.</summary>
public sealed record SystemSiteItem(int Id, bool IsGroup, string Name, int? PercentOrNone, string Detail)
{
    public static SystemSiteItem Of(SystemSiteRow row) =>
        new(row.SiteId, false, row.Name, row.Percent, Numbers(null, row.Units, row.Scheduled, row.UpToDate, row.DueSoon, row.Overdue, row.OpenFollowUps, row.NextDue));

    public static SystemSiteItem Of(SystemCompliance group, bool keepsPicturePlace = false) =>
        new(group.System.Id, true, group.System.Name, group.Percent, Numbers(group, group.Units, group.Scheduled, group.UpToDate, group.DueSoon, group.Overdue, group.OpenFollowUps, group.NextDue))
        {
            GroupKey = group.Node.Key, KeepsPicturePlace = keepsPicturePlace
        };

    /// <summary>The group's key, for its picture; null for a site.</summary>
    public string? GroupKey { get; private init; }

    /// <summary>A group in the same list has a picture: the line keeps the place, so the names stay in one column.</summary>
    public bool KeepsPicturePlace { get; private init; }

    /// <summary>The numbers in one line; with a group, its kind and its sites first.</summary>
    internal static string Numbers(SystemCompliance? group, int units, int scheduled, int upToDate, int dueSoon, int overdue, int followUps, DateTime? nextDue) => string.Join(" · ", new[]
    {
        group?.System.Kind, group?.Sites.Count.Plural("site"), units.Plural("unit"), scheduled > 0 ? $"{upToDate} of {scheduled} up to date" : null, overdue > 0 ? $"{overdue} overdue" : null,
        dueSoon > 0 ? $"{dueSoon} due soon" : null, followUps > 0 ? followUps.Plural("open follow-up") : null,
        nextDue is { } due ? $"next due {due.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : null,
        group is { ArchivedSites: > 0 and var archived } ? archived.Plural("archived site") + " left out" : null
    }.OfType<string>());

    public int Percent => PercentOrNone ?? 0;
    public bool HasPercent => PercentOrNone is not null;
    public string PercentText => PercentOrNone is { } p ? $"{p} %" : "Not scheduled";
    public bool IsGood => PercentOrNone >= 95;
    public bool IsWarn => PercentOrNone is >= 80 and < 95;
    public bool IsBad => PercentOrNone < 80;
    public string Tip => IsGroup ? "Show this group" : "Open in Site Workspace";
    public string AccessibleName => $"{Name}: {PercentText}, {Detail}";
}

/// <summary>
/// Site Groups (Q31): the groups as a tree, and the compliance of the chosen one: overall, for each group in it and for each site directly
/// in it, lowest first. Staff only. The annual summary and the exports cover every site below the group. "Health system" is the code name.
/// </summary>
public sealed partial class HealthSystemsViewModel : PageViewModel, IKeptPage
{
    private const string Page = "Site Groups";

    /// <summary>The page's dialog layer (Edit Site Group, Assign Sites, Annual Summary).</summary>
    public DialogManager Dialog { get; } = new();

    public ToastManager Toast { get; } = new();

    protected override ToastManager? Toasts => Toast;

    public const string Lead = "Compliance of your sites by organisation and region";

    private bool _showing;

    public HealthSystemsViewModel() => Refresh();

    /// <summary>Every group, each one after the group it is in.</summary>
    public ObservableCollection<HealthSystemItem> Systems { get; } = [];

    /// <summary>The groups the chosen one is in, from the top.</summary>
    public ObservableCollection<HealthSystemItem> Above { get; } = [];

    /// <summary>The groups in the chosen one, lowest first.</summary>
    public ObservableCollection<SystemSiteItem> Groups { get; } = [];

    /// <summary>The sites directly in the chosen group, lowest first.</summary>
    public ObservableCollection<SystemSiteItem> Sites { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SystemKey), nameof(SystemName), nameof(OverallText), nameof(OverallDetail), nameof(OverallPercent), nameof(Notes), nameof(CanAddInside))]
    private HealthSystemItem? _selected;

    /// <summary>The sites that are in no group.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLooseSites), nameof(LooseSitesText))]
    private int _looseSites;

    public bool HasLooseSites => LooseSites > 0;
    public string LooseSitesText => LooseSites == 1 ? "1 site is in no group" : $"{LooseSites} sites are in no group";

    partial void OnSelectedChanged(HealthSystemItem? value)
    {
        if (!_showing) ShowRows();
    }

    public bool HasSelected => Selected is not null;
    public bool HasNoSystems => Loading.HasLoaded && Systems.Count == 0;
    public bool HasAbove => Above.Count > 0;
    public bool HasGroups => Groups.Count > 0;
    public bool HasSites => Sites.Count > 0;
    public bool IsEmptyGroup => HasSelected && !HasGroups && !HasSites;

    /// <summary>The lowest level holds sites only.</summary>
    public bool CanAddInside => Selected is { } s && s.Level < HealthSystemTree.MaxLevels;

    public string? SystemKey => Selected?.Key;
    public string SystemName => Selected?.Name ?? string.Empty;
    public string? Notes => Selected?.Compliance.System is { } s ? string.Join(" · ", new[] { s.Kind, s.Notes }.Where(t => !string.IsNullOrWhiteSpace(t))) : null;
    public int OverallPercent => Selected?.Compliance.Percent ?? 0;
    public string OverallText => Selected?.Compliance is not { } c ? string.Empty : c.Percent is { } p ? $"{p} % up to date" : "No scheduled units";

    public string OverallDetail => Selected?.Compliance is not { } c ? string.Empty
        : SystemSiteItem.Numbers(c with { Node = new HealthSystemNode(c.System with { Kind = null }, c.Node.Parent) }, c.Units, c.Scheduled, c.UpToDate, c.DueSoon, c.Overdue, c.OpenFollowUps, c.NextDue);

    [RelayCommand]
    private void Refresh() => Load(Selected?.Id);

    /// <inheritdoc />
    public void RefreshOnReturn() => Refresh();

    private void Load(int? select) => _ = Loading.Run("the site groups", () =>
    {
        var all = HealthSystemCompliance.ReadAll(DateTime.Today);
        return (All: all, Loose: EquipmentManager.GetSites().Count(s => s.SiteID is not null) - all.Where(c => c.Node.Parent is null).Sum(c => c.Sites.Count));
    }, read =>
    {
        _showing = true;
        Systems.Clear();
        foreach (var system in read.All) Systems.Add(new HealthSystemItem(system));
        LooseSites = read.Loose;
        Selected = Find(select) ?? Systems.FirstOrDefault();
        _showing = false;
        ShowRows();
        OnPropertyChanged(nameof(HasNoSystems));
    });

    private HealthSystemItem? Find(int? id) => Systems.FirstOrDefault(s => s.Id == id);

    private void ShowRows()
    {
        Above.Clear();
        Groups.Clear();
        Sites.Clear();
        if (Selected?.Compliance is { } compliance)
        {
            foreach (var above in compliance.Node.Trail.SkipLast(1))
                if (Find(above.System.Id) is { } item) Above.Add(item);
            var pictures = compliance.Groups.Any(g => SiteGroupImageCache.Has(g.Node.Key));
            foreach (var group in compliance.Groups) Groups.Add(SystemSiteItem.Of(group, pictures));
            foreach (var site in compliance.OwnSites) Sites.Add(SystemSiteItem.Of(site));
        }

        foreach (var name in new[] { nameof(HasAbove), nameof(HasGroups), nameof(HasSites), nameof(IsEmptyGroup) }) OnPropertyChanged(name);
    }

    /// <summary>Shows one group (the badge on a site's record, Ctrl+K).</summary>
    public void Show(int systemId) => Load(systemId);

    /// <summary>One level up, or any group of the path.</summary>
    [RelayCommand]
    private void GoTo(HealthSystemItem? item)
    {
        if (item is not null) Selected = item;
    }

    /// <summary>Opens a line: a group shows on this page, a site in the Site Workspace.</summary>
    [RelayCommand]
    private void OpenLine(SystemSiteItem? line)
    {
        if (line is null) return;
        if (line.IsGroup) GoTo(Find(line.Id));
        else SiteWorkspaceNavigator.Open(line.Id);
    }

    [RelayCommand]
    private void AddSystem() => Edit(null);

    [RelayCommand]
    private void AddInside() => Edit(null, Selected?.Id);

    [RelayCommand]
    private void EditSystem()
    {
        if (Selected is { } selected) Edit(selected.Compliance.System);
    }

    private void Edit(HealthSystem? system, int? parentId = null) => Try(Page, () => HealthSystemEditorViewModel.Open(Dialog, system, id =>
    {
        NotifyUser(Page, system is null ? "Site group added" : "Site group saved");
        Load(id);
    }, parentId), failure: "Could not read the sites.");

    /// <summary>Assign Sites…: into the chosen group; the dialog lets the user choose another.</summary>
    [RelayCommand]
    private void AssignSites() => Try(Page, () => AssignSitesViewModel.Open(Dialog, Selected?.Id, null, done =>
    {
        NotifyUser(Page, done.Result!);
        Load(done.AssignedTo ?? Selected?.Id);
    }), failure: "Could not read the sites.");

    [RelayCommand]
    private void DeleteSystem()
    {
        if (Selected?.Compliance.System is not { } system || HealthSystems.Deletion(system.Id) is not { } deletion) return;
        Dialog.CreateDialog($"Delete {system.Name}?", DeleteText(deletion))
            .WithPrimaryButton("Delete Group", () =>
            {
                Dialog.Close(true);
                var above = Selected?.Compliance.Node.Parent?.System.Id;
                if (Try(Page, () => HealthSystems.Delete(system.Id), "Site group deleted", "Could not delete the site group.")) Load(above);
            }, ShadUI.DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>"No site is deleted. Its 3 sites and 2 groups move up to Lakeside Health."</summary>
    internal static string DeleteText(HealthSystemDeletion d)
    {
        var what = string.Join(" and ", new[] { d.Sites > 0 ? d.Sites.Plural("site") : null, d.Groups > 0 ? d.Groups.Plural("group") : null }.OfType<string>());
        if (what.Length == 0) return "The group is empty. Only the group is deleted.";
        var one = d.Sites + d.Groups == 1;
        return d.Parent is { } parent ? $"No site is deleted. Its {what} {(one ? "moves" : "move")} up to {parent}."
            : $"No site is deleted. Its {what} {(one ? "stays" : "stay")}, in no group.";
    }

    [RelayCommand]
    private void AnnualSummary()
    {
        if (Selected?.Compliance.System is { } system) SiteAnnualExportViewModel.Show(Dialog, system, (title, message) => NotifyUser(title, message));
    }

    /// <summary>The capital plan (Q94) of every site below the group.</summary>
    [RelayCommand]
    private void CapitalPlan()
    {
        if (Selected?.Compliance is not { } group) return;
        var sites = group.Sites.Select(s => s.SiteId).ToList();
        Money.CapitalPlanViewModel.Open(Dialog, group.System.Name, () => sites, (title, message) => NotifyUser(title, message));
    }

    /// <summary>Harmonise CT Protocols (B4.10): the CT protocols the scanners below the group run, compared by output.</summary>
    [RelayCommand]
    private void HarmoniseProtocols()
    {
        if (Selected?.Compliance is not { } group) return;
        var names = group.Sites.ToDictionary(s => s.SiteId, s => s.Name);
        Try(Page, () => ProtocolHarmonisationViewModel.Open(Dialog, group.System.Name, names.Keys.ToList(), names, (title, message) => NotifyUser(title, message)));
    }

    /// <summary>The table on the page as a spreadsheet.</summary>
    [RelayCommand]
    private Task ExportCompliance() => Export("Export compliance", "compliance", HealthSystemCompliance.Csv);

    /// <summary>The unit list of every site below the group.</summary>
    [RelayCommand]
    private Task ExportUnits() => Export("Export units", "units", c => CsvWriter.UnitList(UnitsOf(c)));

    /// <summary>Every completed result of every unit below the group, one row per result.</summary>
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
            var saved = await SaveFile(title, $"{GlobalConfig.SafeFileName(compliance.System.Name, "Site group")}_{what}.csv",
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv(compliance))).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not export.");
    }
}
