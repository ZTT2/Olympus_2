using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// The studio's optional panels (item 31, options 5, 11, 14): the page as the tester sees it, and Copy Table / Paste Table, which carry a
/// table from one page to another, also of another test or another suite draft open in this session.
/// </summary>
public sealed partial class PageStudioViewModel
{
    private StudioPanelsViewModel _panels = new(null, null);

    /// <summary>A table copied with Copy Table, for Paste Table on any page (this session only).</summary>
    internal static PageTable? CopiedTable { get; set; }

    /// <summary>Which optional panels show (the card's, remembered per account).</summary>
    public StudioPanelsViewModel Panels
    {
        get => _panels;
        set
        {
            if (ReferenceEquals(_panels, value)) return;
            _panels.Changed -= OnPanelsChanged;
            _panels = value;
            _panels.Changed += OnPanelsChanged;
            OnPanelsChanged();
        }
    }

    /// <summary>The suite draft (its tests and constants calculate the preview).</summary>
    public Func<SuiteDefinition?>? Definition { get; set; }

    /// <summary>The page as the tester sees it, with sample values; null when hidden.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPreview))] private InputPageViewModel? _preview;

    public bool HasPreview => Preview is not null;

    private void OnPanelsChanged()
    {
        if (ModelValues is { } values) values.Mark(this);
        OnPropertyChanged(nameof(HasModelTable));
        RefreshPreview();
    }

    /// <summary>Builds the tester preview from the page's sample values (only while it shows).</summary>
    public void RefreshPreview()
    {
        if (!Panels.TesterPreview || Page is not { } page) { Preview = null; return; }
        try
        {
            var view = new InputPageViewModel(page, PageDemoData.Fill(page), true);
            var slots = PageSlots.From(page, view.Entries());
            var definition = Definition?.Invoke();
            var tests = (definition?.Tests ?? new List<SuiteTest>()).ToList();
            PageEvaluator.Evaluate(slots, tests, definition?.Constants, everyItem: true);
            view.Show(slots);
            Preview = view;
        }
        catch (ArgumentException)
        {
            Preview = null;   // a half-typed id the entry keys cannot carry: the Problems strip says so
        }
    }

    /// <summary>Copy Table: keeps a copy of the table for Paste Table.</summary>
    [RelayCommand]
    private void CopyTable(StudioTableViewModel? table)
    {
        if (table is null || Page?.Tables.FirstOrDefault(t => t.Id == table.Id) is not { } source) return;
        CopiedTable = TestPageCopier.Clone(source);
        Notice = string.Empty;
        PasteTableCommand.NotifyCanExecuteChanged();
    }

    private bool CanPasteTable() => CopiedTable is not null && CanEditStructure;

    /// <summary>Paste Table: adds the copied table to this page, with a table id and cell IDs that are new on this page.</summary>
    [RelayCommand(CanExecute = nameof(CanPasteTable))]
    private void PasteTable()
    {
        if (CopiedTable is not { } copied || RefusedInLayer()) return;
        Edit(p =>
        {
            var table = TestPageCopier.Clone(copied);
            table.Id = PageGrid.UniqueId(p, table.Id);
            var cells = table.Cells;
            table.Cells = cells is null ? null : new List<PageTableCell>();
            p.Tables.Add(table);
            foreach (var cell in cells ?? new())
            {
                cell.Id = PageGrid.UniqueId(p, cell.Id);
                table.Cells!.Add(cell);
            }
        });
    }
}
