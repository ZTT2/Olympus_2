using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Services.OfflinePack;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A unit in the field pack dialog, with its tick.</summary>
public sealed partial class FieldPackUnitChoice(Units unit, bool isChecked, Action changed) : ObservableObject
{
    public Units Unit { get; } = unit;
    public string Label { get; } = FieldPack.UnitLabel(unit);
    [ObservableProperty] private bool _isChecked = isChecked;

    partial void OnIsCheckedChanged(bool value) => changed();
}

/// <summary>A choice of the Also include menu: a document collection, or none.</summary>
public sealed record FieldPackCollectionChoice(string Name, DocumentCollection? Collection)
{
    public override string ToString() => Name;
}

/// <summary>A reference model of the pack as the dialog lists it: name, the units using it, its documents.</summary>
public sealed record FieldPackModelRow(string Name, string Units, string Documents);

/// <summary>
/// Field Pack (RES.17; glossary: field pack): choose a site and its units for a visit; their reference models and documents (and a
/// collection, if chosen) are listed, Download Missing Files fetches the documents that are not on this computer yet, and Copy to
/// Folder writes a folder a tablet can open without a network (see <see cref="FieldPack.Export"/>). Staff only.
/// </summary>
public sealed partial class FieldPackViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<ReferenceModel> _models;
    private readonly IReadOnlyList<ResourceItem> _documents;
    private bool _loadingUnits;

    public FieldPackViewModel(DialogManager dialog, IReadOnlyList<Sites> sites, IReadOnlyList<ReferenceModel> models,
        IReadOnlyList<ResourceItem> documents, IReadOnlyList<DocumentCollection> collections)
    {
        _dialog = dialog;
        _models = models;
        _documents = documents;
        Sites = sites.Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        CollectionChoices = new[] { new FieldPackCollectionChoice("No collection", null) }
            .Concat(collections.Select(c => new FieldPackCollectionChoice(c.Display, c))).ToList();
        _selectedCollection = CollectionChoices[0];
        SelectedSite = Sites.FirstOrDefault();
    }

    /// <summary>Reads the sites the account sees, the reference models, the documents and the collections.</summary>
    public static FieldPackViewModel Load(DialogManager dialog)
    {
        var visible = ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is { } id && (visible is null || visible.Contains(id))).ToList();
        return new FieldPackViewModel(dialog, sites, ReferenceDataManager.GetReferenceModels(), ReferenceDataManager.GetResources(),
            DocumentCollections.All());
    }

    public string DialogTitle => "Field Pack";

    public string Subtitle => "The reference models and documents of the units you visit, ready to read without a network: on this computer, or copied to a folder for a tablet.";

    public IReadOnlyList<Sites> Sites { get; }

    public IReadOnlyList<FieldPackCollectionChoice> CollectionChoices { get; }

    [ObservableProperty] private Sites? _selectedSite;

    [ObservableProperty] private FieldPackCollectionChoice _selectedCollection;

    [ObservableProperty] private IReadOnlyList<FieldPackUnitChoice> _units = Array.Empty<FieldPackUnitChoice>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(MissingText), nameof(HasMissing), nameof(UnlinkedText), nameof(HasUnlinked))]
    [NotifyCanExecuteChangedFor(nameof(CopyToFolderCommand))]
    private FieldPackPlan _plan = new(Array.Empty<FieldPackModel>(), Array.Empty<ResourceItem>(), Array.Empty<string>());

    [ObservableProperty] private IReadOnlyList<FieldPackModelRow> _modelRows = Array.Empty<FieldPackModelRow>();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadMissingCommand), nameof(CopyToFolderCommand))]
    private bool _isBusy;

    [ObservableProperty] private string? _message;

    public string Summary => Plan.Summary;

    private int MissingCount => Plan.Files.Count(d => d.FileMissing);

    public bool HasMissing => MissingCount > 0;

    public string MissingText => MissingCount switch
    {
        0 => "Every document file is on this computer.",
        var n => $"{n.Plural("document file")} not on this computer yet."
    };

    public bool HasUnlinked => Plan.UnlinkedUnits.Count > 0;

    public string UnlinkedText => $"No reference model: {string.Join("; ", Plan.UnlinkedUnits)}";

    partial void OnSelectedSiteChanged(Sites? value)
    {
        _loadingUnits = true;
        Units = value?.SiteID is { } id
            ? EquipmentManager.GetUnitsOfSite(id).Where(u => !u.IsRetired)
                .OrderBy(u => u.Modality, StringComparer.CurrentCultureIgnoreCase).ThenBy(FieldPack.UnitLabel, StringComparer.CurrentCultureIgnoreCase)
                .Select(u => new FieldPackUnitChoice(u, u.IsInService, RebuildPlan)).ToList()
            : Array.Empty<FieldPackUnitChoice>();
        _loadingUnits = false;
        RebuildPlan();
    }

    partial void OnSelectedCollectionChanged(FieldPackCollectionChoice value) => RebuildPlan();

    private void RebuildPlan()
    {
        if (_loadingUnits) return;
        var extra = SelectedCollection?.Collection is { } collection ? DocumentCollections.Resolve(collection, _documents) : null;
        Plan = FieldPack.Plan(Units.Where(u => u.IsChecked).Select(u => u.Unit), _models, _documents, extra);
        ModelRows = Plan.Models.Select(m => new FieldPackModelRow(m.Model.DisplayName, string.Join("; ", m.Units),
            m.Documents.Count == 0 ? "No documents name this model" : m.Documents.Count.Plural("document"))).ToList();
    }

    private bool CanDownload => !IsBusy;

    /// <summary>Fetches the pack's document files that are not on this computer yet.</summary>
    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadMissing()
    {
        IsBusy = true;
        Message = null;
        try
        {
            var problem = await OfflineFiles.FetchMissingAsync(default);
            RebuildPlan();
            Message = problem ?? (HasMissing ? MissingText : "Every document file is on this computer.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanCopy => !IsBusy && (Plan.Models.Count > 0 || Plan.Documents.Count > 0);

    /// <summary>Asks for a folder and writes the pack into a new folder inside it.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyToFolder(Control? anchor)
    {
        if (((anchor is null ? null : TopLevel.GetTopLevel(anchor)) ?? ImageSeriesPicker.MainTopLevel()) is not { } top) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder for the field pack" });
        if (folders.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is not { } parent) return;
        IsBusy = true;
        Message = null;
        try
        {
            var plan = Plan;
            var title = SelectedSite?.Name ?? "Site";
            FieldPackExport? export = null;
            Message = await AttemptAsync(async () =>
                export = await Task.Run(() => FieldPack.Export(plan, parent, title, DateTime.Today, d => d.ResolvedFile)),
                "Could not copy the field pack.");
            if (export is not null)
                Message = $"Copied {export.Models.Plural("reference model")} and {export.Documents.Plural("document")} to {export.Folder}."
                          + (export.Problems.Count == 0 ? "" : " " + string.Join(" ", export.Problems));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
