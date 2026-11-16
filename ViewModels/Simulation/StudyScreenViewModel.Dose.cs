using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The set-up's instant CTDIvol (step 6.5b): read from the one CTDI cache (<see cref="SimulationDoseTables"/>); a missing entry is asked
/// for as a Dose table job once per unit, kV and bowtie. An edit asks only once it settles (the set-up autosave's wait, review finding 8
/// of 6B), so typing a kV queues no job per keystroke, and the waiting jobs of grid voltages the settled set-up no longer needs are
/// dropped.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>A missing dose entry set to be asked for: the unit as the set-up leaves it, the kV, the bowtie and its grid entries' keys.</summary>
    private sealed record CtdiRequest(SimulatedUnitDefinition Unit, double Kv, string Bowtie, IReadOnlyList<string> Keys)
    {
        public string Key { get; } = string.Join("|", Keys);
    }

    /// <summary>How a missing entry is asked for (the dose tables' jobs; a test's seam).</summary>
    internal Func<SimulatedUnitDefinition, double, string, SimulationStore, Task<bool>> EnsureDose { get; set; } = SimulationDoseTables.EnsureAsync;

    /// <summary>How the waiting jobs of entries no longer needed are dropped (a test's seam).</summary>
    internal Action<IEnumerable<string>> DropDoseJobs { get; set; } = SimulationDoseTables.DropWaiting;

    /// <summary>The edit's missing entries, asked for when the edit settles (ticked with the set-up's autosave).</summary>
    private DraftAutosave<CtdiRequest>? _ctdiQueue;

    /// <summary>The cache entries the last missing CTDIvol asked for, and whether that request has ended.</summary>
    private CtdiRequest? _ctdiRequested;

    private bool _ctdiDone;

    /// <summary>
    /// The instant CTDIvol of <paramref name="settings"/>, or why there is none. A missing entry is asked for now when
    /// <paramref name="settled"/> (the set-up was loaded) or once the edit settles; until then the text says it is being calculated.
    /// </summary>
    private string CtdiFor(StudySettings settings, bool settled)
    {
        if (_unit is not { } baseUnit) return CtdiUnavailableText;
        try
        {
            var unit = SimulationRequestMapper.WithSetup(baseUnit, settings);
            var store = SimulationStore.Default;
            if (SimulationDoseTables.Cached(unit, settings.Kv, settings.Bowtie, settings.MAs, store) is { } ready)
            {
                _ctdiQueue?.Cancel();
                return SimulationDoseTables.Text(ready);
            }
            var request = new CtdiRequest(unit, settings.Kv, settings.Bowtie,
                SimulationDoseTables.GridKvs(unit, settings.Kv).Select(kv => SimulationDoseTables.EntryKey(unit, kv, settings.Bowtie)).ToList());
            if (_ctdiRequested?.Key == request.Key)
            {
                _ctdiQueue?.Cancel();
                return _ctdiDone ? CtdiUnavailableText : CtdiCalculatingText;
            }
            if (!settled || _ctdiQueue?.HasPending == true)
            {
                // an edit (or a refresh while an edit waits): asked for when the edit settles
                (_ctdiQueue ??= new DraftAutosave<CtdiRequest>(r =>
                {
                    if (!AskForCtdi(r, SimulationStore.Default)) RefreshEstimate();
                })).Changed(request);
                return CtdiCalculatingText;
            }
            return AskForCtdi(request, store) ? CtdiCalculatingText
                : SimulationDoseTables.Cached(unit, settings.Kv, settings.Bowtie, settings.MAs, store) is { } made ? SimulationDoseTables.Text(made) : CtdiUnavailableText;
        }
        catch (InvalidOperationException)
        {
            return CtdiUnavailableText;
        }
        catch (KeyNotFoundException)
        {
            return CtdiUnavailableText;
        }
        catch (ArgumentException)
        {
            return CtdiUnavailableText;
        }
    }

    /// <summary>
    /// Asks for <paramref name="request"/>'s missing entries (dropping the waiting jobs of the last request's entries it does not need);
    /// true while they are being made, and the estimate is made again when they are there.
    /// </summary>
    private bool AskForCtdi(CtdiRequest request, SimulationStore store)
    {
        if (_disposed) return false;
        if (_ctdiRequested is { } last) DropDoseJobs(last.Keys.Except(request.Keys, StringComparer.Ordinal).ToList());
        _ctdiRequested = request;
        _ctdiDone = false;
        var task = EnsureDose(request.Unit, request.Kv, request.Bowtie, store);
        if (task.IsCompleted)
        {
            _ctdiDone = true;
            return false;
        }
        _ = task.ContinueWith(_ => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || !ReferenceEquals(_ctdiRequested, request)) return;
            _ctdiDone = true;
            RefreshEstimate();
        }), TaskScheduler.Default);
        return true;
    }
}
