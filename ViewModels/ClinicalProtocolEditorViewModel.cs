using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One cell of the editor's series (CT) or sequence (MR) table.</summary>
public sealed partial class SeriesCellEditor : ObservableObject, Controls.IColumnWeight
{
    public SeriesCellEditor(ClinicalProtocolFields.SeriesColumn column, string? value)
    {
        Column = column;
        _value = _shown = column.IsNumber && value is not null ? NumberText.ForDisplay(value, CultureInfo.CurrentCulture) : value;
        _stored = value;
    }

    // A number not typed again is saved exactly as stored (so an unchanged unit copy still matches its library protocol).
    private readonly string? _shown;
    private readonly string? _stored;

    public ClinicalProtocolFields.SeriesColumn Column { get; }
    public string Header => Column.Header;
    public bool IsChoice => Column.Choices is { Count: > 0 };
    public bool IsText => !IsChoice;
    /// <summary>The column's choices, plus a value typed or pasted that is not one of them (so it still shows, and can be changed).</summary>
    public IReadOnlyList<string> Options => Column.Choices is not { } choices ? Array.Empty<string>()
        : Value is { Length: > 0 } v && !choices.Contains(v) ? choices.Append(v).ToList() : choices;

    /// <summary>The column's share of the table's width (the table always fits; it never scrolls sideways): name and notes get
    /// the room, choices and words a little more than numbers.</summary>
    public double Weight => Column.Key is "name" or "notes" ? 2.4
        : Column.Key is "type" or "kernel" or "iterative" or "matrix" or "window" or "plane" ? 1.3 : IsChoice ? 1.1 : 1;

    [ObservableProperty] private string? _value;

    /// <summary>What is saved: numbers with a point, blanks as null.</summary>
    public string? Stored => Value.NullIfBlank() is not { } v ? null
        : Column.IsNumber ? Value == _shown ? _stored.NullIfBlank() : NumberText.NormaliseTyped(v, CultureInfo.CurrentCulture) : v;
}

/// <summary>One row of the editor's sequence (MR) or recon (CT scan) table.</summary>
public sealed class SeriesRowEditor
{
    public SeriesRowEditor(ClinicalProtocolKind kind, IReadOnlyDictionary<string, string?>? values)
        : this(ClinicalProtocolFields.SeriesColumns(kind), values)
    {
    }

    public SeriesRowEditor(IReadOnlyList<ClinicalProtocolFields.SeriesColumn> columns, IReadOnlyDictionary<string, string?>? values)
    {
        Cells = columns.Select(c => new SeriesCellEditor(c, values is not null && values.TryGetValue(c.Key, out var v) ? v : null)).ToList();
    }

    public IReadOnlyList<SeriesCellEditor> Cells { get; }

    public IReadOnlyDictionary<string, string?> ToValues() =>
        Cells.Where(c => c.Stored is not null).ToDictionary(c => c.Column.Key, c => c.Stored);
}

/// <summary>
/// Adds a clinical protocol to a site's library or to a CT or MR unit, or changes one (the clinical-protocols decision): the
/// general fields, the technique by section (CT: the ACR protocol form's parameters and the practice level; MR: coil,
/// contrast, position, SAR), and the series or sequences as a table. CT shows the CTDIvol check as values are typed. A
/// unit's copy of a site protocol keeps the library's name, region, patient group and ACR mapping; what it sets differently
/// is kept as the unit's own. Shown as a dialog (Add) or inside the Protocols tab's details pane (Edit).
/// </summary>
public partial class ClinicalProtocolEditorViewModel : ViewModelBase
{
    public const string NoAcr = "None";

    private readonly Action<bool> _close;
    private readonly Units? _unit;
    private readonly int _siteId;
    private readonly ClinicalProtocol? _existing;

