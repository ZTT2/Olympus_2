using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// Builds the controls of one input page cell for its kind only (reading, choice, text or calculated). A cell's kind never
/// changes, so the other kinds' controls are never made: a page of hundreds of cells (the X-ray room ESE chart has about 500)
/// would otherwise build a text box, a drop-down, a second text box and five text blocks for every cell and hide most of them.
/// </summary>
public sealed class PageCellTemplateSelector : IDataTemplate
{
    [Content] public IDataTemplate? Reading { get; set; }
    public IDataTemplate? Choice { get; set; }
    public IDataTemplate? Text { get; set; }
    public IDataTemplate? Calculated { get; set; }

    public bool Match(object? data) => data is PageCellViewModel;

    /// <summary>A jagged row's missing cell (schema 6): an empty gap of the column's width; null draws nothing.</summary>
    public IDataTemplate? Absent { get; set; }

    public Control? Build(object? param) => param is PageCellViewModel cell
        ? cell.IsAbsent ? Absent?.Build(cell) ?? new Panel() : (cell.Kind switch
        {
            PageColumn.Choice => Choice,
            PageColumn.Text => Text,
            PageColumn.Calculated => Calculated,
            _ => Reading
        })?.Build(cell)
        : null;
}
