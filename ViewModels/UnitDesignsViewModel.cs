using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The selected unit's Shielding Designs tab (Client Report Viewer): the unit's shielding designs and the design
/// report. The page tells it which unit is selected and reads the designs only while the tab is shown.
/// </summary>
public sealed partial class UnitDesignsViewModel : UnitTabViewModel<List<ShieldingDesign>>
{
    private readonly Func<Sites?> _site;

    /// <param name="site">The selected site, when this page may show it (the design report needs it); null otherwise.</param>
    public UnitDesignsViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify, Func<Sites?> site)
        : base("the shielding designs", dialog, readOnly, notify)
    {
        _site = site;
        DesignSource = new FlatTreeDataGridSource<ShieldingDesign>(Designs)
            .WithReadOnlyText("Design", d => d.Name)
            .WithReadOnlyText("Revision", d => d.RevisionDisplay)
            .WithReadOnlyText("Type", d => d.DesignType)
            .WithReadOnlyText("Status", d => d.Status)
            .WithReadOnlyText("Updated", d => d.ModifiedDisplay);
        DesignSource.RowSelection!.SelectionChanged += (_, _) => SelectedDesign = DesignSource.RowSelection?.SelectedItem;
    }


    /// <summary>The selected unit's shielding designs.</summary>
    public BulkObservableCollection<ShieldingDesign> Designs { get; } = new();
    public FlatTreeDataGridSource<ShieldingDesign> DesignSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDesign), nameof(SelectedDesignSummary))]
    private ShieldingDesign? _selectedDesign;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoDesigns))] private int _designCount;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoDesigns))] private bool _unitSelected;

    public bool HasSelectedDesign => SelectedDesign is not null;
    public bool ShowNoDesigns => UnitSelected && DesignCount == 0;

    public string SelectedDesignSummary => SelectedDesign is not { } d
        ? string.Empty
        : string.Join(" · ", new[]
        {
            d.DesignType, d.Status, d.Designer is { Length: > 0 } who ? $"Designed by {who}" : null,
            d.PatientsPerWeek is { } n ? $"{n.ToString("0.#", CultureInfo.CurrentCulture)} patients/week" : null
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

    protected override void ShowUnitSelected(bool selected) => UnitSelected = selected;

    protected override void ClearRows()
    {
        Designs.Clear();
        DesignCount = 0;
        SelectedDesign = null;
    }

    protected override Func<List<ShieldingDesign>> ReadFor(int unitId) => () => ShieldingManager.GetDesignsForUnit(unitId);

    protected override void ShowRows(List<ShieldingDesign> designs)
    {
        Designs.ReplaceAll(designs);
        DesignCount = Designs.Count;
        SelectedDesign = null;
    }

    /// <summary>Creates the selected shielding design's PDF report and shows it in the document viewer.</summary>
    [RelayCommand]
    private async Task ViewDesignReport()
    {
        if (SelectedDesign?.DesignID is not { } designId || Unit is not { } unit || _site() is not { } site)
            return;

        await TryAsync("Shielding designs", async () =>
        {
            var design = ShieldingManager.GetDesign(designId)
                         ?? throw new InvalidOperationException(ShieldingManager.ShowsOnlyApproved(GlobalConfig.currentUser)
                             ? ShieldingManager.NotAvailableToClientMessage
                             : "The design no longer exists.");
            var data = ShieldingReportService.CreateData(site, unit, design);
            var file = TempReportFile.PathFor(ExportService.DefaultFileName(site, unit, "Shielding Design", design.Revision, ".pdf"));
            var pdf = await Task.Run(() => ShieldingReportService.GeneratePdf(data));
            await File.WriteAllBytesAsync(file, pdf);
            var viewer = new DocumentViewerViewModel(Dialog, $"{design.Name} ({design.RevisionDisplay})", file, ownsTemporaryFile: true);
            Dialog.CreateDialog(viewer).Dismissible().Show();
            _ = viewer.LoadAsync();
        }, failure: "Could not create the design report.");
    }
}
