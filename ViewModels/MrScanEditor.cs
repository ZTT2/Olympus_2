using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// One scan of an MR protocol in the editor (the MR scans decision): its name and sequence, then the console's cards and
/// sub-tabs with the values in its words and units, and the header a console shows (scan time, voxel size, PAT, sequence).
/// Values the layout doesn't show (another make's) are kept as they are when it is saved.
/// </summary>
public sealed partial class MrScanEditor : ConsoleForm
{
    /// <param name="scan">The scan to edit; null for a new one.</param>
    /// <param name="layout">The console whose cards to show.</param>
    /// <param name="fieldStrength">The protocol's field strength in T, as typed (the Philips water-fat shift needs it).</param>
    /// <param name="changed">Called when a value changes.</param>
    public MrScanEditor(MrScan? scan, ConsoleLayout layout, Func<string?> fieldStrength, Action changed)
        : base(scan?.Values, layout, new Dictionary<string, Func<string?>> { [ConsoleValues.FieldStrength] = fieldStrength }, changed)
    {
    }

    public ConsoleParamEditor NameField => Editors["label"];
    public ConsoleParamEditor FamilyField => Editors["family"];
    public ConsoleParamEditor Notes => Editors["notes"];

    /// <summary>The scan's place in the protocol, from 1.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TabText))] private int _number;

    /// <summary>"t2_tse_sag", else the console's name for the sequence, else "Scan".</summary>
    public string Title => Value("label") ?? Layout.Shown("family", Value("family")).NullIfBlank() ?? "Scan";

    /// <summary>The scan list's text: "2. t2_tse_sag".</summary>
    public string TabText => $"{Number}. {Title}";

    /// <summary>The console header: "TA ≈ 3:29 · Voxel 0.8 × 1.0 × 3.0 mm · GRAPPA 2 · tse".</summary>
    public string HeaderText
    {
        get
        {
            var v = Context();
            var time = MrParameters.ScanSeconds(v) is { } t ? $"{Layout.TimeLabel} {(t.Estimate ? "≈ " : "")}{MrParameters.Clock(t.Seconds)}" : null;
            // In the console's words: "GRAPPA 2", "ASSET 2", "SENSE 2".
            var pat = v["parallel"] is { } p && p != "None" && v["accel"] is { } a
                ? $"{Layout.Entry("parallel").Names?.GetValueOrDefault(p) ?? p} {NumberText.ForDisplay(a, CultureInfo.CurrentCulture)}"
                : null;
            var parts = new[] { time, MrParameters.VoxelText(v) is { } vox ? "Voxel " + vox : null, pat, Layout.Shown("family", v["family"]).NullIfBlank() };
            var text = string.Join(" · ", parts.OfType<string>());
            return text.Length == 0 ? "Type TR and the resolution to see the scan time and voxel size." : text;
        }
    }

    /// <summary>The time shown is an estimate (no time recorded).</summary>
    public bool IsTimeEstimate => MrParameters.ScanSeconds(Context()) is { Estimate: true };

    protected override void OnRefreshed()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(TabText));
        OnPropertyChanged(nameof(HeaderText));
    }

    /// <summary>The scan as typed: its values (and another make's, kept).</summary>
    public MrScan ToScan() => new(ToValues());

    /// <summary>The first problem with what is typed in this scan, or null; opens the card that shows it.</summary>
    public string? Validate() => FirstMistake() is { } error ? $"Scan {TabText}: {error}" : null;
}