    /// <param name="close">Closes the editor: true after a save.</param>
    /// <param name="unit">The unit the protocol is for; null for a site library protocol.</param>
    /// <param name="existing">The protocol to change; null to add one.</param>
    /// <param name="start">The values a new protocol starts with (Duplicate); null for an empty one.</param>
    public ClinicalProtocolEditorViewModel(Action<bool> close, Units? unit, int siteId, ClinicalProtocolKind kind, ClinicalProtocol? existing,
        ClinicalProtocolDraft? start, bool inline = false)
    {
        _close = close;
        _unit = unit;
        _siteId = siteId;
        _existing = existing;
        IsInline = inline;
        Kind = kind;
        LibraryNote = existing is { IsCopy: true } copy
            ? copy.DiffersFromLibrary
                ? "A copy of a site protocol. This unit sets its own " + string.Join(", ", OwnLabels(copy)) + "; everything else follows the site library."
                : "A copy of a site protocol: it follows the site library. Change a value to set it for this unit only."
            : null;
        var from = existing is not null ? ClinicalProtocolDraft.From(existing) : start;
        _name = from?.Name;
        _bodyRegion = from?.BodyRegion;
        _patientGroup = from?.PatientGroup ?? (kind == ClinicalProtocolKind.Mr ? null : "Adult");
        _status = from?.Status ?? ClinicalProtocolStatus.Draft;
        _notes = from?.Notes;
        AcrOptions = new[] { NoAcr }.Concat(kind == ClinicalProtocolKind.Ct
            ? CtProtocols.All.Select(p => p.Name)
            : ClinicalProtocolFields.AcrMrProtocols).ToList();
        _selectedAcr = kind == ClinicalProtocolKind.Ct
            ? CtProtocols.All.FirstOrDefault(p => p.Key == from?.AcrProtocol)?.Name ?? NoAcr
            : from?.AcrProtocol ?? NoAcr;

        var values = from?.Values ?? new Dictionary<string, string?>();
        var shown = ClinicalProtocolFields.For(kind, unit?.Make);
        // MR: values the editor doesn't show are kept as they are when it is saved. CT: a technique saved on the protocol
        // before scans is read onto its scans below, so it is not kept here too.
        _hiddenValues = kind == ClinicalProtocolKind.Ct ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            : values.Where(v => shown.All(f => !string.Equals(f.Key, v.Key, StringComparison.OrdinalIgnoreCase)))
                .ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
        Fields = shown.Select(f => new ReferenceFieldEditor(f, values.TryGetValue(f.Key, out var v) ? v : null)).ToList();
        Sections = Fields.GroupBy(f => f.Field.Section).Select(g => new ReferenceFieldSection(g.Key, g.ToList())).ToList();
        foreach (var f in Fields.Where(f => f.Field.Key is "level"))
            f.PropertyChanged += OnDoseFieldChanged;

        var series = from?.Series ?? Array.Empty<IReadOnlyDictionary<string, string?>>();
        if (kind == ClinicalProtocolKind.Ct)
        {
            Scans.CollectionChanged += (_, _) => Renumber();
            foreach (var scan in CtScans.Read(series, values)) Scans.Add(NewScan(scan));
            // (Only a new protocol: an existing one with no scans keeps none until some are added, so a copy still follows its library.)
            if (Scans.Count == 0 && existing is null)
            {
                // A new protocol starts as a console's does: a topogram, then a helical scan.
                Scans.Add(NewScan(Scan(("scanMode", "Topogram"))));
                Scans.Add(NewScan(Scan(("scanMode", "Helical"))));
            }

            _selectedScan = Scans.FirstOrDefault(s => s.Value("scanMode") != "Topogram") ?? Scans.FirstOrDefault();
            Headers = CtScans.ReconColumns(_unit?.Make).Select(c => new SeriesCellEditor(c, null)).ToList();
            RefreshDose();
        }
        else
        {
            foreach (var row in series) Rows.Add(new SeriesRowEditor(kind, row));
            if (Rows.Count == 0) Rows.Add(new SeriesRowEditor(kind, null));
            Headers = ClinicalProtocolFields.SeriesColumns(kind).Select(c => new SeriesCellEditor(c, null)).ToList();
        }
    }

