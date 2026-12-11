using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// The testing dialog's Test Equipment tab: the instruments to choose from (active ones, plus any the session recorded
/// as they were then) and which were used. It holds no reference to the dialog: the dialog says whether it can edit.
/// </summary>
public sealed partial class SessionEquipmentViewModel : ViewModelBase
{
    private readonly Func<bool> _canEdit;

    /// <param name="canEdit">Whether the dialog can be edited now (asked each time, so signing or amending is picked up).</param>
    public SessionEquipmentViewModel(Func<bool> canEdit) => _canEdit = canEdit;

    /// <summary>Active instruments to choose from, plus any this session recorded (as they were then).</summary>
    public ObservableCollection<InstrumentChoiceViewModel> Instruments { get; } = new();

    public bool HasInstruments => Instruments.Count > 0;

    public string InstrumentsSummary => Instruments.Count(i => i.IsSelected) switch
    {
        0 => "No test equipment recorded for this test",
        1 => "1 instrument used",
        var n => $"{n} instruments used"
    };

    internal bool CanEdit => _canEdit();

    /// <summary>
    /// Fills the list for a session (null for a new one). Viewing only (<paramref name="readOnly"/>) lists only what was used.
    /// A completed test keeps the calibration it was tested with; a draft picks up a recalibration made since.
    /// </summary>
    /// <param name="modality">The unit's modality: Use Kit offers the kits for it (and those for any modality).</param>
    public void Load(TestSession? existing, bool readOnly, DateTime testDate, string? modality = null)
    {
        var used = existing?.Instruments ?? new List<SessionInstrument>();
        var active = new List<TestInstrument>();
        // A failed read leaves the list empty (logged); the session's own instruments are still shown below.
        Attempt(() => active = InstrumentManager.GetInstruments(), "Could not load the test equipment.");
        if (!readOnly) LoadKits(modality, testDate);

        var keepRecorded = existing?.IsComplete == true;
        foreach (var instrument in active)
        {
            var record = used.FirstOrDefault(u => u.InstrumentId == instrument.Id);
            if (readOnly && record is null) continue;
            Instruments.Add(new InstrumentChoiceViewModel(this, instrument, record, testDate, keepRecorded));
        }

        // Instruments used then but since retired or deleted: shown as recorded.
        foreach (var record in used.Where(u => active.All(a => a.Id != u.InstrumentId)))
            Instruments.Add(new InstrumentChoiceViewModel(this, null, record, testDate, keepRecorded: true));
        OnPropertyChanged(nameof(HasInstruments));
        OnPropertyChanged(nameof(InstrumentsSummary));
    }

    /// <summary>Re-checks every calibration against a new test date.</summary>
    public void Evaluate(DateTime testDate)
    {
        _testDate = testDate.Date;
        foreach (var instrument in Instruments) instrument.Evaluate(testDate);
    }

    /// <summary>Ticks the instruments the given ids name, unless already ticked or expired (Copy previous readings).</summary>
    public void SelectUsed(IReadOnlySet<int> instrumentIds)
    {
        foreach (var instrument in Instruments.Where(i => !i.IsSelected && !i.IsExpired && instrumentIds.Contains(i.InstrumentId)))
            instrument.IsSelected = true;
    }

    /// <summary>The ticked instruments as the session stores them.</summary>
    public List<SessionInstrument> Selected() => Instruments.Where(i => i.IsSelected).Select(i => i.ToSessionInstrument()).ToList();

    internal void InstrumentsChanged()
    {
        OnPropertyChanged(nameof(InstrumentsSummary));
        OnPropertyChanged(nameof(PairingWarning));
        OnPropertyChanged(nameof(HasPairingWarning));
    }

    /// <summary>
    /// A chamber and electrometer calibrated together used apart (TEQ.08): "Farmer FC65 is calibrated with Dose 1 (S/N 12), but this
    /// test uses it without it." Null when the ticked instruments keep their pairings.
    /// </summary>
    public string? PairingWarning
    {
        get
        {
            var ticked = Instruments.Where(i => i.IsSelected && i.Instrument is not null).Select(i => i.Instrument!).ToList();
            var all = Instruments.Where(i => i.Instrument is not null).Select(i => i.Instrument!).ToList();
            var problems = InstrumentPairing.Problems(ticked, all);
            return problems.Count == 0 ? null : string.Join(" ", problems);
        }
    }

    public bool HasPairingWarning => PairingWarning is not null;
}
