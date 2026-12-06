using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// One row of a CT protocol's scan list in the editor (the CT console cards decision): a scan (topogram, spiral, sequence,
/// bolus tracking...) or a Contrast or Pause row between scans, on the console's cards in its words (Siemens Routine, Scan,
/// Trigger, Recon), with its own CTDIvol check and its recon jobs. Values another make's console has are kept as they are
/// when it is saved.
/// </summary>
public sealed partial class CtScanEditor : ConsoleForm
{
    private readonly ConsoleLayout _reconLayout;
    private readonly Action _changed;

    /// <param name="scan">The scan to edit; null for a new one.</param>
    /// <param name="layout">The console whose cards to show.</param>
    /// <param name="reconLayout">The console's recon job values.</param>
    /// <param name="changed">Called when a value changes (the dose check and the scan list follow).</param>
    public CtScanEditor(CtScan? scan, ConsoleLayout layout, ConsoleLayout reconLayout, Action changed) : base(scan?.Values, layout, null, changed)
    {
        _reconLayout = reconLayout;
        _changed = changed;
        ReconJobs.CollectionChanged += (_, _) =>
        {
            for (var i = 0; i < ReconJobs.Count; i++) ReconJobs[i].Number = i + 1;
            Refresh(null);
        };
        foreach (var recon in scan?.Recons ?? Array.Empty<IReadOnlyDictionary<string, string?>>()) ReconJobs.Add(NewRecon(recon));
        // A new scan that makes images starts with one recon job, as the console's does.
        if (ReconJobs.Count == 0 && scan?.Recons is not { Count: > 0 } && Context() is { IsExposure: true, IsTopogram: false }) ReconJobs.Add(NewRecon(null));
        SelectedRecon = ReconJobs.FirstOrDefault();
    }

    public ConsoleParamEditor NameField => Editors["label"];
    public ConsoleParamEditor TypeField => Editors["scanMode"];
    public ConsoleParamEditor Comments => Editors["comments"];

