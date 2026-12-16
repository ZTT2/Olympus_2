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

    public BadgeImportPanelViewModel(Func<DateTime> today, Action imported)
    {
        (_today, _imported) = (today, imported);
        Start = new ComplianceField("Period start (when the file has none)", FieldKind.Date);
        End = new ComplianceField("Period end (when the file has none)", FieldKind.Date);
        Start.Clear();
        End.Clear();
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
        if (Site is null || !sites.ContainsKey(Site)) Site = sites.Keys.FirstOrDefault();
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
        Reset();
        try
        {
            var table = data.AsSpan().StartsWith("PK"u8)
                ? XlsxReader.Read(data, BadgeImport.MaxRows).FirstOrDefault(s => s.Table.Rows.Count > 0)?.Table
                : CsvReader.Read(System.Text.Encoding.UTF8.GetString(data));
            if (table is null || table.Headers.Count == 0 || table.Rows.Count == 0)
            {
                Message = "The file has no rows to import (the first row must name the columns).";
                return;
            }

            _table = table;
            FileName = name;
            Columns = CsvColumnRow.For(table, BadgeImport.Fields, BadgeImport.GuessMapping(table.Headers).Select(BadgeImport.Info).ToList());
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidOperationException or ArgumentException)
        {
            Message = "Olympus can't read this file: " + ex.Message;
        }
    }

    private void Reset()
    {
        (_table, _plan) = (null, null);
        FileName = null;
        Columns = [];
        Summary = "";
        Planned = false;
        Skipped.Clear();
    }

    private IReadOnlyList<BadgeField> Mapping() => Columns.Select(c => c.Field is BadgeFieldInfo i ? i.Field : BadgeField.Ignore).ToList();

    [RelayCommand]
    private void Preview()
    {
        Message = null;
        if (_table is null) return;
        if (Site is null || !_sites.TryGetValue(Site, out var siteId)) { Message = "Choose the site."; return; }
        var mapping = Mapping();
        if (BadgeImport.MappingProblem(mapping, Start.Date is not null && End.Date is not null) is { } problem) { Message = problem; return; }
        var user = GlobalConfig.currentUser;
        if (!BadgeResults.MayOpen(user, siteId)) { Message = BadgeResults.Refusal; return; }
        using var connection = Db.Open();
        _plan = BadgeImport.Plan(siteId, _table, mapping, Unit, Start.Date, End.Date, BadgeImport.StoredOf(connection, siteId), _today());
        Skipped.Clear();
        foreach (var row in _plan.Rows.Where(r => r.IsSkipped).Take(50)) Skipped.Add($"Row {row.RowNumber}: {string.Join("; ", row.Problems)}");
        Summary = $"{_plan.Ready.Count} to import, {_plan.Skipped} skipped" + (_plan.ReadAsZero > 0 ? $", {_plan.ReadAsZero} read as zero (\"ND\", \"<0.1\")" : "") + ".";
        Planned = true;
        OnPropertyChanged(nameof(CanImport));
    }

    [RelayCommand]
    private void Import()
    {
        if (_plan is null || Site is null || !_sites.TryGetValue(Site, out var siteId)) return;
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
