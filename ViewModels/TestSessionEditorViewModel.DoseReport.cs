using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Prefill from a dose report (TST.13): Import Dose Report reads a CT dose structured report or a mammography RDSR (the Dosimetry
/// parser, <see cref="RdsrReader"/>), proposes the reading each value goes into, shows it against what was typed, and fills the rows
/// that are ticked.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The Import Dose Report button: an editable test with readings to fill.</summary>
    public bool CanImportDoseReport => CanEdit && Tests.Any(t => t.Inputs.Count > 0);

    [RelayCommand]
    private async Task ImportDoseReport(Control? anchor)
    {
        if (!CanImportDoseReport || TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import a dose report (DICOM RDSR)", AllowMultiple = false });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        RdsrStudy? study = null;
        var problem = await Task.Run(() => Attempt(() => study = RdsrReader.ReadFile(path), "The dose report could not be read."));
        if (problem is not null)
        {
            ValidationMessage = $"{Path.GetFileName(path)} could not be read.";
            return;
        }
        if (study is null || !study.HasDoseValues)
        {
            ValidationMessage = $"{Path.GetFileName(path)} is not a dose report with dose values.";
            return;
        }
        OpenDoseReportPreview(study, Path.GetFileName(path));
    }

    /// <summary>The preview of what the report would fill (also called by tests with a report built in memory).</summary>
    internal DoseReportImportViewModel DoseReportPreview(RdsrStudy study, string fileName)
    {
        var targets = Tests.Where(t => t.CanEdit && !t.NotPerformed)
            .SelectMany(t => t.Inputs.SelectMany(i => i.Readings.Select(r => new DoseReportTarget(r,
                new PrefillTarget($"{t.Definition.Id}/{i.Input.Id}/{r.Index}",
                    i.IsMultiReading ? $"{t.Name} · {i.Label} {r.Index}" : $"{t.Name} · {i.Label}",
                    $"{t.Name} {i.Label} {i.Input.Id}", string.IsNullOrWhiteSpace(r.Value) ? null : r.Value)))))
            .ToList();
        var rows = DoseReportPrefill.Values(study).Select(v => new DoseReportRow(v, targets)).ToList();
        var source = string.Join(" · ", new[] { study.Manufacturer, study.Model, study.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture), study.StudyDescription }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        return new DoseReportImportViewModel(InnerDialog, fileName, source, rows);
    }

    private void OpenDoseReportPreview(RdsrStudy study, string fileName)
    {
        var preview = DoseReportPreview(study, fileName);
        InnerDialog.Register<Views.DoseReportImportView, DoseReportImportViewModel>();
        InnerDialog.CreateDialog(preview)
            .WithSuccessCallback(_ => ApplyDoseReport(preview.Rows))
            .Dismissible()
            .Show();
    }

    /// <summary>Fills the ticked rows' readings; returns how many were filled.</summary>
    internal int ApplyDoseReport(IEnumerable<DoseReportRow> rows)
    {
        var filled = 0;
        foreach (var row in rows.Where(r => r.Use && r.Target is not null))
        {
            var reading = row.Target!.Reading;
            if (!reading.CanEdit) continue;
            reading.Value = row.Value.Value.ToString("0.####", CultureInfo.CurrentCulture);
            filled++;
        }
        if (filled > 0) ValidationMessage = $"{filled.Plural("reading")} filled from the dose report.";
        return filled;
    }
}

/// <summary>A reading a dose report value can go into.</summary>
public sealed record DoseReportTarget(ReadingViewModel Reading, PrefillTarget Target)
{
    public override string ToString() => Target.Label;
}

/// <summary>One value of the report: the reading it goes into (proposed, changeable), the difference with what is typed, and Use.</summary>
public sealed partial class DoseReportRow : ObservableObject
{
    public DoseReportRow(DoseReportValue value, IReadOnlyList<DoseReportTarget> targets)
    {
        Value = value;
        Targets = targets;
        var best = DoseReportPrefill.BestTarget(value, targets.Select(t => t.Target));
        _target = best is null ? null : targets.First(t => t.Target == best);
        _use = _target is not null;
    }

    public DoseReportValue Value { get; }
    public IReadOnlyList<DoseReportTarget> Targets { get; }

    public string ValueText => $"{Value.Value.ToString("0.###", CultureInfo.CurrentCulture)} {Value.Unit}";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Diff))] private DoseReportTarget? _target;
    [ObservableProperty] private bool _use;

    partial void OnTargetChanged(DoseReportTarget? value) { if (value is null) Use = false; }

    /// <summary>"Typed 12.1, report 12.4 (+2.5 %)" for the chosen reading, or a hint to choose one.</summary>
    public string Diff => Target is null ? "Choose a reading to fill" : DoseReportPrefill.Diff(Target.Reading.Value, Value.Value);
}

/// <summary>The Import Dose Report preview (TST.13).</summary>
public sealed partial class DoseReportImportViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public DoseReportImportViewModel(DialogManager dialog, string fileName, string source, IReadOnlyList<DoseReportRow> rows)
    {
        _dialog = dialog;
        Lead = string.IsNullOrWhiteSpace(source) ? fileName : $"{fileName} · {source}";
        Rows = rows;
    }

    public string Lead { get; }
    public IReadOnlyList<DoseReportRow> Rows { get; }

    [RelayCommand]
    private void Fill() => _dialog.Close(this, new CloseDialogOptions { Success = true });

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
