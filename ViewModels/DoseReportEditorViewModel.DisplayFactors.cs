using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

/// <summary>
/// B3.07: the fluoroscopy worksheet (Ka,r method) offers the ticked unit's stored KAP and Ka,r display factors beside their boxes, as DOS.12
/// offers the tube output: nothing changes until Use Value, which also fills the "Display factor from" box with where the factor came from.
/// The displayed Ka,r and KAP stay as typed; the working shows the correction.
/// </summary>
public partial class DoseReportEditorViewModel
{
    private readonly Func<int, string, DisplayFactor?>? _displayFactorOf;
    private readonly Dictionary<string, DisplayFactor> _displayFactors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _displayFactorDismissed = new(StringComparer.Ordinal);

    /// <summary>A unit's stored display factor for KAP or Ka,r (the page gives <c>DisplayFactors.For</c>); no offer without it.</summary>
    public Func<int, string, DisplayFactor?>? DisplayFactorOf
    {
        get => _displayFactorOf;
        init
        {
            _displayFactorOf = value;
            LoadDisplayFactors();
        }
    }

    /// <summary>Reads the factors of the first ticked unit that has one, per quantity (the unit ticks changed).</summary>
    private void LoadDisplayFactors()
    {
        _displayFactors.Clear();
        if (_displayFactorOf is { } of)
            foreach (var quantity in DisplayFactors.Quantities)
                foreach (var id in UnitPicker.Selected.Select(c => c.Unit.id).OfType<int>())
                {
                    DisplayFactor? found = null;
                    Attempt(() => found = of(id, quantity), "Couldn't read the unit's display factors.");
                    if (found is null) continue;
                    _displayFactors[quantity] = found;
                    break;
                }

        OfferDisplayFactors();
    }

    /// <summary>Shows each offer on its empty factor box of a fluoroscopy worksheet.</summary>
    private void OfferDisplayFactors()
    {
        Offer(DoseWorksheet.KarFactorKey, DisplayFactors.Kar);
        Offer(DoseWorksheet.KapFactorKey, DisplayFactors.Kap);
    }

    private void Offer(string key, string quantity)
    {
        if (Fields.FirstOrDefault(f => f.Field.Key == key) is not { } field) return;
        field.SuggestionTip = $"Put the unit's {quantity} display factor in the box, and where it came from in \"Display factor from\"";
        field.SuggestionDismissed = () => _displayFactorDismissed.Add(quantity);
        field.SuggestionUsed = _ =>
        {
            if (_displayFactors.TryGetValue(quantity, out var factor) && Fields.FirstOrDefault(f => f.Field.Key == DoseWorksheet.FactorSourceKey) is { } source
                && string.IsNullOrWhiteSpace(source.Value))
                source.Value = factor.SourceText;
        };
        field.Suggestion = ExamType == DoseReport.Fluoroscopy && !_displayFactorDismissed.Contains(quantity) && string.IsNullOrWhiteSpace(field.Value)
                           && _displayFactors.TryGetValue(quantity, out var offered)
            ? offered.ToOffer()
            : null;
    }
}
