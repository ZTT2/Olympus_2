using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using Olympus_2.Views.PastResults;
using ShadUI;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>
/// Opens the dialogs of past results (Q37, Q38) from a unit's Tests tab, the Site Workspace or the Equipment Manager, on the page's own
/// dialog manager. Staff only. With a unit every row is its result; without one the file names the units.
/// </summary>
public sealed class PastResultFlow(DialogManager dialog, Action<string, string, bool> notify, Action changed) : ViewModelBase
{
    private const string Title = "Import Past Results";

    private static readonly FilePickerFileType SpreadsheetFile = new("Spreadsheet (Excel or CSV)")
    {
        Patterns = new[] { "*.xlsx", "*.csv" },
        AppleUniformTypeIdentifiers = new[] { "org.openxmlformats.spreadsheetml.sheet", "public.comma-separated-values-text" }
    };

    /// <summary>Physicists and administrators.</summary>
    public static bool Allowed => ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>Picks a spreadsheet and opens Import Past Results.</summary>
    public async Task ImportSpreadsheet(Control? anchor, Units? unit)
    {
        if (!Allowed || await Pick(anchor, "Import past results (Excel or CSV)", SpreadsheetFile) is not { } file) return;
        await OpenSpreadsheet(file.Name, file.Data, unit);
    }

    /// <summary>Reads the spreadsheet off the UI thread and opens the dialog; a file that can't be read says why. Returns the dialog (tests).</summary>
    internal async Task<ImportPastResultsViewModel?> OpenSpreadsheet(string name, byte[] data, Units? unit)
    {
        ImportPastResultsViewModel? import = null;
        if (!await Read(Title, async () =>
            {
                var (sheets, fixedUnit, planner, suites, earlier) = await Loader.Heavy(() =>
                {
                    var file = PastResultFile.Read(name, data);
                    var units = ReadUnits();
                    var own = unit is null ? null : units.Units.First(u => u.Id == unit.id);
                    var plans = units.Planner(own);
                    // The tests a column header can name: those of the unit's suite, or of one unit per modality.
                    var tests = (own is not null ? new[] { own } : units.Units.DistinctBy(u => u.Modality).ToArray()).Select(u => plans.SuiteOf(u.Id).Tests).ToList();
                    return (file, own, plans, tests, EarlierText(data));
                });
                import = new ImportPastResultsViewModel(dialog, name, data, sheets, fixedUnit, planner, header => suites.Any(s => PastTestNames.Find(header, s, out _) is not null),
                    earlier, (plan, source) => PastResultImports.Import(plan, source));
            })) return null;
        UnitTabDialogs.Ensure<ImportPastResultsView, ImportPastResultsViewModel>(dialog);
        dialog.CreateDialog(import!).WithSuccessCallback(_ => Imported(import!.ResultText)).Show();
        return import;
    }

    /// <summary>Opens Import Provider Report (Q38), which asks for the PDF or takes a dropped one. Returns the dialog (tests).</summary>
    public ImportProviderReportViewModel? ImportReport(Units? unit)
    {
        if (!Allowed) return null;
        var import = new ImportProviderReportViewModel(dialog, (anchor, dropped) => PickReport(anchor, dropped, unit), (plan, source) => PastResultImports.Import(plan, source));
        UnitTabDialogs.Ensure<ImportProviderReportView, ImportProviderReportViewModel>(dialog);
        dialog.CreateDialog(import).WithSuccessCallback(_ => Imported(import.ResultText)).Show();
        return import;
    }

    private static async Task<ProviderReportDraft?> PickReport(Control? anchor, IStorageFile? dropped, Units? unit)
    {
        var file = dropped ?? await PickFile(anchor, "Import provider report (PDF)", ExportService.PdfFile);
        if (file is null) return null;
        byte[] data;
        await using (var stream = await file.OpenReadAsync()) data = await ReadLimited(stream);
        var name = file.Name;
        return await Loader.Heavy(() => ReadReport(name, data, unit));
    }

    /// <summary>Reads the report's text and finds its units, dates and lines (off the UI thread).</summary>
    internal static ProviderReportDraft ReadReport(string name, byte[] data, Units? unit)
    {
        var text = ProviderReportFile.Read(data);
        var units = ReadUnits();
        var opened = unit is null ? null : units.Units.First(u => u.Id == unit.id);
        var report = ProviderReportReader.Read(text.Pages, units.Units, opened, DateTime.Today);
        // Each line says its unit, so the planner has none of its own.
        return new ProviderReportDraft(name, data, report, text.LimitNotice, EarlierText(data), units.Units.OrderBy(u => u.Label, StringComparer.CurrentCultureIgnoreCase).ToList(), units.Planner(null));
    }

