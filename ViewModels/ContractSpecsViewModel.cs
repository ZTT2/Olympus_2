using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One editable promise of the contract in the Contract Specifications dialog.</summary>
public sealed partial class ContractRowViewModel : ObservableObject
{
    /// <summary>The stored row's id (0 for a new row), so a save updates the row in place.</summary>
    public int Id { get; private set; }

    [ObservableProperty] private string? _quantity;
    [ObservableProperty] private string? _testId;
    [ObservableProperty] private string? _promisedText;
    [ObservableProperty] private string? _tolerance;
    [ObservableProperty] private string? _unit;
    [ObservableProperty] private string? _conditions;
    [ObservableProperty] private bool _fieldComparable = true;
    [ObservableProperty] private string? _clause;

    public static ContractRowViewModel From(ContractSpec s) => new()
    {
        Id = s.Id, Quantity = s.Quantity, TestId = s.TestId, PromisedText = s.Promised?.ToString("0.###", CultureInfo.CurrentCulture), Tolerance = s.Tolerance,
        Unit = s.Unit, Conditions = s.Conditions, FieldComparable = s.FieldComparable, Clause = s.Clause
    };

    /// <summary>The promised value as typed (this culture or invariant); null when blank or unreadable.</summary>
    public double? Promised =>
        double.TryParse(PromisedText, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) ||
        double.TryParse(PromisedText, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : null;

    public bool PromisedUnreadable => !string.IsNullOrWhiteSpace(PromisedText) && Promised is null;

    public ContractSpec ToSpec(int unitId, int order) => new(Id, unitId, Quantity?.Trim() ?? "", TestId, Promised, Tolerance, Unit, Conditions, FieldComparable, Clause, order);
}

/// <summary>
/// Contract Specifications… on a unit (B5.27): the promises of the purchase contract (quantity, promised value, tolerance, conditions,
/// field-comparable flag, clause), saved on the unit; Compare reads the unit's acceptance test and shows each promise as Met, Missed,
/// Not tested or Missed but not comparable in the field; the vendor punch list (missed promises only) exports as PDF or CSV.
/// </summary>
public sealed partial class ContractSpecsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;
    private readonly string _siteName;
    private DateTime? _testDate;
    private bool _signed = true;
    private string _savedSignature = "";
    private string? _comparedSignature;

    public ContractSpecsViewModel(DialogManager dialog, Units unit, string siteName)
    {
        _dialog = dialog;
        _unit = unit;
        _siteName = siteName;
        CanEdit = GlobalConfig.currentUser is not { } user || ClientAccess.CanEdit(user);
        foreach (var s in ContractSpecs.ForUnit(unit.id ?? 0)) Rows.Add(ContractRowViewModel.From(s));
        _savedSignature = Signature();
        // A unit merged into this one brings its promises along: the same quantity twice is probably the same promise from both.
        var twice = Rows.Where(r => !string.IsNullOrWhiteSpace(r.Quantity)).GroupBy(r => (r.Quantity!.Trim().ToLowerInvariant(), r.TestId?.Trim().ToLowerInvariant() ?? "")).Where(g => g.Count() > 1)
            .Select(g => g.First().Quantity!.Trim()).ToList();
        if (twice.Count > 0) ComparisonNote = $"Listed twice: {string.Join(", ", twice)}. If this unit was merged with a duplicate, remove the extra rows and save.";
    }

    /// <summary>The rows' content as one string, to tell whether the table was changed since it was saved or compared.</summary>
    private string Signature() => string.Join("\n", Rows.Where(r => !string.IsNullOrWhiteSpace(r.Quantity)).Select(r =>
        string.Join("\t", r.Quantity?.Trim(), r.TestId?.Trim(), r.PromisedText?.Trim(), r.Tolerance?.Trim(), r.Unit?.Trim(), r.Conditions?.Trim(), r.FieldComparable, r.Clause?.Trim())));

    /// <summary>The message when the export would not match the saved promises, or null when it can go ahead.</summary>
    private string? ExportBlocker() =>
        Signature() != _savedSignature ? "Save the contract specifications first: the punch list is made from the saved promises."
        : _comparedSignature != _savedSignature ? "Compare again first: the table changed since the last comparison." : null;

    public string Title => "Contract Specifications";

    public string Subtitle => $"What the contract promises for the {Units.LabelWithSerial(_unit)}. Compare checks each promise against its acceptance test; the punch list holds the misses.";

    public bool CanEdit { get; }

    public ObservableCollection<ContractRowViewModel> Rows { get; } = new();

    public ObservableCollection<ContractLine> Lines { get; } = new();

    [ObservableProperty] private string? _validationMessage;
    [ObservableProperty] private string? _comparisonNote;

    public bool HasLines => Lines.Count > 0;

    public bool HasMisses => ContractSpecs.PunchList(Lines).Count > 0;

    /// <summary>Tolerance help shown under the table.</summary>
    public const string ToleranceHint = "Tolerance as the contract writes it: ±5%, ±0.5 mm, +5/−10 %, ≤ 2.0, ≥ 30, < 3 or > 1 (strict), max 2 or min 30 (a bare ≤ or ≥ means the promised value is the limit; " +
                                        "a percent with ≤ is the deviation from the promised value). " +
                                        "Test id is optional: without it the quantity must match the test's name. Untick Field-comparable for a promise that only holds under factory conditions.";

