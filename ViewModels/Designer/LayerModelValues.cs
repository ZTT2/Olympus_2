using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// Make and model values of studio cells (item 31, options 3 and 4): each override layer's value of a fixed or starting value, the model
/// chips that count the layers that change a cell, and the layer lens tint. A value is written as the layer's page patch of the cell
/// (<c>tables.t.cells.id.value</c>), so no Scope screen is needed. Values may be set on a make layer and on a make + model layer; the model
/// layer wins over the make layer.
/// </summary>
public sealed class LayerModelValues : IModelValues
{
    private readonly ScopeViewModel _layers;
    private readonly Func<IPageScope?> _scope;
    private readonly Func<string, SuitePage?> _basePage;
    private readonly Action<string, SuitePage> _writeBase;
    private readonly Action _written;

    /// <param name="layers">The draft's override layers.</param>
    /// <param name="scope">The scope on view (the base suite or a layer): a layer on view tints the cells it changes.</param>
    /// <param name="basePage">The base suite's page with an id.</param>
    /// <param name="writeBase">Writes a base page (to give a cell its settings and id before a layer names it).</param>
    /// <param name="written">Runs after a layer value is written (the card refreshes).</param>
    public LayerModelValues(ScopeViewModel layers, Func<IPageScope?> scope, Func<string, SuitePage?> basePage, Action<string, SuitePage> writeBase, Action written)
    {
        _layers = layers; _scope = scope; _basePage = basePage; _writeBase = writeBase; _written = written;
    }

    /// <summary>The make layer, then each of its model layers, make by make.</summary>
    private IEnumerable<OverrideLayer> Ordered() =>
        _layers.Layers.OrderBy(l => l.Make, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Model is null ? 0 : 1).ThenBy(l => l.Model, StringComparer.OrdinalIgnoreCase);

    private static string? ValueAt(SuitePage? page, string table, string column, int row) =>
        page?.Tables.FirstOrDefault(t => t.Id == table) is { } t ? PageGrid.ValueText(t, column, row) : null;

    /// <inheritdoc />
    public void Mark(PageStudioViewModel studio)
    {
        if (studio.Page is not { } page) return;
        var basePage = _basePage(page.Id);
        var resolved = Ordered().Select(l => _layers.PageIn(l, page.Id)).ToList();
        var below = _scope() is { IsLayer: true } scope ? scope.BasePage(page.Id) : null;
        var table = new List<ModelTableRow>();
        foreach (var cell in studio.AllCells().Where(c => !c.IsPageCell))
        {
            var baseValue = ValueAt(basePage, cell.TableId!, cell.ColumnId!, cell.Row);
            var values = resolved.Select(p => p is null ? null : ValueAt(p, cell.TableId!, cell.ColumnId!, cell.Row)).ToList();
            var count = values.Count(v => v != baseValue);
            cell.ModelChip = count == 0 || !studio.Panels.ModelChips ? string.Empty : count == 1 ? "1 model" : count.ToString(CultureInfo.CurrentCulture) + " models";
            cell.IsChangedInLayer = studio.Panels.LayerLens && below is not null && ValueAt(page, cell.TableId!, cell.ColumnId!, cell.Row) != ValueAt(below, cell.TableId!, cell.ColumnId!, cell.Row);
            // The make and model table lists the cells with a value: a fixed or starting value in the base suite or in a layer.
            if (baseValue is not null || values.Any(v => v is not null))
                table.Add(new ModelTableRow(cell, cell.Title + " · " + RowName(basePage, cell), baseValue ?? string.Empty,
                    values.Select(v => v == baseValue ? "—" : v ?? string.Empty).ToList()));
        }
        studio.SetModelTable(Ordered().Select(InputPagesCardViewModel.LayerName).ToList(), table);
    }

    private static string RowName(SuitePage? page, StudioCellViewModel cell) =>
        page?.Tables.FirstOrDefault(t => t.Id == cell.TableId) is { } t ? PageGrid.RowLabel(t, cell.Row) : cell.Row.ToString(CultureInfo.CurrentCulture);

