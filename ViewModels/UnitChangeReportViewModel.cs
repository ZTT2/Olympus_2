using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A site with the units a client account may report on.</summary>
public sealed record ReportSite(int Id, string Name, IReadOnlyList<Units> Units);

/// <summary>
/// Report a Unit Change (Q29): a client account tells the practice that a unit was added, replaced or removed. The report changes nothing by
/// itself; the physicist accepts it and the unit register follows (<see cref="ClientRequests.AcceptUnitChange"/>).
/// </summary>
public sealed partial class UnitChangeReportViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<DateTime> _now;

    public UnitChangeReportViewModel(DialogManager dialog, IReadOnlyList<ReportSite> sites, int? siteId, Units? unit, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _now = now ?? (() => DateTime.Now);
        Sites = sites;
        Modality = null;
        ModalityNames = Olympus.Sync.Contracts.ModalityNames.All.Where(m => ClientAccess.InArea(GlobalConfig.currentUser, m)).ToList();
        _site = sites.FirstOrDefault(s => s.Id == siteId) ?? (sites.Count == 1 ? sites[0] : null);
        if (_site is not null && unit is not null && _site.Units.FirstOrDefault(u => u.id == unit.id) is { } known)
        {
            _kind = SiteReportWrites.UnitReplaced;
            OldUnit = known;
        }

        if (ModalityNames.Count == 1) Modality = ModalityNames[0];
        EventDate = _now().Date;
    }

    public IReadOnlyList<ReportSite> Sites { get; }
    public bool HasSeveralSites => Sites.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SiteUnits), nameof(CanChooseUnit), nameof(SiteName))]
    private ReportSite? _site;

    partial void OnSiteChanged(ReportSite? value)
    {
        OldUnit = null;
        if (!CanChooseUnit) Kind = SiteReportWrites.UnitAdded;
        ClearErrors();
    }

    public string SiteName => Site?.Name ?? string.Empty;

    // ---- what happened

    private string _kind = SiteReportWrites.UnitAdded;

    public string Kind
    {
        get => _kind;
        private set
        {
            if (!SetProperty(ref _kind, value)) return;
            foreach (var name in new[] { nameof(IsAdded), nameof(IsReplaced), nameof(IsRemoved), nameof(NeedsOldUnit), nameof(NeedsNewUnit), nameof(DateLabel) })
                OnPropertyChanged(name);
            ClearErrors();
        }
    }

    public bool IsAdded { get => Kind == SiteReportWrites.UnitAdded; set { if (value) Kind = SiteReportWrites.UnitAdded; } }
    public bool IsReplaced { get => Kind == SiteReportWrites.UnitReplaced; set { if (value) Kind = SiteReportWrites.UnitReplaced; } }
    public bool IsRemoved { get => Kind == SiteReportWrites.UnitRemoved; set { if (value) Kind = SiteReportWrites.UnitRemoved; } }

    public bool NeedsOldUnit => !IsAdded;
    public bool NeedsNewUnit => !IsRemoved;
    public string DateLabel => IsRemoved ? "Removed on" : "Installed on";

    /// <summary>The units in use at the site; a site without any can only report an added one.</summary>
    public IReadOnlyList<Units> SiteUnits => Site?.Units ?? [];
    public bool CanChooseUnit => SiteUnits.Count > 0;

    [ObservableProperty] private Units? _oldUnit;

    partial void OnOldUnitChanged(Units? value)
    {
        OldUnitError = null;
        if (value is null) return;
        // A replacement is nearly always of the same kind and in the same room.
        Modality ??= ModalityNames.FirstOrDefault(m => m == Modalities.Normalize(value.Modality));
        if (string.IsNullOrWhiteSpace(Room)) Room = value.Room;
    }

    // ---- the new unit

    public IReadOnlyList<string> ModalityNames { get; }

    [ObservableProperty] private string? _modality;
    [ObservableProperty] private string? _make;
    [ObservableProperty] private string? _model;
    [ObservableProperty] private string? _serialNumber;
    [ObservableProperty] private string? _room;
    [ObservableProperty] private DateTime? _eventDate;
    [ObservableProperty] private string? _note;

    [ObservableProperty] private string? _siteError;
    [ObservableProperty] private string? _oldUnitError;
    [ObservableProperty] private string? _modalityError;
    [ObservableProperty] private string? _makeError;
    [ObservableProperty] private string? _modelError;
    [ObservableProperty] private string? _dateError;
    [ObservableProperty] private string? _validationMessage;

    partial void OnModalityChanged(string? value) => ModalityError = null;
    partial void OnMakeChanged(string? value) => MakeError = null;
    partial void OnModelChanged(string? value) => ModelError = null;
    partial void OnEventDateChanged(DateTime? value) => DateError = null;

    private void ClearErrors() =>
        SiteError = OldUnitError = ModalityError = MakeError = ModelError = DateError = ValidationMessage = null;

    [RelayCommand]
    private void Send()
    {
        ClearErrors();
        if (Site is null) SiteError = "Choose the site.";
        if (NeedsOldUnit && OldUnit is null) OldUnitError = IsRemoved ? "Choose the unit that was removed." : "Choose the unit that was replaced.";
        if (NeedsNewUnit)
        {
            if (Modality is null) ModalityError = "Choose the modality.";
            if (string.IsNullOrWhiteSpace(Make)) MakeError = "Enter the make.";
            if (string.IsNullOrWhiteSpace(Model)) ModelError = "Enter the model.";
        }

        if (EventDate is null) DateError = "Enter the date.";
        ValidationMessage = SiteError ?? OldUnitError ?? ModalityError ?? MakeError ?? ModelError ?? DateError;
        if (ValidationMessage is not null) return;

        var unit = NeedsNewUnit ? new ReportedUnit(Modality!, Make!, Model!, SerialNumber, Room) : null;
        ValidationMessage = Attempt(() => ClientRequests.ReportUnitChange(Site!.Id, Kind, NeedsOldUnit ? OldUnit!.id : null, unit, EventDate!.Value, Note, _now()),
            "Could not send the report.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
