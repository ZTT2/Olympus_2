using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>Acquire a Series… (SRD-09): from a Draft's ⋯, one Draft per value of one parameter, grouped and queued one after another.</summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>Answers the Acquire a Series dialog without showing it (tests); null shows the dialog.</summary>
    public Func<AcquireSeriesViewModel, SeriesAnswer?>? AnswerSeriesDialog { get; set; }

    /// <summary>The ids of the studies the last series made (tests).</summary>
    public IReadOnlyList<int> LastSeries { get; private set; } = [];

    private bool CanAcquireSeries() => !IsMissing && HasSetup && State == SimulatedStudyState.Draft && _stored is not null;

    /// <summary>Acquire a Series… (⋯, a Draft only): the one-question dialog, then the Drafts and their acquisitions.</summary>
    [RelayCommand(CanExecute = nameof(CanAcquireSeries))]
    private void AcquireSeries()
    {
        if (!CanAcquireSeries() || _stored is not { } stored) return;
        FlushNotes();
        if (!FlushSetup()) return;
        if (Setup.Current() is not { } settings)
        {
            NotifyUser("Acquire a Series", "Correct the set-up values marked in red first.", success: false);
            return;
        }
        var (kvMin, kvMax) = KvLimits(stored, settings);
        var dialog = new AcquireSeriesViewModel(settings, kvMin, kvMax, _dialog);
        if (_dialog is null || AnswerSeriesDialog is not null)
        {
            if (AnswerSeriesDialog?.Invoke(dialog) is { } answer) QueueSeries(stored, settings, answer);
            return;
        }
        _dialog.CreateDialog(dialog).Dismissible().WithSuccessCallback(_ =>
        {
            if (dialog.Result is { } chosen) QueueSeries(stored, settings, chosen);
        }).Show();
    }

    /// <summary>The unit's kV range (the set-up's own limits); the study's kV alone when the unit can't be read.</summary>
    private static (double Min, double Max) KvLimits(SimulatedStudy stored, StudySettings settings)
    {
        try
        {
            var technique = SimulationRequestMapper.Request(stored, settings).Unit.Ct?.Technique;
            return technique is null ? (settings.Kv, settings.Kv) : (technique.KvMin, technique.KvMax);
        }
        catch (InvalidOperationException)
        {
            return (settings.Kv, settings.Kv);
        }
    }

    /// <summary>Makes the series' Drafts and queues their acquisitions in the order of the values (one heavy queue, one at a time).</summary>
    private void QueueSeries(SimulatedStudy stored, StudySettings settings, SeriesAnswer answer)
    {
        IReadOnlyList<int> ids = [];
        var made = Try("Acquire a Series", () =>
        {
            ids = SimulationManager.CreateSeries(stored.Id, settings, answer.Parameter, answer.Values);
            for (var i = 0; i < ids.Count; i++)
            {
                if (SimulationManager.Get(ids[i]) is not { } study) continue;
                var request = SimulationRequestMapper.Request(study, AcquisitionSeries.With(settings, answer.Parameter, answer.Values[i]));
                EnqueueAcquisition(study, request, SimulationNavigator.OpenAction(study.Uid));
            }
        }, string.Create(CultureInfo.CurrentCulture, $"{answer.Values.Count} studies of the series are queued; they run one after another."),
            "The series could not be made.");
        if (made) LastSeries = ids;
    }
}