    /// <inheritdoc />
    public IReadOnlyList<ModelValueRow> RowsFor(PageStudioViewModel studio, StudioCellViewModel cell)
    {
        if (studio.Page is not { } page || cell.IsPageCell) return Array.Empty<ModelValueRow>();
        var basePage = _basePage(page.Id);
        if (basePage is null) return Array.Empty<ModelValueRow>();
        var rows = new List<ModelValueRow>();
        foreach (var layer in Ordered())
        {
            var mine = _layers.PageIn(layer, page.Id);
            if (mine is null) continue;
            var makeLayer = layer.Model is null ? null : _layers.Layers.FirstOrDefault(l => l.Model is null && string.Equals(l.Make, layer.Make, StringComparison.OrdinalIgnoreCase));
            var belowPage = makeLayer is not null ? _layers.PageIn(makeLayer, page.Id) : basePage;
            var value = ValueAt(mine, cell.TableId!, cell.ColumnId!, cell.Row);
            var inherited = ValueAt(belowPage, cell.TableId!, cell.ColumnId!, cell.Row) ?? string.Empty;
            var target = layer;
            rows.Add(new ModelValueRow(InputPagesCardViewModel.LayerName(layer), value == inherited ? null : value,
                inherited.Length == 0 ? "Same as base" : inherited, text => Write(target, page.Id, cell, text, inherited)));
        }
        return rows;
    }

    private string? Write(OverrideLayer layer, string pageId, StudioCellViewModel cell, string? text, string inherited)
    {
        var basePage = _basePage(pageId);
        var baseTable = basePage?.Tables.FirstOrDefault(t => t.Id == cell.TableId);
        var column = baseTable?.Columns.FirstOrDefault(c => c.Id == cell.ColumnId);
        if (basePage is null || baseTable is null || column is null) return "The cell is not in the base suite.";
        if (column.Kind == PageColumn.Calculated) return "A calculated cell has no value.";
        JsonNode? node = null;
        if (text is not null && text != inherited)
        {
            if (column.Kind == PageColumn.Reading)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var n) && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
                    return "Type a number.";
                node = JsonValue.Create(n);
            }
            else if (column.Kind == PageColumn.Choice)
            {
                var pick = column.Items?.FirstOrDefault(i => string.Equals(i, text, StringComparison.OrdinalIgnoreCase));
                if (pick is null) return "Pick one of: " + string.Join(", ", column.Items ?? new()) + ".";
                node = JsonValue.Create(pick);
            }
            else node = JsonValue.Create(text);
        }
        try
        {
            // The base cell gets its settings (and so its id) first, so every layer names the same cell.
            if (PageGrid.Settings(baseTable, column.Id, cell.Row) is null)
            {
                var edited = TestPageCopier.Clone(basePage);
                PageGrid.EnsureSettings(edited, edited.Tables.First(t => t.Id == baseTable.Id), column.Id, cell.Row);
                _writeBase(pageId, edited);
            }
            var page = _layers.PageIn(layer, pageId);
            var table = page?.Tables.FirstOrDefault(t => t.Id == cell.TableId);
            if (page is null || table is null) return "The layer does not have this page.";
            var copy = TestPageCopier.Clone(page);
            var settings = PageGrid.EnsureSettings(copy, copy.Tables.First(t => t.Id == table.Id), column.Id, cell.Row);
            if (node is not null) settings.Value = node;
            else
            {
                // Empty: the layer takes the value below it again.
                var below = layer.Model is null ? basePage : _layers.Layers.FirstOrDefault(l => l.Model is null && string.Equals(l.Make, layer.Make, StringComparison.OrdinalIgnoreCase)) is { } make ? _layers.PageIn(make, pageId) ?? basePage : basePage;
                var belowTable = below.Tables.FirstOrDefault(t => t.Id == table.Id);
                settings.Value = belowTable is null ? null : PageGrid.Settings(belowTable, column.Id, cell.Row)?.Value?.DeepClone();
            }
            _layers.WritePageIn(layer, pageId, copy);
        }
        catch (UnauthorizedAccessException ex) { return ex.Message; }
        catch (InvalidOperationException ex) { return ex.Message; }
        _written();
        return null;
    }
}
