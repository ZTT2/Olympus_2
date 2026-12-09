using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Criteria;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One analysed series in the fill preview, with the protocol family whose rows it fills (changeable).</summary>
public sealed partial class PhantomFillSourceRow : ObservableObject
{
    private readonly Action _changed;

    public PhantomFillSourceRow(PhantomFillSource source, IReadOnlyList<ProtocolFamilyChoice> families, Action changed)
    {
        Source = source;
        Families = families;
        _changed = changed;
        _family = families.FirstOrDefault(f => f.Family == source.Family) ?? families[0];
    }

    public PhantomFillSource Source { get; }
    public string Name => Source.Name;
    public IReadOnlyList<ProtocolFamilyChoice> Families { get; }

    /// <summary>The series' rows depend on a protocol family (CT, MR); a fluoroscopy or ultrasound analysis has none to pick.</summary>
    public bool HasFamilyChoice => Families.Count > 1;
    [ObservableProperty] private ProtocolFamilyChoice _family;
    partial void OnFamilyChanged(ProtocolFamilyChoice value) => _changed();
}

/// <summary>One cell of the fill preview: where it goes, the value now and the new one, and whether it is entered.</summary>
public sealed partial class PhantomFillRow(PhantomCellFill fill, Action changed) : ObservableObject
{
    public PhantomCellFill Fill { get; } = fill;
    public string Where => $"{Fill.TableLabel} › {Fill.RowLabel} › {Fill.ColumnLabel}";
    public string Old => Fill.Old ?? "—";
    public string New => Fill.New;
    public string From => $"{Fill.Source}: {Fill.What}";
    /// <summary>"replaces your value" on a cell the physicist typed (unticked to start); empty otherwise.</summary>
    public string Cue => Fill.Ticked ? string.Empty : "replaces your value";
    [ObservableProperty] private bool _isTicked = fill.Ticked;
    partial void OnIsTickedChanged(bool value) => changed();
}

/// <summary>
/// The testing dialog's phantom reading fill preview (glossary: Phantom reading fill): every page cell the linked series' phantom analyses
/// would fill, with the value there now; empty cells start ticked, values the physicist typed start unticked. Changing a series' protocol
/// family plans again. Apply hands back the ticked cells (<see cref="Result"/>); nothing is entered before.
/// </summary>
public sealed partial class PhantomFillPreviewViewModel : ViewModelBase
{
    private readonly Func<IReadOnlyList<PhantomFillSource>, PhantomFillPlan> _plan;

    internal DialogManager? Dialog { get; set; }

    /// <param name="sources">The analyses, in the order they were found.</param>
    /// <param name="plan">Plans the cells of the sources as they stand (<see cref="PhantomReadingMap.Plan"/> over the session's pages).</param>
    public PhantomFillPreviewViewModel(IReadOnlyList<PhantomFillSource> sources, Func<IReadOnlyList<PhantomFillSource>, PhantomFillPlan> plan,
        IReadOnlyList<string>? notes = null)
    {
        _plan = plan;
        _extraNotes = notes ?? [];
        foreach (var s in sources)
            Sources.Add(new PhantomFillSourceRow(s,
                Olympus.PhantomQa.PhantomAnalyzers.All.FirstOrDefault(a => a.Id == s.AnalyzerId) is { Families.Count: 0 } ? [ProtocolFamilyChoice.Of(s.Family)]
                : s.Family is ProtocolFamily.MrBelowThreeTesla or ProtocolFamily.MrThreeTesla ? ProtocolFamilyChoice.Mr : ProtocolFamilyChoice.All,
                Replan));
        Replan();
    }

    private readonly IReadOnlyList<string> _extraNotes;

    public ObservableCollection<PhantomFillSourceRow> Sources { get; } = new();
    public BulkObservableCollection<PhantomFillRow> Rows { get; } = new();
    public IReadOnlyList<string> Notes { get; private set; } = [];
    public bool HasRows => Rows.Count > 0;
    public bool HasNotes => Notes.Count > 0;
    public int TickedCount => Rows.Count(r => r.IsTicked);
    public string ApplyText => $"Enter {TickedCount} value{(TickedCount == 1 ? string.Empty : "s")}";

    /// <summary>The ticked cells after Apply; null when cancelled.</summary>
    public IReadOnlyList<PhantomCellFill>? Result { get; private set; }

    /// <summary>The cells left unticked when applied.</summary>
    public int LeftUnticked { get; private set; }

    private void Replan()
    {
        var ticks = Rows.ToDictionary(r => (r.Fill.PageId, r.Fill.TableId, r.Fill.Row, r.Fill.ColumnId, r.Fill.New), r => r.IsTicked);
        var plan = _plan(Sources.Select(s => s.Source with { Family = s.Family.Family }).ToList());
        var rows = plan.Cells.Select(c => new PhantomFillRow(c, Changed)).ToList();
        foreach (var row in rows)
            if (ticks.TryGetValue((row.Fill.PageId, row.Fill.TableId, row.Fill.Row, row.Fill.ColumnId, row.Fill.New), out var ticked)) row.IsTicked = ticked;
        Rows.ReplaceAll(rows);
        Notes = _extraNotes.Concat(plan.Notes).ToList();
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(HasRows));
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(TickedCount));
        OnPropertyChanged(nameof(ApplyText));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand] private void SelectAll() { foreach (var row in Rows) row.IsTicked = true; }
    [RelayCommand] private void SelectNone() { foreach (var row in Rows) row.IsTicked = false; }

    private bool CanApply() => TickedCount > 0;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        Result = Rows.Where(r => r.IsTicked).Select(r => r.Fill).ToList();
        LeftUnticked = Rows.Count - Result.Count;
        Dialog?.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        Dialog?.Close(this, new CloseDialogOptions { Success = false });
    }
}
