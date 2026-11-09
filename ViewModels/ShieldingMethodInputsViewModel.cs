using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The shielding design editor's inputs that belong to one calculation method: the outside designer's record, the
/// nuclear medicine (TG-108) hourly check, and the CT workload (NCRP 147 DLP method). The radiographic workload stays
/// on the editor. The editor reads these for the barrier calculation, the saved design and the report, and
/// recalculates its barriers on <see cref="Changed"/>.
/// </summary>
public sealed partial class ShieldingMethodInputsViewModel : ViewModelBase
{
    /// <summary>
    /// Raised when an input of the nuclear medicine or CT calculation changes, before its own PropertyChanged, so
    /// the editor recalculates at the moment it did when these inputs were its own. The outside design's fields are
    /// records only and do not raise it.
    /// </summary>
    public event EventHandler? Changed;

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    // ----- Outside designs (no calculation)
    [ObservableProperty] private string? _outsideDesigner;
    [ObservableProperty] private string? _outsideCompany;
    [ObservableProperty] private string? _outsideReportReference;

    // ----- Nuclear medicine (TG-108 method)
    /// <summary>Hold uncontrolled areas to 0.02 mSv in any hour as well as the weekly goal.</summary>
    [ObservableProperty] private bool _nmHourlyCheck = true;

    partial void OnNmHourlyCheckChanged(bool value) => OnChanged();

    // ----- CT workload (NCRP 147 DLP method)
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _headProceduresText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _bodyProceduresText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _headDlpText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _bodyDlpText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtWeeklyKermaDisplay))] private string? _ctContrastPercentText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CtKvp))] private string? _ctKvpChoice = ShieldingDesignEditorViewModel.KvpLabel(NcrpCtData.DefaultKvp);

    public string[] CtKvpOptions { get; } = NcrpCtData.KvpValues.Select(ShieldingDesignEditorViewModel.KvpLabel).ToArray();

    public int? CtKvp => NcrpCtData.KvpValues.FirstOrDefault(k => ShieldingDesignEditorViewModel.KvpLabel(k) == CtKvpChoice) is var k && k > 0 ? k : null;

    /// <summary>Weekly secondary air kerma at 1 m from the isocentre, e.g. "0.98 mGy/wk at 1 m".</summary>
    public string CtWeeklyKermaDisplay => CtShieldingCalculator.WeeklyKermaAt1m(
            ShieldingDesignEditorViewModel.ParseNumber(HeadProceduresText), ShieldingDesignEditorViewModel.ParseNumber(BodyProceduresText),
            ShieldingDesignEditorViewModel.ParseNumber(HeadDlpText), ShieldingDesignEditorViewModel.ParseNumber(BodyDlpText),
            ShieldingDesignEditorViewModel.ParseNumber(CtContrastPercentText)) is { } k
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.###} mGy/wk at 1 m", k)
        : "—";

    partial void OnHeadProceduresTextChanged(string? value) => OnChanged();
    partial void OnBodyProceduresTextChanged(string? value) => OnChanged();
    partial void OnHeadDlpTextChanged(string? value) => OnChanged();
    partial void OnBodyDlpTextChanged(string? value) => OnChanged();
    partial void OnCtContrastPercentTextChanged(string? value) => OnChanged();
    partial void OnCtKvpChoiceChanged(string? value) => OnChanged();
}
