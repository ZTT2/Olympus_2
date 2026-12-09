using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// QR labels of test instruments (glossary: QR label), and showing the instrument a scanned label names.
public partial class TestEquipmentViewModel
{
    /// <summary>The instrument to select once the list is loaded (a scanned label, <see cref="Reveal"/>).</summary>
    private int? _revealId;

    /// <summary>Selects the instrument a scanned QR label names: the filter is cleared, and a retired one shows Show retired.</summary>
    public void Reveal(int instrumentId)
    {
        _revealId = instrumentId;
        FilterText = string.Empty;
        Refresh();
    }

    /// <summary>The instruments the list shows now (the filter and Show retired apply), in list order.</summary>
    public IReadOnlyList<TestInstrument> ListedInstruments => GroupedRows.Items(Groups).ToList();

    /// <summary>QR Labels › Selected instrument: a label sheet (PDF) with the selected instrument's label.</summary>
    [RelayCommand]
    private Task SaveInstrumentLabel(Control? anchor) =>
        Selected is { } instrument ? SaveLabels(anchor, new[] { instrument }, instrument.Name) : Task.CompletedTask;

    /// <summary>QR Labels › Every listed instrument: one label each for the instruments the list shows.</summary>
    [RelayCommand]
    private Task SaveListedInstrumentLabels(Control? anchor)
    {
        var listed = ListedInstruments;
        return listed.Count == 0 ? Task.CompletedTask : SaveLabels(anchor, listed, "Test equipment");
    }

    private Task SaveLabels(Control? anchor, IReadOnlyList<TestInstrument> instruments, string name) =>
        TryAsync("QR Labels", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save QR labels", LabelSheetService.FileName(name), ExportService.PdfFile,
                () => Task.Run(() => LabelSheetService.GeneratePdf(RecordLinks.InstrumentLabels(instruments))));
            if (saved is not null) NotifyUser("QR Labels", $"{instruments.Count.Plural("label")} saved: {saved}");
        }, failure: "Could not make the QR labels.");
}
