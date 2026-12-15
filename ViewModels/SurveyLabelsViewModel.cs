using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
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

/// <summary>One unit of Survey Labels: its tick, what its label says, or why it has none.</summary>
public sealed partial class SurveyLabelRow : ObservableObject
{
    public SurveyLabelRow(SurveyLabelUnit item, bool ticked)
    {
        Item = item;
        _isTicked = ticked && item.Label is not null;
    }

    public SurveyLabelUnit Item { get; }

    public bool HasLabel => Item.Label is not null;

    public string Name => ExportService.UnitLabel(Item.Unit) + (string.IsNullOrWhiteSpace(Item.Unit.Room) ? "" : $" · Room {Item.Unit.Room}");

    /// <summary>"Tested 2026-12-08 · Pass · Next due December 2027", or why there is no label.</summary>
    public string Detail => Item.Label is { } label
        ? string.Join(" · ", new[] { label.TestedText, label.NextText }.Where(x => x is not null))
        : Item.Remark ?? SurveyLabels.NoSignedTest;

    public string? Remark => HasLabel ? Item.Remark : null;

    public bool HasRemark => Remark is not null;

    [ObservableProperty] private bool _isTicked;
}

/// <summary>
/// Survey Labels… (Q26): the sticker of the last signed test for a unit, a site's units or a whole visit, on a sheet of labels or a
/// label printer. The PDF has the exact size of the labels and opens to print.
/// </summary>
public sealed partial class SurveyLabelsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly string _name;
    private readonly int? _account = GlobalConfig.currentUser?.UserId;
    private readonly LabelStockStore _store;

    /// <param name="visitDay">The visit's day: only the units whose signed test is of that day start ticked.</param>
    public SurveyLabelsViewModel(DialogManager dialog, string name, IReadOnlyList<SurveyLabelUnit> units, DateTime? visitDay = null, LabelStockStore? store = null)
    {
        _dialog = dialog;
        _name = name;
        _store = store ?? LabelStockStore.Default;
        IsVisit = visitDay is not null;
        Rows = units.Select(u => new SurveyLabelRow(u, visitDay is not { } day || u.Label?.Tested == day.Date)).ToList();
        foreach (var row in Rows) row.PropertyChanged += OnRowChanged;
        _stock = LabelStock.Find(_account is { } id ? _store.Load(id).Stock : null);
    }

    public bool IsVisit { get; }

    public string Subtitle => IsVisit
        ? $"{_name}: the units with a signed test of this visit are ticked."
        : $"{_name}: the date and result come from the last signed test.";

    public IReadOnlyList<SurveyLabelRow> Rows { get; }

    public static IReadOnlyList<LabelStock> Stocks => LabelStock.All;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSheet), nameof(StockText))]
    private LabelStock _stock;

    public bool IsSheet => !Stock.IsRoll;

    public string StockText => Stock.SizeText + ". Print at actual size (100 %), not fitted to the page.";

    /// <summary>The first free label of a sheet that is used in part; 1 is the top left one.</summary>
    [ObservableProperty] private decimal? _first = 1;

    partial void OnStockChanged(LabelStock value) => First = 1;

    private List<SurveyLabel> Ticked => Rows.Where(r => r.IsTicked).Select(r => r.Item.Label!).ToList();

    public string PrintText => Ticked.Count is var n && n > 0 ? $"Print {n.Plural("Label")}" + (IsVisit ? " for This Visit" : "") : "Print Labels";

    [ObservableProperty] private string? _validationMessage;

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(PrintText));

    /// <summary>Test seam: saves the PDF (the save dialog) and returns its path, or null when cancelled.</summary>
    internal Func<Control?, string, Func<Task<byte[]>>, Task<string?>> Save { get; set; } =
        (anchor, name, make) => ExportService.SaveAsync(anchor, "Save survey labels", name, ExportService.PdfFile, make);

    /// <summary>Test seam: opens the saved PDF to print.</summary>
    internal Func<Control?, string, Task> OpenPdf { get; set; } = (anchor, path) => LauncherService.OpenFileAsync(anchor, path);

    [RelayCommand]
    private async Task Print(Control? anchor)
    {
        var labels = Ticked;
        ValidationMessage = labels.Count == 0 ? "Tick at least one unit with a signed test." : null;
        if (labels.Count == 0) return;
        var (stock, first) = (Stock, (int)(First ?? 1));
        string? saved = null;
        try
        {
            saved = await Save(anchor, LabelSheetService.SurveyFileName(_name), () => Task.Run(() => LabelSheetService.GenerateSurveyPdf(labels, stock, first)));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException or QuestPDF.Drawing.Exceptions.DocumentLayoutException)
        {
            LogService.Error("Could not make the survey labels", e);
            ValidationMessage = "Could not make the survey labels.";
        }

        if (saved is null) return;
        if (_account is { } id) _store.Save(id, new LabelStockState { Stock = stock.Key });
        await OpenPdf(anchor, saved);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Reads the units' signed tests and opens the dialog.</summary>
    public static SurveyLabelsViewModel Open(DialogManager dialog, string name, IReadOnlyList<Units> units, DateTime? visitDay = null)
    {
        UnitTabDialogs.Ensure<Views.SurveyLabelsView, SurveyLabelsViewModel>(dialog);
        var vm = new SurveyLabelsViewModel(dialog, name, SurveyLabels.Read(units), visitDay);
        dialog.CreateDialog(vm).Dismissible().Show();
        return vm;
    }
}
