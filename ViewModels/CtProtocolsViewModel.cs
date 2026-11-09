using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One ACR protocol's card: its ACR values, the manufacturer's default parameters, and the CTDIvol check.</summary>
public partial class CtProtocolCard : ObservableObject
{
    private readonly ReferenceFieldEditor? _ctdi;
    private readonly ReferenceFieldEditor? _phantom;
    private readonly ReferenceModel? _model;

    public CtProtocolCard(AcrCtProtocol protocol, ReferenceModel? model, bool editable)
    {
        Protocol = protocol;
        _model = model;
        IsEditable = editable;
        var parameters = CtProtocols.ParametersFor(protocol).ToList();

        if (editable)
        {
            Fields = parameters.Select(p => new ReferenceFieldEditor(p, model?[CtProtocols.Key(protocol, p)])).ToList();
            _ctdi = Fields.First(f => f.Field.Key == "ctdivol");
            _phantom = Fields.FirstOrDefault(f => f.Field.Key == "phantom");
            foreach (var f in new[] { _ctdi, _phantom })
                if (f is not null) f.PropertyChanged += OnCheckedFieldChanged;
        }
        else
        {
            Rows = parameters.Select(p =>
            {
                var value = model?[CtProtocols.Key(protocol, p)];
                return string.IsNullOrWhiteSpace(value)
                    ? new DetailRow(p.DisplayLabel, "—", true)
                    : new DetailRow(p.DisplayLabel, value.Trim());
            }).ToList();
        }
    }

    public AcrCtProtocol Protocol { get; }
    public bool IsEditable { get; }
    public bool IsReadOnly => !IsEditable;

    public string Name => Protocol.Name;
    public string Patient => Protocol.Patient;

    /// <summary>Editable fields (editor) — empty when read-only.</summary>
    public IReadOnlyList<ReferenceFieldEditor> Fields { get; } = new List<ReferenceFieldEditor>();

    /// <summary>Recorded values (details panel) — empty when editable.</summary>
    public IReadOnlyList<DetailRow> Rows { get; } = new List<DetailRow>();

    private string? Ctdi => IsEditable ? _ctdi?.EffectiveValue : _model?[CtProtocols.Key(Protocol.Key, "ctdivol")];
    private string? Phantom => IsEditable ? _phantom?.EffectiveValue : _model?[CtProtocols.Key(Protocol.Key, "phantom")];

    public string PhantomText => Protocol.LimitsFor(Phantom).Phantom;
    public string ReferenceText => CtProtocols.FormatMgy(Protocol.LimitsFor(Phantom).Reference);
    public string PassFailText => CtProtocols.FormatMgy(Protocol.LimitsFor(Phantom).PassFail);

    public CtdiStatus Status => CtProtocols.Evaluate(Protocol, Ctdi, Phantom);
    public string StatusText => CtProtocols.Describe(Status);
    public bool IsBelowReference => Status == CtdiStatus.BelowReference;
    public bool IsAboveReference => Status == CtdiStatus.AboveReference;
    public bool ExceedsPassFail => Status == CtdiStatus.ExceedsPassFail;
    public bool IsNotEntered => Status == CtdiStatus.NotEntered;

    private void OnCheckedFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ReferenceFieldEditor.Value) or nameof(ReferenceFieldEditor.SelectedOption))) return;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsBelowReference));
        OnPropertyChanged(nameof(IsAboveReference));
        OnPropertyChanged(nameof(ExceedsPassFail));
        OnPropertyChanged(nameof(IsNotEntered));
        OnPropertyChanged(nameof(PhantomText));
        OnPropertyChanged(nameof(ReferenceText));
        OnPropertyChanged(nameof(PassFailText));
    }

    /// <summary>Writes the card's values into the model (editor only).</summary>
    internal void ApplyTo(ReferenceModel model)
    {
        foreach (var f in Fields) model[CtProtocols.Key(Protocol, f.Field)] = f.EffectiveValue;
    }

    internal IEnumerable<string> Validate() =>
        Fields.Select(f => ReferenceModelSchema.Validate(f.Field, f.EffectiveValue))
            .Where(e => e is not null)
            .Select(e => $"{Name}: {e}");
}

/// <summary>The "Default Manufacturer Protocols" tab of a CT reference model.</summary>
public sealed class CtProtocolsViewModel
{
    public CtProtocolsViewModel(ReferenceModel? model, bool editable)
    {
        IsEditable = editable;
        Protocols = CtProtocols.All.Select(p => new CtProtocolCard(p, model, editable)).ToList();
    }

    public bool IsEditable { get; }
    public IReadOnlyList<CtProtocolCard> Protocols { get; }
    public bool IsEmpty => Protocols.Count == 0;

    public string Intro =>
        "The manufacturer's default settings for the four ACR CT accreditation protocols. The ACR assesses " +
        "the displayed CTDIvol against a reference value and a pass/fail limit for each one.";

    public string Footnote =>
        "Reference and pass/fail CTDIvol values from the ACR CT Accreditation Program dosimetry requirements. " +
        "Above the reference value a protocol still passes, but the ACR strongly urges reviewing it with a medical physicist.";

    internal void ApplyTo(ReferenceModel model)
    {
        foreach (var p in Protocols) p.ApplyTo(model);
    }

    internal IEnumerable<string> Validate() => Protocols.SelectMany(p => p.Validate());
}
