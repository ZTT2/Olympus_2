using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The import of a badge vendor's report (Q45), under the badge results: open a CSV or Excel file, map its columns (guessed from the headers), choose the site and the dose unit, look at
/// the preview (what is read, what is skipped and why), then import. Rows stored already are skipped. The doses stay on this page: no notice, audit line or search carries them (the audit
/// names the site, the period and the count).
/// </summary>
public sealed partial class BadgeImportPanelViewModel : ObservableObject
{
    private readonly Func<DateTime> _today;
    private readonly Action _imported;
    private Dictionary<string, int> _sites = [];
    private CsvTable? _table;
    private BadgeImportPlan? _plan;
    private string? _planSignature;
    private int? _planSite;
    private const long MaxBytes = 10 * 1024 * 1024;

    public BadgeImportPanelViewModel(Func<DateTime> today, Action imported)
    {
        (_today, _imported) = (today, imported);
        Start = new ComplianceField("Period start (when the file has none)", FieldKind.Date);
        End = new ComplianceField("Period end (when the file has none)", FieldKind.Date);
        Start.Clear();
        End.Clear();
        Start.PropertyChanged += (_, _) => Invalidate();
        End.PropertyChanged += (_, _) => Invalidate();
    }

    public ComplianceField Start { get; }

    public ComplianceField End { get; }

    public IReadOnlyList<BadgeDoseUnit> UnitChoices => BadgeImport.Units;

    [ObservableProperty] private BadgeDoseUnit _unit = BadgeImport.Units[0];

    [ObservableProperty] private IReadOnlyList<string> _siteChoices = [];

