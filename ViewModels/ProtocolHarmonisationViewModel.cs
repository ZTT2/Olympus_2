using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One protocol of a cluster on the dialog.</summary>
public sealed record HarmonisationMemberRow(ProtocolOutput Output)
{
    public string Title => Output.Protocol;
    public string Where => $"{Output.Scanner} · {Output.Site}";
    public string OutputText => Output.CtdivolAtReference is { } v ? v.ToString("0.0", CultureInfo.CurrentCulture) + " mGy" : "No CTDIvol";
    public string DeviationText => Output.DeviationPercent is { } d ? d.ToString("+0;-0;0", CultureInfo.CurrentCulture) + " %" : "—";
    public string Detail => $"{Output.Studies} studies · {Output.Basis}" + (Output.NoiseSd is { } n ? $" · noise {n.ToString("0.0", CultureInfo.CurrentCulture)} HU" : "");
    public bool IsOutlier => Output.IsOutlier;
    public string AccessibleName => $"{Title} on {Where}: {OutputText}, {DeviationText} from the target{(IsOutlier ? ", outlier" : "")}";
}

/// <summary>One cluster on the dialog: its members and an editable target (empty: none).</summary>
public sealed partial class HarmonisationClusterRow : ObservableObject
{
    private readonly double _outlierPercent;
    private bool _settingText;

    public HarmonisationClusterRow(ProtocolCluster cluster, double outlierPercent)
    {
        Cluster = cluster;
        _outlierPercent = outlierPercent;
        _settingText = true;
        TargetText = cluster.DefaultTarget is { } t ? t.ToString("0.0", CultureInfo.CurrentCulture) : string.Empty;
        _settingText = false;
        Refresh();
    }

    public ProtocolCluster Cluster { get; private set; }
    public ObservableCollection<HarmonisationMemberRow> Members { get; } = [];
    public string Title => Cluster.Title;
    public bool IsComparable => Cluster.IsComparable;
    public string ReferenceText => $"Output = CTDIvol at {Cluster.ReferenceCm.ToString("0.#", CultureInfo.CurrentCulture)} cm";

    [ObservableProperty] private string _targetText = string.Empty;
    [ObservableProperty] private string _summary = string.Empty;
    [ObservableProperty] private bool _hasOutliers;

    /// <summary>The target in mGy, or null when the box is empty or not a positive number.</summary>
    public double? Target => double.TryParse(TargetText, NumberStyles.Float, CultureInfo.CurrentCulture, out var t) && t > 0 ? t : null;

    /// <summary>"Median of the scanners" while the target is the proposed one, else "Set by you".</summary>
    public string TargetSource => Target is { } t && Cluster.DefaultTarget is { } d && Math.Abs(t - d) < 0.05 ? "median across scanners" : Target is null ? "none" : "set by you";

    partial void OnTargetTextChanged(string value)
    {
        if (!_settingText) Refresh();
    }

    private void Refresh()
    {
        Cluster = Cluster.WithTarget(Target, _outlierPercent);
        Members.Clear();
        foreach (var m in Cluster.Members) Members.Add(new HarmonisationMemberRow(m));
        HasOutliers = Cluster.Outliers > 0;
        Summary = !IsComparable ? "Run on one scanner only: nothing to compare with."
            : Target is null ? "Set a target to see the differences."
            : Cluster.Outliers == 0 ? $"All {Cluster.Members.Count} protocols are within {_outlierPercent.ToString("0.#", CultureInfo.CurrentCulture)} % of the target."
            : $"{Cluster.Outliers} of {Cluster.Members.Count} protocols are more than {_outlierPercent.ToString("0.#", CultureInfo.CurrentCulture)} % from the target.";
        OnPropertyChanged(nameof(TargetSource));
    }
}

