using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.ViewModels;

/// <summary>
/// The editor of one page cell (a reading or calculated cell outside a table). It writes straight into the <see cref="PageCell"/> it wraps with
/// the same rules as <see cref="PageColumnEditorViewModel"/>: a unit only on a reading or calculated cell, decimals and a formula only on a
/// calculated cell. Each edit tells the page editor. The id changes only through <see cref="PageEditorViewModel.Rename"/>.
/// </summary>
public partial class PageCellEditorViewModel : ObservableObject
{
    private readonly PageEditorViewModel? _owner;
    [ObservableProperty] private bool _isIdLocked;
    [ObservableProperty] private string _originTag = string.Empty;

    internal PageCellEditorViewModel(PageCell model, bool idLocked, PageEditorViewModel? owner = null)
    {
        Model = model; _isIdLocked = idLocked; _owner = owner;
    }

    /// <summary>True when the page is a layer, so the tag and "Revert To Base" show.</summary>
    public bool IsLayer => OriginTag.Length > 0;
    partial void OnOriginTagChanged(string value) => OnPropertyChanged(nameof(IsLayer));

    internal static PageCellEditorViewModel From(PageCell cell, bool idLocked, PageEditorViewModel? owner = null) => new(cell, idLocked, owner);

    /// <summary>The page cell being edited (the object inside the page).</summary>
    public PageCell Model { get; }

    /// <summary>The id of the page cell.</summary>
    public string Id => Model.Id;
    public string Kind => Model.Kind;
    public bool IsCalculated => Kind == PageColumn.Calculated;
    public bool CanEditUnit => Kind is PageColumn.Reading or PageColumn.Calculated;
    public bool CanEditDecimals => IsCalculated;
    public bool CanEditFormula => IsCalculated;
    private bool ReadOnly => _owner?.IsReadOnly == true;

    public string Label
    {
        get => Model.Label ?? Model.Id;
        set
        {
            var next = Blank(value);
            if (ReadOnly || next == Model.Label) return;
            Model.Label = next; Changed(nameof(Label));
        }
    }

    public string? Unit
    {
        get => Model.Unit;
        set
        {
            var next = Blank(value);
            if (ReadOnly || !CanEditUnit || next == Model.Unit) return;
            Model.Unit = next; Changed(nameof(Unit));
        }
    }

    public int? Decimals
    {
        get => Model.Decimals;
        set
        {
            if (ReadOnly || !CanEditDecimals || value == Model.Decimals) return;
            Model.Decimals = value; Changed(nameof(Decimals));
        }
    }

    public string? Formula
    {
        get => Model.Formula;
        set
        {
            var next = Blank(value);
            if (ReadOnly || !CanEditFormula || next == Model.Formula) return;
            Model.Formula = next; Changed(nameof(Formula));
        }
    }

    /// <summary>The demo value shown in the preview (reading cells); null for none.</summary>
    public double? Demo
    {
        get => Model.Demo;
        set
        {
            if (ReadOnly || Kind != PageColumn.Reading || value == Model.Demo) return;
            Model.Demo = value; Changed(nameof(Demo)); OnPropertyChanged(nameof(DemoText));
        }
    }

    /// <summary>The demo value as text. A blank clears it; a text that is not a number is refused.</summary>
    public string DemoText
    {
        get => Model.Demo?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Demo = null;
            else if (double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var number)) Demo = number;
            else OnPropertyChanged();   // refused: the box goes back to the stored value
        }
    }

    /// <summary>What the formula editor checks a calculated cell against. Null for a reading cell.</summary>
    public ValidationContext? FormulaContext => IsCalculated ? _owner?.CellFormulaContext() : null;

    /// <summary>The first formula error as "code message", or empty.</summary>
    public string FormulaProblemText =>
        IsCalculated && FormulaContext is { } ctx && FormulaValidator.Validate(Model.Formula, ctx).Errors.FirstOrDefault() is { } e ? $"{e.Code} {e.Message}" : string.Empty;

    /// <summary>Raises the context and the error text again: the page editor dropped its cached context after an edit.</summary>
    internal void RefreshFormulaContext() { OnPropertyChanged(nameof(FormulaContext)); OnPropertyChanged(nameof(FormulaProblemText)); }

    /// <summary>Raises every property again after the page editor changed the model (a rename or a revert).</summary>
    internal void Refresh() => OnPropertyChanged(string.Empty);

    // ----- card: collapse state, problems, the "⋯" menu commands (view state only; nothing is stored) -----

    /// <summary>True when the page is read-only (a page removed in the layer): the card body and its menu are disabled.</summary>
    public bool IsReadOnly => _owner?.IsReadOnly == true;

    /// <summary>True when the cell's card shows its editor; kept by the page editor (by cell id) while the screen is open.</summary>
    public bool IsExpanded
    {
        get => _owner?.IsCardExpanded(PageEditorViewModel.CellCardKey(Model.Id), _owner.Page.Cells.FirstOrDefault() == Model) ?? true;
        set
        {
            if (IsExpanded == value) return;
            _owner?.SetCardExpanded(PageEditorViewModel.CellCardKey(Model.Id), value);
            OnPropertyChanged();
        }
    }

    /// <summary>Opens or closes the card.</summary>
    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    /// <summary>The validator's messages about this cell, shown at the top of its card.</summary>
    public ObservableCollection<string> CardProblems { get; } = new();
    public int ProblemCount => CardProblems.Count;
    public bool HasProblems => CardProblems.Count > 0;
    public string ProblemCountText => ProblemCount == 1 ? "1 problem" : $"{ProblemCount} problems";

    internal void SetProblems(IEnumerable<string> messages)
    {
        CardProblems.Clear();
        foreach (var message in messages) CardProblems.Add(message);
        OnPropertyChanged(nameof(ProblemCount)); OnPropertyChanged(nameof(HasProblems)); OnPropertyChanged(nameof(ProblemCountText));
    }

    /// <summary>"⋯" menu, in a layer: Revert To Base for this cell.</summary>
    [RelayCommand]
    private void RevertCellToBase() => _owner?.RevertToBase(null, Model.Id);

    /// <summary>"⋯" menu: removes the cell (the whole-draft Undo brings it back).</summary>
    [RelayCommand]
    private void RemoveCell() => _owner?.RemoveCell(Model.Id);

    private void Changed(string name)
    {
        OnPropertyChanged(name); OnPropertyChanged(nameof(FormulaProblemText));
        _owner?.Edited();
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