    [RelayCommand]
    private void AddRow()
    {
        if (CanEdit) Rows.Add(new ContractRowViewModel());
    }

    [RelayCommand]
    private void RemoveRow(ContractRowViewModel? row)
    {
        if (CanEdit && row is not null) Rows.Remove(row);
    }

    /// <summary>The rows as specs; false (with the message set) when a promised value can't be read.</summary>
    private bool TrySpecs(out List<ContractSpec> specs)
    {
        specs = [];
        var order = 0;
        foreach (var r in Rows.Where(r => !string.IsNullOrWhiteSpace(r.Quantity)))
        {
            if (r.PromisedUnreadable)
            {
                ValidationMessage = $"“{r.Quantity!.Trim()}”: the promised value is not a number.";
                return false;
            }

            specs.Add(r.ToSpec(_unit.id ?? 0, order++));
        }

        return true;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (!CanEdit || !TrySpecs(out var specs)) return;
        ValidationMessage = Attempt(() => ContractSpecs.Replace(_unit.id ?? 0, specs), "Could not save the contract specifications.");
        if (ValidationMessage is not null) return;
        // Reload so every row carries its stored id (a later save updates in place).
        var stored = ContractSpecs.ForUnit(_unit.id ?? 0);
        Rows.Clear();
        foreach (var s in stored) Rows.Add(ContractRowViewModel.From(s));
        _savedSignature = Signature();
        ComparisonNote = $"Saved {specs.Count} promise{(specs.Count == 1 ? "" : "s")}.";
    }

    [RelayCommand]
    private void Compare()
    {
        ValidationMessage = null;
        if (!TrySpecs(out var specs)) return;
        TestSession? session = null;
        var problem = Attempt(() =>
        {
            var sessions = TestManager.GetSessions(_unit.id ?? 0);
            if (ContractSpecs.AcceptanceSession(sessions) is { Id: { } id }) session = TestManager.GetSession(id);
        }, "Could not read the acceptance test.");
        if (problem is not null)
        {
            ValidationMessage = problem;
            return;
        }

        Lines.Clear();
        if (session is null)
        {
            ComparisonNote = "This unit has no test of type Acceptance test yet.";
            _testDate = null;
            _comparedSignature = null;
        }
        else
        {
            _testDate = session.TestDate;
            _signed = session.SignedDate is not null;
            _comparedSignature = Signature();
            foreach (var line in ContractSpecs.Compare(specs, session.Results)) Lines.Add(line);
            var met = Lines.Count(l => l.Verdict == ContractVerdict.Met);
            ComparisonNote = $"Acceptance test of {session.TestDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" +
                             (_signed ? "" : " (" + ContractSpecs.DraftBanner + ")") +
                             $": {met} met, {ContractSpecs.PunchList(Lines).Count} missed, {Lines.Count(l => l.Verdict == ContractVerdict.NotTested)} not tested.";
        }

        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(HasMisses));
    }

    private string FileLabel => Units.LabelWithSerial(_unit);

    private void SaveFailed(Exception e)
    {
        LogService.Error("Contract specifications: could not save the punch list", e);
        ValidationMessage = UserMessages.For(e, "Could not save the punch list.");
    }

    [RelayCommand]
    private async Task ExportPunchPdf(Control? anchor)
    {
        if (!HasMisses && Lines.Count == 0) return;
        if (ExportBlocker() is { } blocked) { ValidationMessage = blocked; return; }
        var lines = Lines.ToList();
        var signed = _signed;
        var label = FileLabel;
        var site = _siteName;
        var date = _testDate;
        ValidationMessage = null;
        try
        {
            var saved = await ExportService.SaveAsync(anchor, "Save the punch list", ContractPunchListSheet.FileName(label, DateTime.Today), ExportService.PdfFile,
                () => Task.Run(() => ContractPunchListSheet.GeneratePdf(label, site, date, lines, PracticeBrandManager.LoadLetterhead(), signed)));
            if (saved is not null) ComparisonNote = $"Saved {saved}";
        }
        catch (IOException e) { SaveFailed(e); }
        catch (UnauthorizedAccessException e) { SaveFailed(e); }
        catch (InvalidOperationException e) { SaveFailed(e); }
    }

    /// <summary>The punch list as CSV text (the missed promises; with every promise when <paramref name="all"/>).</summary>
    internal string CsvText(bool all)
    {
        var csv = CsvWriter.Build(ContractSpecs.CsvHeaders, ContractSpecs.CsvRows(all ? Lines : ContractSpecs.PunchList(Lines), _signed));
        return _signed ? csv : ContractSpecs.DraftBanner + Environment.NewLine + csv;
    }

    [RelayCommand]
    private async Task ExportPunchCsv(Control? anchor)
    {
        if (Lines.Count == 0) return;
        if (ExportBlocker() is { } blocked) { ValidationMessage = blocked; return; }
        var csv = CsvText(all: false);
        ValidationMessage = null;
        try
        {
            var saved = await ExportService.SaveAsync(anchor, "Save the punch list", ContractPunchListSheet.FileName(FileLabel, DateTime.Today).Replace(".pdf", ".csv"),
                ExportService.CsvFile, () => Task.Run(() => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray()));
            if (saved is not null) ComparisonNote = $"Saved {saved}";
        }
        catch (IOException e) { SaveFailed(e); }
        catch (UnauthorizedAccessException e) { SaveFailed(e); }
        catch (InvalidOperationException e) { SaveFailed(e); }
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
