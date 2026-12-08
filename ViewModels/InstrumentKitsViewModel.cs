using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One row of the kits list: the kit's name, modality and instrument count.</summary>
public sealed record InstrumentKitRow(InstrumentKit Kit)
{
    public string Name => Kit.Name;

    /// <summary>"CT · 3 instruments".</summary>
    public string Detail => $"{Kit.Modality ?? InstrumentKitsViewModel.AnyModality} · {Kit.InstrumentIds.Count.Plural("instrument")}";
}

/// <summary>An instrument in the kit editor's checklist (ticked when it is in the kit).</summary>
public sealed partial class KitInstrumentChoice(TestInstrument instrument, bool isSelected) : ObservableObject
{
    public TestInstrument Instrument { get; } = instrument;
    public int InstrumentId => Instrument.Id ?? 0;
    public string Name => Instrument.Name;

    /// <summary>"Ion chamber · S/N 1234 · retired".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        TestEquipmentViewModel.TypeText(Instrument), string.IsNullOrWhiteSpace(Instrument.SerialNumber) ? null : $"S/N {Instrument.SerialNumber}",
        Instrument.IsRetired ? "retired" : null
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    [ObservableProperty] private bool _isSelected = isSelected;
}

/// <summary>
/// The Kits dialog (Test Equipment page, physicists and administrators): the equipment kits listed, and one kit edited beside the
/// list (name, modality, notes and its instruments). Add starts a new kit, Save stores it, Delete removes it (the instruments stay).
/// </summary>
public sealed partial class InstrumentKitsViewModel : ViewModelBase
{
    public const string AnyModality = "Any modality";

    private readonly DialogManager? _dialog;
    private List<InstrumentKit> _kits = new();
    private List<TestInstrument> _instruments = new();
    private int? _editingId;

    public InstrumentKitsViewModel(DialogManager? dialog)
    {
        _dialog = dialog;
        _ = Reload();
    }

    public BulkObservableCollection<InstrumentKitRow> Rows { get; } = new();

    /// <summary>The instruments to tick: those in use, plus retired ones already in the edited kit.</summary>
    public BulkObservableCollection<KitInstrumentChoice> Choices { get; } = new();

    public IReadOnlyList<string> ModalityOptions { get; } = new[] { AnyModality }.Concat(Modalities.All).ToArray();

    [ObservableProperty] private InstrumentKitRow? _selected;
    [ObservableProperty] private string? _editName;
    [ObservableProperty] private string _editModality = AnyModality;
    [ObservableProperty] private string? _editNotes;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    public bool HasNoKits => Rows.Count == 0;
    public bool IsNew => _editingId is null;
    public bool CanDelete => !IsNew;
    public string EditorTitle => IsNew ? "NEW KIT" : "EDIT KIT";

    partial void OnSelectedChanged(InstrumentKitRow? value)
    {
        if (value is not null) Load(value.Kit);
    }

    /// <summary>Reads the kits and the instruments, and keeps the edited kit selected.</summary>
    public Task Reload() => Loading.Run("the equipment kits", () => (Kits: InstrumentKits.GetAll(), Instruments: InstrumentManager.GetInstruments(includeRetired: true)),
        data =>
        {
            _kits = data.Kits;
            _instruments = data.Instruments;
            var keep = _editingId;
            Rows.ReplaceAll(_kits.Select(k => new InstrumentKitRow(k)));
            OnPropertyChanged(nameof(HasNoKits));
            var row = keep is null ? null : Rows.FirstOrDefault(r => r.Kit.Id == keep);
            if (row is not null) Selected = row;
            else StartNew();
        });

    private void Load(InstrumentKit kit)
    {
        _editingId = kit.Id;
        EditName = kit.Name;
        EditModality = kit.Modality ?? AnyModality;
        EditNotes = kit.Notes;
        FillChoices(kit.InstrumentIds);
        ValidationMessage = null;
        EditorChanged();
    }

    private void StartNew()
    {
        _editingId = null;
        EditName = null;
        EditModality = AnyModality;
        EditNotes = null;
        FillChoices(Array.Empty<int>());
        ValidationMessage = null;
        EditorChanged();
    }

    private void FillChoices(IReadOnlyCollection<int> inKit) =>
        Choices.ReplaceAll(_instruments.Where(i => i.Id is { } id && (!i.IsRetired || inKit.Contains(id)))
            .Select(i => new KitInstrumentChoice(i, inKit.Contains(i.Id!.Value))));

    private void EditorChanged()
    {
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(EditorTitle));
    }

    /// <summary>Add: clears the selection and starts a new kit.</summary>
    [RelayCommand]
    private void Add()
    {
        Selected = null;
        StartNew();
    }

    /// <summary>Saves the edited kit (a new one is added) and selects it.</summary>
    [RelayCommand]
    private async Task Save()
    {
        ValidationMessage = null;
        var existing = _editingId is { } id ? _kits.FirstOrDefault(k => k.Id == id) : null;
        var kit = new InstrumentKit
        {
            Id = existing?.Id, Name = EditName?.Trim() ?? string.Empty, Modality = EditModality == AnyModality ? null : EditModality,
            Notes = EditNotes, InstrumentIds = Choices.Where(c => c.IsSelected).Select(c => c.InstrumentId).ToList(),
            CreatedDate = existing?.CreatedDate
        };
        ValidationMessage = InstrumentKits.Problem(kit) ?? Attempt(() => InstrumentKits.Save(kit), "The kit could not be saved.");
        if (ValidationMessage is not null) return;
        _editingId = kit.Id;
        EditorChanged();
        await Reload();
    }

    /// <summary>Deletes the edited kit (its instruments stay in the equipment list).</summary>
    [RelayCommand]
    private async Task Delete()
    {
        if (_editingId is not { } id) return;
        ValidationMessage = Attempt(() => InstrumentKits.Delete(id), "The kit could not be deleted.");
        if (ValidationMessage is not null) return;
        _editingId = null;
        Selected = null;
        await Reload();
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this);
}
