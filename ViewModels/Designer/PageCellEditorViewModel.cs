using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;

/// <summary>
/// The editor of one page cell (a reading or calculated cell outside a table). It mirrors the members of a column editor;
/// the page editor keeps it in step with its <see cref="PageCell"/>.
/// </summary>
public partial class PageCellEditorViewModel : ObservableObject
{
    /// <summary>The id of the page cell.</summary>
    [ObservableProperty] private string _id = string.Empty;
    [ObservableProperty] private string _kind = PageColumn.Reading;
    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private string? _unit;
    [ObservableProperty] private int? _decimals;
    [ObservableProperty] private string? _formula;
    [ObservableProperty] private bool _isIdLocked;

    internal static PageCellEditorViewModel From(PageCell cell, bool idLocked) => new()
    {
        Id = cell.Id, Kind = cell.Kind, Label = cell.Label ?? cell.Id, Unit = cell.Unit, Decimals = cell.Decimals, Formula = cell.Formula, IsIdLocked = idLocked
    };
}