    /// <summary>The scan's recon jobs (Siemens 1, 2, 3...), each a set of values on the Recon card.</summary>
    public ObservableCollection<CtReconEditor> ReconJobs { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedRecon))] private CtReconEditor? _selectedRecon;

    public bool HasSelectedRecon => SelectedRecon is not null;

    /// <summary>The Recon card is open: the recon jobs show in place of values.</summary>
    public bool IsReconCard => SelectedCard?.Name == CtCards.ReconCard;

    public bool IsValueCard => !IsReconCard;

    protected override void OnCardChanged()
    {
        OnPropertyChanged(nameof(IsReconCard));
        OnPropertyChanged(nameof(IsValueCard));
    }

    /// <summary>The Recon card shows for scans that make images, and for any that has a recon job with values.</summary>
    protected override bool Shows(ConsoleCard card, ConsoleValues values) =>
        base.Shows(card, values) || card.Name == CtCards.ReconCard && ReconJobs.Any(j => j.ToValues().Values.Any(v => v is not null));

    /// <summary>The recon job list pushes null when it is taken down (another scan picked): the open job stays open.</summary>
    partial void OnSelectedReconChanged(CtReconEditor? oldValue, CtReconEditor? newValue)
    {
        if (newValue is null && oldValue is not null && ReconJobs.Contains(oldValue)) SelectedRecon = oldValue;
    }

    // A job's values decide whether the Recon card stays (a blank job does not keep it on a topogram or contrast row).
    private CtReconEditor NewRecon(IReadOnlyDictionary<string, string?>? values) => new(values, _reconLayout, () => { Refresh(null); _changed(); });

    public void AddRecon()
    {
        // A new job starts from the one open (the thin 3D job is usually the first one, thinner).
        var job = NewRecon(SelectedRecon?.ToValues());
        ReconJobs.Add(job);
        SelectedRecon = job;
        _changed();
    }

    public void RemoveRecon()
    {
        if (SelectedRecon is not { } job) return;
        var i = ReconJobs.IndexOf(job);
        ReconJobs.Remove(job);
        SelectedRecon = ReconJobs.Count == 0 ? null : ReconJobs[Math.Min(i, ReconJobs.Count - 1)];
        _changed();
    }

    /// <summary>Adds recon jobs from values (rows pasted from a spreadsheet). An empty first job is replaced.</summary>
    public void AddRecons(IEnumerable<IReadOnlyDictionary<string, string?>> recons)
    {
        if (ReconJobs.Count == 1 && ReconJobs[0].ToValues().All(v => v.Value is null)) ReconJobs.Clear();
        foreach (var r in recons) ReconJobs.Add(NewRecon(r));
        SelectedRecon = ReconJobs.LastOrDefault();
        _changed();
    }

    /// <summary>The scan's place in the protocol, from 1.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TabText))] private int _number;

    /// <summary>"Arterial", else the console's name for the scan type ("Spiral"), else "Scan".</summary>
    public string Title => Value("label") ?? Layout.Shown("scanMode", Value("scanMode")).NullIfBlank() ?? "Scan";

    /// <summary>The scan list's text: "2. Arterial".</summary>
    public string TabText => $"{Number}. {Title}";

    /// <summary>The console's name for the scan type, under the title in the list ("Spiral", "Contrast").</summary>
    public string TypeText => Layout.Shown("scanMode", Value("scanMode"));

    /// <summary>A scan that exposes the patient (not a Contrast or Pause row): it has a dose check.</summary>
    public bool IsExposure => Context().IsExposure;

    /// <summary>The console's header line over the cards: "190 mAs  130 kV  38.7 s  6.0 mm", or empty for a Contrast or Pause row.</summary>
    public string HeaderText
    {
        get
        {
            if (!IsExposure) return "";
            // Only what this console shows now (not another make's kept values, nor a value this scan type hides).
            string? Part(string key, string unit) => Editors.TryGetValue(key, out var e) && e.IsShown && e.Stored is { } v
                ? $"{NumberText.ForDisplay(v, CultureInfo.CurrentCulture)} {unit}" : null;
            return string.Join("   ", new[] { Part("effectiveMas", "mAs") ?? Part("ma", "mA"), Part("kvp", "kV"), Part("scanTime", "s"), Part("sliceWidth", "mm") }
                .OfType<string>());
        }
    }

    public bool HasHeader => HeaderText.Length > 0;

    protected override void OnRefreshed()
    {
        OnPropertyChanged(nameof(HeaderText));
        OnPropertyChanged(nameof(HasHeader));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(TabText));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(IsExposure));
    }

    /// <summary>The scan's CTDIvol check, set by the editor as values are typed.</summary>
    [ObservableProperty] private string _doseChip = "Not checked";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDoseCheck))] private string _doseClass = "Neutral";

    /// <summary>The scan's CTDIvol is checked (the scan list shows its chip).</summary>
    public bool HasDoseCheck => DoseClass != "Neutral";

    [ObservableProperty] private string _doseSentence = "";

    /// <summary>The scan as typed: its values (and another make's, kept) and its recon jobs.</summary>
    public CtScan ToScan() => new(ToValues(), ReconJobs.Select(r => (IReadOnlyDictionary<string, string?>)r.ToValues()).ToList());

    /// <summary>The first problem with what is typed in this scan or its recon jobs, or null; opens where it is.</summary>
    public string? Validate()
    {
        if (FirstMistake() is { } error) return $"Scan {TabText}: {error}";
        foreach (var job in ReconJobs)
            if (job.Validate() is { } bad)
            {
                Open(CtCards.ReconCard, null);
                SelectedRecon = job;
                return $"Scan {TabText}, recon {job.Number}: {bad}";
            }

        return null;
    }
}

/// <summary>One recon job of a CT scan in the editor (Siemens Recon job 1, 2...): its series description, slice, kernel, window, FoV and centre.</summary>
public sealed partial class CtReconEditor : ConsoleForm
{
    public CtReconEditor(IReadOnlyDictionary<string, string?>? values, ConsoleLayout layout, Action changed) : base(values, layout, null, changed)
    {
    }

    public ConsoleParamEditor NameField => Editors["name"];
    public ConsoleParamEditor Comments => Editors["notes"];

    /// <summary>The job's values in the console's two columns.</summary>
    public ConsoleTabView? Fields => AllCards.FirstOrDefault()?.Tabs.FirstOrDefault();

    /// <summary>The job's number on the Recon card, from 1.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(JobText))] private int _number;

    /// <summary>"2. 3D_Abdomen 1.5 B20s", or "2. Recon".</summary>
    public string JobText => $"{Number}. {Value("name") ?? "Recon"}";

    protected override void OnRefreshed() => OnPropertyChanged(nameof(JobText));

    /// <summary>The first problem with what is typed in this job, or null.</summary>
    public string? Validate() => FirstMistake();
}
