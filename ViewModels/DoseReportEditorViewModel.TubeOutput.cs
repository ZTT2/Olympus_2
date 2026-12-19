using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>A value offered for a worksheet field (DOS.12): the value with its source as a chip, Use Value or Type My Own.</summary>
public partial class DoseFieldViewModel
{
    /// <summary>The offered value ("0.062 mGy/mAs at 80 kVp"); null: nothing offered, or the user chose to type their own.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    private MeasuredUnitValue? _suggestion;

    public bool HasSuggestion => Suggestion is not null;

    /// <summary>The Use Value button's tip (the tube output's by default; the display factors set their own, B3.07).</summary>
    public string SuggestionTip { get; set; } = "Put this measured output in the box (and its kVp, when that box is empty)";

    /// <summary>The kVp field's value set with Use Value when it is still empty.</summary>
    internal Action<MeasuredUnitValue>? SuggestionUsed { get; set; }

    /// <summary>Use Value: puts the offered value in the box.</summary>
    [RelayCommand]
    private void UseSuggestion()
    {
        if (Suggestion is not { } offered) return;
        Value = offered.Value.ToString("0.#####", System.Globalization.CultureInfo.CurrentCulture);
        SuggestionUsed?.Invoke(offered);
        Suggestion = null;
    }

    /// <summary>Type My Own: hides the offer for this worksheet.</summary>
    [RelayCommand]
    private void DismissSuggestion()
    {
        Suggestion = null;
        SuggestionDismissed?.Invoke();
    }

    /// <summary>Told when the user chose Type My Own (the offer is not shown again while the dialog is open).</summary>
    internal Action? SuggestionDismissed { get; set; }
}

/// <summary>
/// DOS.12: the radiography worksheet offers the tube output of the ticked unit's last signed test that measured one (mGy/mAs, at its
/// kVp), with the test's date, beside the Tube output box. Nothing is filled until Use Value; an output already typed is not offered.
/// </summary>
public partial class DoseReportEditorViewModel
{
    private readonly Func<int, MeasuredUnitValue?>? _tubeOutputOf;
    private MeasuredUnitValue? _tubeOutput;
    private bool _tubeOutputDismissed;

    /// <summary>A unit's last measured tube output (the page gives <c>MeasuredUnitValues.LastTubeOutput</c>); no offer without it.</summary>
    public Func<int, MeasuredUnitValue?>? TubeOutputOf
    {
        get => _tubeOutputOf;
        init
        {
            _tubeOutputOf = value;
            LoadTubeOutput();
        }
    }

    /// <summary>Reads the output of the first ticked unit that has one (the unit ticks changed).</summary>
    private void LoadTubeOutput()
    {
        _tubeOutput = null;
        if (_tubeOutputOf is { } of)
            foreach (var id in UnitPicker.Selected.Select(c => c.Unit.id).OfType<int>())
            {
                MeasuredUnitValue? found = null;
                Attempt(() => found = of(id), "Couldn't read the unit's last tube output.");
                if (found is null) continue;
                _tubeOutput = found;
                break;
            }

        OfferTubeOutput();
    }

    /// <summary>Shows the offer on the Tube output box of a radiography worksheet while the box is empty.</summary>
    private void OfferTubeOutput()
    {
        if (Fields.FirstOrDefault(f => f.Field.Key == "output") is not { } output) return;
        output.SuggestionDismissed = () => _tubeOutputDismissed = true;
        output.SuggestionUsed = offered =>
        {
            if (offered.Kvp is { } kvp && Fields.FirstOrDefault(f => f.Field.Key == "kvp") is { } kvpField && string.IsNullOrWhiteSpace(kvpField.Value))
                kvpField.Value = kvp.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture);
        };
        output.Suggestion = ExamType == DoseReport.Radiography && !_tubeOutputDismissed && string.IsNullOrWhiteSpace(output.Value) ? _tubeOutput : null;
    }
}