    private static IEnumerable<string> OwnLabels(ClinicalProtocol copy) =>
        ClinicalProtocolFields.For(copy.Kind).Where(f => copy.OwnKeys.Contains(f.Key)).Select(f => f.Label.ToLowerInvariant())
            .Concat(copy.OwnSeries ? new[] { ClinicalProtocolFields.SeriesName(copy.Kind).ToLowerInvariant() } : Array.Empty<string>());

    public ClinicalProtocolKind Kind { get; }
    public bool IsCt => Kind == ClinicalProtocolKind.Ct;
    public bool IsNew => _existing is null;
    public bool IsInline { get; }
    public bool IsDialog => !IsInline;

    /// <summary>A site library protocol (new or changed).</summary>
    public bool IsLibrary => _unit is null;

    /// <summary>A unit's copy of a site protocol: its general fields are the library's.</summary>
    public bool IsCopy => _existing?.IsCopy == true;

    public bool CanEditGeneral => !IsCopy;

    /// <summary>For a unit copy: what it sets itself.</summary>
    public string? LibraryNote { get; }

    public bool HasLibraryNote => LibraryNote is not null;

    public string DialogTitle => IsNew
        ? IsLibrary ? $"Add Site {ClinicalProtocolFields.KindText(Kind)} Protocol" : $"Add {ClinicalProtocolFields.KindText(Kind)} Protocol"
        : "Edit Protocol";

    public string SaveText => IsNew ? "Add Protocol" : "Save";

    public string Subtitle => IsLibrary
        ? $"A protocol of the site's {ClinicalProtocolFields.KindText(Kind)} library: every {ClinicalProtocolFields.KindText(Kind)} unit of the site can use it, and each may set some values its own way."
        : $"A clinical protocol of the {Services.ExportService.UnitLabel(_unit!)} only" +
          (IsCt ? ", with its scans as set on the console: each scan's technique, the CTDIvol it displays and its recons." : ", with its sequences as set on the console.");