    /// <summary>Past Result Imports: the imports of the unit, or all.</summary>
    public void ShowImports(Units? unit)
    {
        if (!Allowed) return;
        UnitTabDialogs.Ensure<PastResultImportsView, PastResultImportsViewModel>(dialog);
        dialog.CreateDialog(new PastResultImportsViewModel(dialog, unit?.id, unit is null ? "Every import of past results, newest first" : $"Imports with a test of {Units.LabelWithSerial(unit)}", changed))
            .Dismissible().Show();
    }

    /// <summary>Opens an imported test, read only.</summary>
    public void ShowTest(Sites site, Units unit, TestSession session)
    {
        UnitTabDialogs.Ensure<ImportedTestView, ImportedTestViewModel>(dialog);
        dialog.CreateDialog(new ImportedTestViewModel(dialog, site, unit, session)).Dismissible().Show();
    }

    private void Imported(string? result)
    {
        if (result is not null) notify(Title, result, true);
        changed();
    }

    // ------------------------------------------------------------------ reading

    private sealed record UnitList(IReadOnlyList<PastUnit> Units, IReadOnlyDictionary<int, Units> Records)
    {
        public PastResultPlanner Planner(PastUnit? fixedUnit) =>
            new(Units, id => PastResultImports.SuiteOf(Records[id]), PastResultImports.StoredOf, fixedUnit, DateTime.Today);
    }

    private static UnitList ReadUnits()
    {
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
        var records = EquipmentManager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
        var units = records.Select(u => new PastUnit(u.Key,
            string.Join(" · ", new[] { u.Value.SiteID is { } site ? sites.GetValueOrDefault(site) : null, Units.LabelWithSerial(u.Value), RoomText(u.Value.Room) }.Where(t => !string.IsNullOrWhiteSpace(t))),
            u.Value.SerialNumber, u.Value.LocalID, u.Value.Modality ?? string.Empty)).ToList();
        return new UnitList(units, records);
    }

    /// <summary>"Room 3" for a room that is only a number; a named room as it is.</summary>
    private static string? RoomText(string? room) => room.NullIfBlank() is { } text && !text.Any(char.IsLetter) ? $"Room {text.Trim()}" : room;

    /// <summary>Says that this same file was imported before, by its checksum.</summary>
    private static string? EarlierText(byte[] data)
    {
        var hash = PastResultImports.HashOf(data);
        return PastResultImports.All().FirstOrDefault(i => string.Equals(i.FileHash, hash, StringComparison.OrdinalIgnoreCase)) is { } earlier
            ? $"This file was imported before. {earlier.ImportedText}. Rows that are already in Olympus are refused." : null;
    }

    private async Task<bool> Read(string title, Func<Task> read)
    {
        if (await AttemptAsync(read, "Could not read the file.") is not { } failed) return true;
        notify(title, failed, false);
        return false;
    }

    /// <summary>The picked file's name and bytes, at most the size that is kept with an import; null when none was picked or it can't be read.</summary>
    private async Task<(string Name, byte[] Data)?> Pick(Control? anchor, string title, FilePickerFileType type)
    {
        if (await PickFile(anchor, title, type) is not { } file) return null;
        byte[]? data = null;
        return await Read(title, async () =>
        {
            await using var stream = await file.OpenReadAsync();
            data = await ReadLimited(stream);
        }) ? (file.Name, data!) : null;
    }

    private static async Task<IStorageFile?> PickFile(Control? anchor, string title, FilePickerFileType type)
    {
        var topLevel = (anchor is null ? null : TopLevel.GetTopLevel(anchor)) ?? (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (topLevel is null) return null;
        var picked = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = new[] { type } });
        return picked.FirstOrDefault();
    }

    /// <summary>Reads at most one byte over the limit, so a huge file is refused and not read whole.</summary>
    internal static async Task<byte[]> ReadLimited(Stream stream)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        while (copy.Length <= SyncPayload.MaxBlobColumnBytes && await stream.ReadAsync(buffer) is > 0 and var n) copy.Write(buffer, 0, n);
        return copy.Length > SyncPayload.MaxBlobColumnBytes ? throw new InvalidOperationException(PastResultFile.TooLarge) : copy.ToArray();
    }
}
