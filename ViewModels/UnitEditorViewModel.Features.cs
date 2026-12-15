using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>The unit editor's "What it has" ticks (Q11, <see cref="UnitFeaturesViewModel"/>): they follow the modality, make and model chosen.</summary>
public partial class UnitEditorViewModel
{
    private string? _storedFeatures;
    private (string? Modality, string? Make, string? Model, int? Reference)? _featuresFor;
    private bool _filling;

    public UnitFeaturesViewModel Features { get; } = new();

    /// <summary>Lists the ticks again when the modality, make or model changed; ticks already changed here are kept.</summary>
    private void RefreshFeatures()
    {
        if (_filling) return;
        var reference = FindReference(Modality, Make, Model)?.Id ?? (IsUnlinkedLegacy ? _existing?.ReferenceModelID : null);
        var now = (Modality, Make, Model, reference);
        if (_featuresFor == now) return;
        if (_featuresFor is not null) _storedFeatures = Features.ToStored();
        _featuresFor = now;
        Features.Load(new Units { Modality = Modality, Make = Make, Model = Model, ReferenceModelID = reference, Features = _storedFeatures });
    }

    /// <summary>Takes the ticks of a unit that fills the editor (an edited unit, a copy, or the unit read again).</summary>
    private void FillFeatures(Units unit)
    {
        _filling = false;
        _storedFeatures = unit.Features;
        _featuresFor = null;
        RefreshFeatures();
    }
}
