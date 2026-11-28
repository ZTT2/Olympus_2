using System;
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
public sealed partial class UnitDesignsViewModel : ViewModelBase
{
    private const string What = "the shielding designs";

    private readonly DialogManager _dialog;
    private readonly Action<string, string, bool> _notify;
    private readonly Func<Sites?> _site;
    private Units? _unit;

    /// <summary>The unit the designs were last loaded for.</summary>
    private int? _designsUnitId;

    /// <param name="site">The selected site, when this page may show it (the design report needs it); null otherwise.</param>
    public UnitDesignsViewModel(DialogManager dialog, bool readOnly, Action<string, string, bool> notify, Func<Sites?> site)
    {
        _dialog = dialog;
        _notify = notify;
        _site = site;
        IsReadOnly = readOnly;
        DesignSource = new FlatTreeDataGridSource<ShieldingDesign>(Designs)
            .WithReadOnlyText("Design", d => d.Name)
            .WithReadOnlyText("Revision", d => d.RevisionDisplay)
            .WithReadOnlyText("Type", d => d.DesignType)
            .WithReadOnlyText("Status", d => d.Status)
            .WithReadOnlyText("Updated", d => d.ModifiedDisplay);
        DesignSource.RowSelection!.SelectionChanged += (_, _) => SelectedDesign = DesignSource.RowSelection?.SelectedItem;
    }

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    public bool IsReadOnly { get; }

    /// <summary>True once the designs of the selected unit have been read since it was selected.</summary>
    public bool IsLoaded { get; private set; }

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

    /// <summary>
    /// Shows <paramref name="unit"/> (null for none) without reading its designs yet; they are read by
    /// <see cref="Load"/> or <see cref="EnsureLoaded"/>. Another unit's designs never stay on screen.
    /// </summary>
    public void SetUnit(Units? unit)
    {
        _unit = unit;
        UnitSelected = unit is not null;
        IsLoaded = false;
        var unitId = unit?.id;
        if (_designsUnitId != unitId)
        {
            _designsUnitId = unitId;   // the rows of another unit must never stay on screen
            Designs.Clear();
            DesignCount = 0;
            SelectedDesign = null;
            Loading.Forget(What);      // a failed load of the unit no longer selected is dropped
        }

        if (unitId is null) Loading.Forget(What);
    }

    /// <summary>Shows <paramref name="unit"/> and reads its designs now.</summary>
    public void Load(Units? unit)
    {
        SetUnit(unit);
        Read();
    }

    /// <summary>Reads the selected unit's designs unless they have been read since it was selected.</summary>
    public void EnsureLoaded()
    {
        if (!IsLoaded) Read();
    }

    private void Read()
    {
        if (_designsUnitId is not { } id) return;
        _ = Loading.Run(What, () => ShieldingManager.GetDesignsForUnit(id), designs =>
        {
            Designs.ReplaceAll(designs);
            DesignCount = Designs.Count;
            SelectedDesign = null;
            IsLoaded = true;
        });
    }

    /// <summary>Creates the selected shielding design's PDF report and shows it in the document viewer.</summary>
    [RelayCommand]
    private async Task ViewDesignReport()
    {
        if (SelectedDesign?.DesignID is not { } designId || _unit is not { } unit || _site() is not { } site)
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
            var viewer = new DocumentViewerViewModel(_dialog, $"{design.Name} ({design.RevisionDisplay})", file, ownsTemporaryFile: true);
            _dialog.CreateDialog(viewer).Dismissible().Show();
            _ = viewer.LoadAsync();
        }, failure: "Could not create the design report.");
    }
}