    [ObservableProperty] private string? _site;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFile))] private string? _fileName;

    public bool HasFile => FileName is not null;

    [ObservableProperty] private ObservableCollection<CsvColumnRow> _columns = [];

    [ObservableProperty] private string? _message;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPreview))] private string _summary = "";

    public bool HasPreview => Summary.Length > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanImport))] private bool _planned;

    public bool CanImport => Planned && _plan is { Ready.Count: > 0 };

    public ObservableCollection<string> Skipped { get; } = [];

    /// <summary>The sites this account may open results for (the site group filter of the page narrows them).</summary>
    public void SetSites(Dictionary<string, int> sites)
    {
        _sites = sites;
        SiteChoices = sites.Keys.ToList();
        if (Site is not null && !sites.ContainsKey(Site)) Site = null;   // never picked for the person: the report belongs to a site they choose
    }

    [RelayCommand]
    private async Task OpenFile(Control? anchor)
    {
        var top = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                  ?? (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (top is null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a badge report (CSV or Excel)", AllowMultiple = false, FileTypeFilter = [ExportService.CsvFile, new FilePickerFileType("Excel") { Patterns = ["*.xlsx"] }]
        });
        if (files.FirstOrDefault() is not { } file) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            if (stream.CanSeek && stream.Length > MaxBytes) { Message = "The file is over 10 MB. A badge report is much smaller: check that it is the right file."; return; }
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            Load(file.Name, memory.ToArray());
        }
        catch (IOException ex) { Message = "Could not read the file: " + ex.Message; }
    }

    /// <summary>Reads the bytes of a file (CSV text, or the first sheet of an Excel workbook that has rows) and shows its columns.</summary>
    public void Load(string name, byte[] data)
    {
        Message = null;
        if (data.Length > MaxBytes) { Message = "The file is over 10 MB. A badge report is much smaller: check that it is the right file."; return; }
        Reset();
        try
        {
            var table = data.AsSpan().StartsWith("PK"u8)
                ? XlsxReader.Read(data, BadgeImport.MaxRows + 1).FirstOrDefault(s => s.Table.Rows.Count > 0)?.Table
                : CsvReader.Read(System.Text.Encoding.UTF8.GetString(data));
            if (table is null || table.Headers.Count == 0 || table.Rows.Count == 0)
            {
                Message = "The file has no rows to import (the first row must name the columns).";
                return;
            }

            if (table.Rows.Count > BadgeImport.MaxRows) { Message = $"The file has more than {BadgeImport.MaxRows:N0} rows. Split it and import each part."; return; }
            _table = table;
            FileName = name;
            Columns = CsvColumnRow.For(table, BadgeImport.Fields, BadgeImport.GuessMapping(table.Headers).Select(BadgeImport.Info).ToList());
        }
        catch (InvalidDataException ex) { Message = "Olympus can't read this file: " + ex.Message; }
        catch (FormatException ex) { Message = "Olympus can't read this file: " + ex.Message; }
        catch (InvalidOperationException ex) { Message = "Olympus can't read this file: " + ex.Message; }
        catch (ArgumentException ex) { Message = "Olympus can't read this file: " + ex.Message; }
    }

    private void Reset()
    {
        (_table, _plan, _planSignature, _planSite) = (null, null, null, null);
        Warning = null;
        FileName = null;
        Columns = [];
        Summary = "";
        Planned = false;
        Skipped.Clear();
    }

    private IReadOnlyList<BadgeField> Mapping() => Columns.Select(c => c.Field is BadgeFieldInfo i ? i.Field : BadgeField.Ignore).ToList();

    /// <summary>What the preview was made from: the site, the unit, the period and every column's field. A change of any of them drops the preview.</summary>
    private string Signature() => string.Join("|", Site, Unit.Key, Start.Date?.ToString("yyyy-MM-dd"), End.Date?.ToString("yyyy-MM-dd"), string.Join(",", Mapping()));

    private void Invalidate()
    {
        if (_plan is null) return;
        (_plan, _planSignature, _planSite) = (null, null, null);
        Summary = "";
        Warning = null;
        Skipped.Clear();
        Planned = false;
        OnPropertyChanged(nameof(CanImport));
    }

    partial void OnSiteChanged(string? value) => Invalidate();

    partial void OnUnitChanged(BadgeDoseUnit value) => Invalidate();

    partial void OnColumnsChanged(ObservableCollection<CsvColumnRow> value)
    {
        foreach (var column in value) column.PropertyChanged += (_, _) => Invalidate();
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWarning))] private string? _warning;

    public bool HasWarning => !string.IsNullOrEmpty(Warning);

    [RelayCommand]
    private void Preview()
    {
        Message = null;
        if (_table is null) return;
        if (Site is null || !_sites.TryGetValue(Site, out var siteId)) { Message = "Choose the site for this report first."; return; }
        var mapping = Mapping();
        if (BadgeImport.MappingProblem(mapping, Start.Date is not null && End.Date is not null) is { } problem) { Message = problem; return; }
        var user = GlobalConfig.currentUser;
        if (!BadgeResults.MayOpen(user, siteId)) { Message = BadgeResults.Refusal; return; }
        using var connection = Db.Open();
        _plan = BadgeImport.Plan(siteId, _table, mapping, Unit, Start.Date, End.Date, BadgeImport.StoredOf(connection, siteId), _today());
        (_planSignature, _planSite) = (Signature(), siteId);
        Skipped.Clear();
        foreach (var row in _plan.Rows.Where(r => r.IsSkipped).Take(50)) Skipped.Add($"Row {row.RowNumber}: {string.Join("; ", row.Problems)}");
        var notImported = Columns.Where(c => c.Field is BadgeFieldInfo { IsNotImported: true }).Select(c => c.Header).ToList();
        var notes = new List<string>();
        if (notImported.Count > 0) notes.Add("Not imported: " + string.Join(", ", notImported.Select(h => $"\"{h}\"")) + ". Nothing from these columns is kept.");
        if (_plan.UnitDoubt(BadgeLevels.Current()) is { } doubt) notes.Add(doubt);
        Warning = notes.Count == 0 ? null : string.Join(" ", notes);
        var period = _plan.Period;
        Summary = $"Site {Site}, " + (period is { } p ? $"{p.Start:yyyy-MM-dd} to {p.End:yyyy-MM-dd}, " : "") + $"unit {Unit.Label}: {_plan.Ready.Count} result{(_plan.Ready.Count == 1 ? "" : "s")} for {_plan.People} " +
                  $"{(_plan.People == 1 ? "person" : "people")} to import, {_plan.Skipped} skipped" + (_plan.Highest is { } top ? $", highest dose {top.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture)} mSv" : "") +
                  (_plan.ReadAsZero > 0 ? $", {_plan.ReadAsZero} read as zero (\"ND\", \"<0.1\")" : "") + ".";
        Planned = true;
        OnPropertyChanged(nameof(CanImport));
    }

    [RelayCommand]
    private void Import()
    {
        if (_plan is null || _planSite is not { } siteId) return;
        if (_planSignature != Signature()) { Invalidate(); Message = "The site, unit, period or columns changed after the preview. Press Preview again."; return; }
        try
        {
            var added = BadgeResults.Add(GlobalConfig.currentUser, siteId, _plan.Ready, FileName, _today());
            Message = $"{added} result{(added == 1 ? "" : "s")} imported.";
            Reset();
            _imported();
        }
        catch (UnauthorizedAccessException ex) { Message = ex.Message; }
        catch (ArgumentException ex) { Message = ex.Message; }
        catch (InvalidOperationException ex) { Message = ex.Message; }
    }

    [RelayCommand]
    private void Cancel()
    {
        Reset();
        Message = null;
    }
}