    public IReadOnlyList<string> BodyRegions => ClinicalProtocolFields.BodyRegions;
    public IReadOnlyList<string> PatientGroups => ClinicalProtocolFields.PatientGroups;
    public IReadOnlyList<string> Statuses => ClinicalProtocolStatus.All;
    public IReadOnlyList<string> AcrOptions { get; }

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _bodyRegion;
    [ObservableProperty] private string? _patientGroup;
    [ObservableProperty] private string _status;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(DoseSentence), nameof(DoseChip), nameof(DoseClass), nameof(HasDose))] private string _selectedAcr;
    [ObservableProperty] private string? _notes;

    public IReadOnlyList<ReferenceFieldEditor> Fields { get; }
    public IReadOnlyList<ReferenceFieldSection> Sections { get; }

    public string SeriesHeading => ClinicalProtocolFields.SeriesName(Kind).ToUpperInvariant();
    public string AddRowText => IsCt ? "Add Series" : "Add Sequence";

    /// <summary>The table's column headers (cells with no value, for their header text and width).</summary>
    public IReadOnlyList<SeriesCellEditor> Headers { get; }

    public ObservableCollection<SeriesRowEditor> Rows { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))] private string? _validationMessage;
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _bodyRegionError;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    partial void OnNameChanged(string? value) => NameError = null;
    partial void OnBodyRegionChanged(string? value) => BodyRegionError = null;

    // ------------------------------------------------------------------ dose check (CT)

    private string? AcrKey => SelectedAcr == NoAcr ? null
        : IsCt ? CtProtocols.All.FirstOrDefault(p => p.Name == SelectedAcr)?.Key
        : SelectedAcr;

    /// <summary>The check as typed so far.</summary>
    private ClinicalDoseCheck Check => Preview().DoseCheck();

    public bool HasDose => IsCt;
    public string DoseSentence => IsCt ? Check.Sentence : "";
    public string DoseChip => Check.IsChecked ? Check.ChipText : "Not checked";

    public string DoseClass => ClassOf(Check.Status);

    private void OnDoseFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReferenceFieldEditor.EffectiveValue)) RefreshDose();
    }

    partial void OnSelectedAcrChanged(string value) => RefreshDose();

    /// <summary>The protocol's check (its worst scan's), each scan's own check, and the total DLP.</summary>
    private void RefreshDose()
    {
        OnPropertyChanged(nameof(DoseSentence));
        OnPropertyChanged(nameof(DoseChip));
        OnPropertyChanged(nameof(DoseClass));
        OnPropertyChanged(nameof(TotalDlpText));
        if (!IsCt) return;
        var preview = Preview();
        foreach (var scan in Scans)
        {
            var check = preview.CheckDose(scan.Value("ctdivol"), scan.Value("phantom"));
            scan.DoseChip = check.IsChecked ? check.ChipText : "Not checked";
            scan.DoseClass = ClassOf(check.Status);
            scan.DoseSentence = check.Sentence;
        }
    }

    /// <summary>"Total DLP 412 mGy·cm over 3 scans", or blank with none recorded.</summary>
    public string TotalDlpText => IsCt && CtScans.TotalDlp(Preview()) is { } dlp
        ? $"Total DLP {dlp.ToString("0.#", CultureInfo.CurrentCulture)} mGy·cm over {Scans.Count.Plural("scan")}"
        : "";

    private ClinicalProtocolDraft Draft()
    {
        var values = new Dictionary<string, string?>(_hiddenValues, StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fields) values[f.Field.Key] = f.EffectiveValue;
        var series = IsCt ? CtScans.ToRows(Scans.Select(s => s.ToScan())) : Rows.Select(r => r.ToValues()).ToList();
        return new(Kind, Name, BodyRegion, PatientGroup, Status, AcrKey, values, series, Notes);
    }

    // ------------------------------------------------------------------ scans (CT)

    /// <summary>CT: the protocol's scans in order, each with its technique and recons.</summary>
    public ObservableCollection<CtScanEditor> Scans { get; } = new();

    /// <summary>CT: the scan shown under the scan list.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedScan))] private CtScanEditor? _selectedScan;

    public bool HasSelectedScan => SelectedScan is not null;

    private CtScanEditor NewScan(CtScan? scan) => new(scan, _unit?.Make, RefreshDose);

    private static CtScan Scan(params (string Key, string? Value)[] values) =>
        new(values.ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase), Array.Empty<IReadOnlyDictionary<string, string?>>());

    private void Renumber()
    {
        for (var i = 0; i < Scans.Count; i++) Scans[i].Number = i + 1;
    }

    [RelayCommand]
    private void AddScan()
    {
        var scan = NewScan(Scan(("scanMode", "Helical")));
        Scans.Add(scan);
        SelectedScan = scan;
        RefreshDose();
    }

    /// <summary>Adds a copy of the selected scan after it (an expiration scan starts as the inspiration's, with its recons).</summary>
    [RelayCommand]
    private void DuplicateScan()
    {
        if (SelectedScan is not { } from) return;
        var scan = NewScan(from.ToScan());
        Scans.Insert(Scans.IndexOf(from) + 1, scan);
        SelectedScan = scan;
        RefreshDose();
    }

    [RelayCommand]
    private void RemoveScan()
    {
        if (SelectedScan is not { } scan) return;
        var i = Scans.IndexOf(scan);
        Scans.Remove(scan);
        SelectedScan = Scans.Count == 0 ? null : Scans[Math.Min(i, Scans.Count - 1)];
        RefreshDose();
    }

    [RelayCommand]
    private void MoveScanEarlier() => MoveScan(-1);

    [RelayCommand]
    private void MoveScanLater() => MoveScan(1);

    private void MoveScan(int by)
    {
        if (SelectedScan is not { } scan) return;
        var i = Scans.IndexOf(scan);
        if (i + by < 0 || i + by >= Scans.Count) return;
        Scans.Move(i, i + by);
        SelectedScan = scan;
    }

    [RelayCommand]
    private void AddRecon() => SelectedScan?.Recons.Add(new SeriesRowEditor(SelectedScan.Columns, null));

    private static string ClassOf(CtdiStatus status) => status switch
    {
        CtdiStatus.ExceedsPassFail => "Fail",
        CtdiStatus.AboveReference => "Warning",
        CtdiStatus.BelowReference => "Pass",
        _ => "Neutral"
    };

    /// <summary>The values the protocol holds that this unit's editor doesn't show (another make's).</summary>
    private readonly Dictionary<string, string?> _hiddenValues;

    /// <summary>The protocol as typed, for the dose check (never saved).</summary>
    private ClinicalProtocol Preview()
    {
        var d = Draft();
        return new ClinicalProtocol(0, _siteId, _unit?.id, _existing?.LibraryId, Kind, d.Name ?? "", d.BodyRegion ?? "", d.PatientGroup, d.Status ?? "", d.AcrProtocol,
            d.Values, d.Series, d.Notes, null, null, DateTime.MinValue);
    }

    // ------------------------------------------------------------------ series rows

    [RelayCommand]
    private void AddRow() => Rows.Add(new SeriesRowEditor(Kind, null));

    /// <summary>The table a row belongs to: the MR sequences, or the CT scan's recons that hold it.</summary>
    private ObservableCollection<SeriesRowEditor>? TableOf(SeriesRowEditor row) =>
        Rows.Contains(row) ? Rows : Scans.FirstOrDefault(s => s.Recons.Contains(row))?.Recons;

    [RelayCommand]
    private void RemoveRow(SeriesRowEditor? row)
    {
        if (row is not null) TableOf(row)?.Remove(row);
    }

    [RelayCommand]
    private void MoveRowUp(SeriesRowEditor? row)
    {
        if (row is null || TableOf(row) is not { } table) return;
        var i = table.IndexOf(row);
        if (i > 0) table.Move(i, i - 1);
    }

    /// <summary>
    /// Adds rows pasted from a spreadsheet to the sequence table (MR) or the selected scan's recons (CT): one line per row,
    /// cells separated by tabs, in the table's column order. Returns how many rows were added. An empty first row is replaced.
    /// </summary>
    public int PasteRows(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        if (IsCt && SelectedScan is null) return 0;
        var table = IsCt ? SelectedScan!.Recons : Rows;
        var columns = IsCt ? SelectedScan!.Columns : ClinicalProtocolFields.SeriesColumns(Kind);
        var lines = text.Replace("\r\n", "\n").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (table.Count == 1 && table[0].ToValues().Count == 0) table.Clear();
        foreach (var line in lines)
        {
            var cells = line.Split('\t');
            var values = new Dictionary<string, string?>();
            // Pasted numbers are typed text (this computer's decimal mark), stored with a point like any typed number.
            for (var i = 0; i < Math.Min(cells.Length, columns.Count); i++)
                values[columns[i].Key] = columns[i].IsNumber && cells[i].Trim() is { Length: > 0 } n
                    ? NumberText.NormaliseTyped(n, CultureInfo.CurrentCulture)
                    : cells[i].Trim();
            table.Add(new SeriesRowEditor(columns, values));
        }

        if (table.Count == 0) table.Add(new SeriesRowEditor(columns, null));
        return lines.Count;
    }

    // ------------------------------------------------------------------ save

    /// <summary>The first problem with what is typed, or null.</summary>
    internal string? Validate()
    {
        NameError = BodyRegionError = null;
        if (string.IsNullOrWhiteSpace(Name)) return NameError = "Enter the protocol's name.";
        if (string.IsNullOrWhiteSpace(BodyRegion)) return BodyRegionError = "Pick the body region.";
        foreach (var f in Fields)
            if (ReferenceModelSchema.Validate(f.Field, f.EffectiveValue) is { } error)
                return $"{f.Field.Label}: {error}";
        foreach (var scan in Scans)
            if (scan.Validate() is { } error)
            {
                SelectedScan = scan;   // show the scan with the problem
                return error;
            }

        for (var r = 0; r < Rows.Count; r++)
            foreach (var cell in Rows[r].Cells.Where(c => c.Column.IsNumber && c.Stored is not null))
                if (!ReferenceModelSchema.TryParseNumber(cell.Stored, out _))
                    return $"Sequence {r + 1}: {cell.Header} is not a number.";
        return null;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Validate();
        if (ValidationMessage is not null) return;
        var draft = Draft();
        ValidationMessage = _existing is { } p
            ? Attempt(() => ClinicalProtocols.Update(p.Id, draft), "Could not save the protocol.")
            : Attempt(() => SavedId = _unit is { } u ? ClinicalProtocols.AddToUnit(u.id!.Value, draft) : ClinicalProtocols.AddToLibrary(_siteId, draft),
                "Could not add the protocol.");
        if (ValidationMessage is not null) return;
        if (_existing is { } e) SavedId = e.Id;
        _close(true);
    }

    /// <summary>The protocol added or saved (0 until then).</summary>
    public int SavedId { get; private set; }

    [RelayCommand]
    private void Cancel() => _close(false);
}