/// <summary>
/// Protocol harmonisation of a site group (B4.10, glossary "Harmonisation"): the CT protocols that scanners of the group run for the same examination,
/// compared by what they deliver (CTDIvol at a reference patient size from the dose reports), outliers marked, a target per cluster (the median unless
/// typed), and the report as a PDF. Read only: nothing is saved but the PDF; targets live in the dialog.
/// </summary>
public sealed partial class ProtocolHarmonisationViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, string> _notify;
    private readonly IReadOnlyList<DoseMonitoringStudy> _studies;
    private readonly Func<int, (string Scanner, string Site)?> _unit;
    private HarmonisationSettings _settings = new();

    public ProtocolHarmonisationViewModel(DialogManager dialog, string group, IReadOnlyList<DoseMonitoringStudy> studies,
        Func<int, (string Scanner, string Site)?> unit, Action<string, string> notify)
    {
        (_dialog, Group, _studies, _unit, _notify) = (dialog, group, studies, unit, notify);
        _outlierText = _settings.OutlierPercent.ToString("0.#", CultureInfo.CurrentCulture);
        _headText = _settings.HeadCm.ToString("0.#", CultureInfo.CurrentCulture);
        _adultText = _settings.AdultBodyCm.ToString("0.#", CultureInfo.CurrentCulture);
        _paediatricText = _settings.PaediatricBodyCm.ToString("0.#", CultureInfo.CurrentCulture);
        Recalculate();
    }

    public string Group { get; }
    public ObservableCollection<HarmonisationClusterRow> Clusters { get; } = [];
    public bool HasClusters => Clusters.Count > 0;
    public bool HasNone => Clusters.Count == 0;
    public string EmptyText => _studies.Count == 0
        ? "No CT dose reports for the CT units of this group. Import dose reports (RDSR) on the Dosimetry page first."
        : "No CT protocol with a name and a dose report could be grouped.";

    [ObservableProperty] private string _outlierText;
    [ObservableProperty] private string _headText;
    [ObservableProperty] private string _adultText;
    [ObservableProperty] private string _paediatricText;
    [ObservableProperty] private string? _validationMessage;

    public string Intro => "Protocols for the same examination on different scanners, compared by output (CTDIvol at a reference patient size from the dose reports), not by vendor parameters.";

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && value > 0 && value < 1000;

    /// <summary>Applies the typed settings and builds the clusters again (typed targets are lost).</summary>
    [RelayCommand]
    private void Recalculate()
    {
        if (!TryNumber(OutlierText, out var outlier) || !TryNumber(HeadText, out var head) || !TryNumber(AdultText, out var adult) || !TryNumber(PaediatricText, out var paed))
        {
            ValidationMessage = "Type a number above 0 in each box.";
            return;
        }

        ValidationMessage = null;
        _settings = new HarmonisationSettings { OutlierPercent = outlier, HeadCm = head, AdultBodyCm = adult, PaediatricBodyCm = paed };
        Clusters.Clear();
        foreach (var c in ProtocolHarmonisation.Cluster(_studies, _unit, _settings)) Clusters.Add(new HarmonisationClusterRow(c, _settings.OutlierPercent));
        OnPropertyChanged(nameof(HasClusters));
        OnPropertyChanged(nameof(HasNone));
    }

    /// <summary>Test seam: where the PDF is saved.</summary>
    internal Func<string, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } =
        (name, produce) => ExportService.SaveAsync(null, "Save harmonisation report", name, ExportService.PdfFile, produce);

    [RelayCommand]
    private async Task SavePdfAsync()
    {
        var clusters = Clusters.Select(c => new HarmonisationReportCluster(c.Cluster, c.Target, c.TargetSource)).ToList();
        var settings = _settings;
        string? saved = null;
        ValidationMessage = await AttemptAsync(async () =>
            saved = await SaveFile(HarmonisationReport.FileName(Group, DateTime.Today),
                () => Task.Run(() => HarmonisationReport.Pdf(Group, DateTime.Today, settings, clusters, PracticeBrandManager.LoadLetterhead()))), "Could not save the PDF.");
        if (saved is null) return;
        _notify("Protocol harmonisation", $"Saved {saved}");
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog for the CT units of <paramref name="siteIds"/> (the sites below a site group).</summary>
    public static void Open(DialogManager dialog, string group, IReadOnlyCollection<int> siteIds, IReadOnlyDictionary<int, string> siteNames, Action<string, string> notify)
    {
        UnitTabDialogs.Ensure<Views.ProtocolHarmonisationView, ProtocolHarmonisationViewModel>(dialog);
        var units = EquipmentManager.GetUnits()
            .Where(u => u.id is not null && siteIds.Contains(u.SiteID ?? 0) && ModalityGroup.ForModality(u.Modality)?.Name == ModalityGroup.CT && !u.IsRetired).ToList();
        var info = units.ToDictionary(u => u.id!.Value, u => (Scanner: string.Join(" · ", new[] { Units.MakeModelLabel(u), u.Room }.Where(t => !string.IsNullOrWhiteSpace(t))),
            Site: siteNames.GetValueOrDefault(u.SiteID ?? 0, "Site")));
        var studies = DoseMonitoringStudies.ForUnits(info.Keys);
        dialog.CreateDialog(new ProtocolHarmonisationViewModel(dialog, group, studies, id => info.TryGetValue(id, out var i) ? i : null, notify)).Show();
    }
}
