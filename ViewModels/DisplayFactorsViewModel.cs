using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>What the Display Factors dialog knows of one unit: its stored factors and the ones its newest signed test suggests (read off the UI thread).</summary>
public sealed record DisplayFactorUnit(Units Unit, string Label, DisplayFactor? Kap, DisplayFactor? Kar, DisplayFactor? KapFromTest, DisplayFactor? KarFromTest);

/// <summary>One factor box of a unit in the Display Factors dialog (B3.07): the stored factor, the test's suggestion with Use, and what is typed.</summary>
public sealed partial class DisplayFactorCell : ObservableObject
{
    private readonly DisplayFactor? _stored;
    private DisplayFactor? _used;

    public DisplayFactorCell(int unitId, string quantity, DisplayFactor? stored, DisplayFactor? fromTest)
    {
        UnitId = unitId;
        Quantity = quantity;
        _stored = stored;
        FromTest = fromTest is not null && (stored is null || stored.SessionId != fromTest.SessionId || Math.Abs(stored.Factor - fromTest.Factor) > 1e-9) ? fromTest : null;
        _text = stored is null ? null : DisplayFactors.Format(stored.Factor);
    }

    public int UnitId { get; }
    public string Quantity { get; }
    public DisplayFactor? FromTest { get; }
    public bool HasFromTest => FromTest is not null;

    /// <summary>"From test 12/06/2026: × 1.08" with the test's name in the tip.</summary>
    public string FromTestText => FromTest is { } f ? $"Test {f.MeasuredDate.ToString("d", CultureInfo.CurrentCulture)}: {f.FactorText}" : string.Empty;

    public string FromTestTip => FromTest is { } f ? $"{f.SourceText}. Measured ÷ displayed {Quantity}." : string.Empty;

    /// <summary>"Displayed air kerma accuracy, signed test of 12/06/2026" under the box; "None" when no factor is kept.</summary>
    public string StoredText => _stored?.SourceText ?? "No factor kept";

    [ObservableProperty] private string? _text;
    [ObservableProperty] private string? _error;

    partial void OnTextChanged(string? value)
    {
        Error = null;
        if (_used is not null && !SameNumber(value, _used.Factor)) _used = null;
    }

    [RelayCommand]
    private void UseFromTest()
    {
        if (FromTest is not { } f) return;
        Text = DisplayFactors.Format(f.Factor);
        _used = f;
    }

    /// <summary>True when the box says something else than the kept factor.</summary>
    public bool IsChanged => string.IsNullOrWhiteSpace(Text) ? _stored is not null : _stored is null || !SameNumber(Text, _stored.Factor);

    /// <summary>The factor to keep (null: clear it), or the problem with what was typed.</summary>
    public (DisplayFactor? Factor, string? Problem) Read(DateTime today, string? by)
    {
        if (string.IsNullOrWhiteSpace(Text)) return (null, null);
        if (!DoseWorksheet.TryNumber(Text.Trim(), out var value)) return (null, $"'{Text.Trim()}' is not a number.");
        if (DisplayFactors.Problem(Quantity, value) is { } problem) return (null, problem);
        return _used is { } used && SameNumber(Text, used.Factor)
            ? (used with { UnitId = UnitId }, null)
            : (new DisplayFactor(UnitId, Quantity, value, today, null, "Entered by " + (by ?? "a physicist")), null);
    }

    private static bool SameNumber(string? text, double value) =>
        text is not null && DoseWorksheet.TryNumber(text.Trim(), out var typed) && Math.Abs(typed - value) < 0.0005;
}

/// <summary>One unit's row of the Display Factors dialog.</summary>
public sealed class DisplayFactorRow
{
    public DisplayFactorRow(DisplayFactorUnit unit)
    {
        Label = unit.Label;
        var id = unit.Unit.id ?? 0;
        Kap = new DisplayFactorCell(id, DisplayFactors.Kap, unit.Kap, unit.KapFromTest);
        Kar = new DisplayFactorCell(id, DisplayFactors.Kar, unit.Kar, unit.KarFromTest);
    }

    public string Label { get; }
    public DisplayFactorCell Kap { get; }
    public DisplayFactorCell Kar { get; }
}

/// <summary>
/// Display Factors… (B3.07): the X-ray and fluoroscopy units of the Dosimetry page's scope, each with its KAP and Ka,r display factor
/// (measured ÷ displayed). A unit whose newest signed test measured the display accuracy offers that test's factor (Use); a factor may
/// also be typed, or emptied to remove it. Save keeps the changed ones; nothing else changes.
/// </summary>
public sealed partial class DisplayFactorsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public DisplayFactorsViewModel(DialogManager dialog, IEnumerable<DisplayFactorUnit> units)
    {
        _dialog = dialog;
        Rows = new ObservableCollection<DisplayFactorRow>(units.Select(u => new DisplayFactorRow(u)));
    }

    public string DialogTitle => "Display Factors";

    public string Lead => "Measured ÷ displayed KAP and Ka,r at each unit's test. Dose Monitoring applies them when asked and the dose report " +
                         "worksheet offers them; the displayed values are always kept.";

    public ObservableCollection<DisplayFactorRow> Rows { get; }
    public bool HasRows => Rows.Count > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>How many factors Save changed (for the page's toast).</summary>
    public int Saved { get; private set; }

    /// <summary>Writes a factor (a test seam); <see cref="DisplayFactors.Set"/> and <see cref="DisplayFactors.Clear"/> in the app.</summary>
    internal Action<DisplayFactor> Set { get; init; } = f => DisplayFactors.Set(f, DateTime.UtcNow);
    internal Action<int, string> Clear { get; init; } = DisplayFactors.Clear;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        var cells = Rows.SelectMany(r => new[] { r.Kap, r.Kar }).Where(c => c.IsChanged).ToList();
        var plan = new List<(DisplayFactorCell Cell, DisplayFactor? Factor)>();
        foreach (var cell in cells)
        {
            var (factor, problem) = cell.Read(DateTime.Today, GlobalConfig.currentUser?.DisplayName);
            if (problem is not null)
            {
                cell.Error = problem;
                ValidationMessage ??= problem;
                continue;
            }

            plan.Add((cell, factor));
        }

        if (ValidationMessage is not null) return;
        ValidationMessage = Attempt(() =>
        {
            foreach (var (cell, factor) in plan)
                if (factor is null) Clear(cell.UnitId, cell.Quantity);
                else Set(factor);
        }, "Could not save the display factors.");
        if (ValidationMessage is not null) return;
        Saved = plan.Count;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>The X-ray and fluoroscopy units of <paramref name="units"/>, read with their factors and tests (call it off the UI thread).</summary>
    public static List<DisplayFactorUnit> Read(IEnumerable<Units> units, Func<Units, string> label)
    {
        var chosen = units.Where(u => u.id is not null && ModalityGroup.ForModality(u.Modality)?.Name is ModalityGroup.XRay or ModalityGroup.Fluoroscopy)
            .OrderBy(label, StringComparer.CurrentCultureIgnoreCase).ToList();
        var stored = DisplayFactors.ForUnits(chosen.Select(u => u.id!.Value));
        return chosen.Select(u =>
        {
            var id = u.id!.Value;
            return new DisplayFactorUnit(u, label(u), stored.GetValueOrDefault((id, DisplayFactors.Kap)), stored.GetValueOrDefault((id, DisplayFactors.Kar)),
                DisplayFactors.FromLastTest(id, DisplayFactors.Kap), DisplayFactors.FromLastTest(id, DisplayFactors.Kar));
        }).ToList();
    }
}