/// <summary>Copies another CT or MR unit's protocols to this unit as drafts.</summary>
public partial class CopyProtocolsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly ClinicalProtocolKind _kind;

    public CopyProtocolsViewModel(DialogManager dialog, Units unit, ClinicalProtocolKind kind)
    {
        _dialog = dialog;
        _unit = unit;
        _kind = kind;
        var sites = EquipmentManager.GetSites().ToDictionary(s => s.SiteID ?? 0, s => s.Name ?? "Site");
        // The unit's own site first, then the others by site name.
        Units = EquipmentManager.GetUnits()
            .Where(u => u.id != unit.id && ClinicalProtocolFields.KindFor(u.Modality) == kind)
            .Select(u => new CopySourceUnit(u, $"{(sites.TryGetValue(u.SiteID ?? 0, out var s) ? s : "Site")} · {Units_Label(u)}"))
            .OrderBy(u => u.Unit.SiteID == unit.SiteID ? 0 : 1)
            .ThenBy(u => u.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        _source = Units.FirstOrDefault();
    }

    private static string Units_Label(Units u) => Services.ExportService.UnitLabel(u) +
                                                    (string.IsNullOrWhiteSpace(u.Room) ? "" : $" ({u.Room})");

    public string Subtitle =>
        $"Copies the {(_kind == ClinicalProtocolKind.Ct ? "CT" : "MR")} protocols of another unit to the {Services.ExportService.UnitLabel(_unit)} as drafts. " +
        "Protocols with a name this unit already has are skipped. Check each draft at this unit's console before you set it Active.";

    public IReadOnlyList<CopySourceUnit> Units { get; }
    public bool HasUnits => Units.Count > 0;
    public bool HasNoUnits => !HasUnits;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))] private string? _validationMessage;
    [ObservableProperty] private CopySourceUnit? _source;
    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The toast text after the copy.</summary>
    public string ResultText { get; private set; } = "";

    [RelayCommand]
    private void Copy()
    {
        if (Source is not { } from)
        {
            ValidationMessage = "Pick the unit to copy from.";
            return;
        }

        var copied = 0;
        ValidationMessage = Attempt(() => copied = ClinicalProtocols.CopyFrom(from.Unit.id!.Value, _unit.id!.Value, _kind), "Could not copy the protocols.");
        if (ValidationMessage is not null) return;
        if (copied == 0)
        {
            ValidationMessage = "That unit has no protocols this unit doesn't already have.";
            return;
        }

        ResultText = $"{copied.Plural("protocol")} copied as drafts";
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>A unit to copy protocols from, as the picker lists it.</summary>
public sealed record CopySourceUnit(Units Unit, string Label)
{
    public override string ToString() => Label;
}
