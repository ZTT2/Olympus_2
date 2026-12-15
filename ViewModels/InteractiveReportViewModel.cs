using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// RPT.19: the interactive report dialog: a test report's parts on screen in the template's order, each part collapsible, test rows
/// that open to show their readings and finding, charts that open to show their points, Failed tests only, and the PDF one click away.
/// </summary>
public sealed partial class InteractiveReportViewModel : ViewModelBase, IDisposable
{
    private readonly DialogManager _dialog;
    private readonly Func<Task>? _openPdf;
    private readonly Func<Control?, Task>? _exportPdf;

    public InteractiveReportViewModel(DialogManager dialog, InteractiveReport report, Func<Task>? openPdf = null, Func<Control?, Task>? exportPdf = null)
    {
        _dialog = dialog;
        _openPdf = openPdf;
        _exportPdf = exportPdf;
        Report = report;
        Sections = report.Sections.Select(s => new InteractiveSectionViewModel(s)).ToList();
        var tests = report.AllTests.GroupBy(t => t.TestId, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        TestCount = tests.Count;
        FailedCount = tests.Count(t => t.IsFailed);
        NearLimitCount = tests.Count(t => t.IsNearLimit && !t.IsFailed);
        PassedCount = tests.Count(t => t.IsPass);
    }

    public InteractiveReport Report { get; }
    public string Title => Report.Title;
    public string Subtitle => Report.Subtitle;
    public string OverallResult => Report.OverallResult;
    public string OverallTone => OverallResult switch
    {
        TestStatus.Pass => "Ok",
        TestStatus.Fail => "Bad",
        _ => "Neutral"
    };
    public string? SignedLine => Report.SignedLine;

    public IReadOnlyList<InteractiveSectionViewModel> Sections { get; }

    public int TestCount { get; }
    public int PassedCount { get; }
    public int FailedCount { get; }
    public int NearLimitCount { get; }

    /// <summary>The line under the result: how many tests, passed, failed and near their limit.</summary>
    public string CountsText
    {
        get
        {
            var parts = new List<string> { TestCount == 1 ? "1 test" : $"{TestCount} tests", $"{PassedCount} passed", $"{FailedCount} failed" };
            if (NearLimitCount > 0) parts.Add($"{NearLimitCount} near limit");
            return string.Join(" · ", parts);
        }
    }

    public bool HasNoSections => Sections.Count == 0;

    /// <summary>Some parts of the template show only in the PDF (pictures, the QR code, data pages): said under the parts.</summary>
    public string? PdfOnlyNotice => Report.PdfOnlyCount switch
    {
        0 => null,
        1 => "One part of this report (a picture, page or code) is only in the PDF.",
        var n => $"{n} parts of this report (pictures, pages or codes) are only in the PDF."
    };

    public bool CanOpenPdf => _openPdf is not null;
    public bool CanExportPdf => _exportPdf is not null;

    /// <summary>Failed tests only: test parts keep their failed and near-limit tests; parts with none hide.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowNoFailedTests))]
    private bool _failedOnly;

    partial void OnFailedOnlyChanged(bool value)
    {
        foreach (var section in Sections) section.ApplyFilter(value);
    }

    /// <summary>Failed tests only is on and no test failed or is near its limit.</summary>
    public bool ShowNoFailedTests => FailedOnly && FailedCount == 0 && NearLimitCount == 0;

    [RelayCommand]
    private void ExpandAll()
    {
        foreach (var section in Sections) section.IsExpanded = true;
    }

    [RelayCommand]
    private void CollapseAll()
    {
        foreach (var section in Sections) section.IsExpanded = false;
    }

    /// <summary>Opens the PDF of the same report in the document viewer (this dialog closes first).</summary>
    [RelayCommand]
    private async Task OpenPdf()
    {
        if (_openPdf is null) return;
        Close();
        await _openPdf();
    }

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        if (_exportPdf is not null) await _exportPdf(anchor);
    }

    [RelayCommand]
    private void Close()
    {
        _dialog.Close(this);
        Dispose();
    }

    public void Dispose()
    {
        foreach (var section in Sections) section.Dispose();
    }
}

/// <summary>One part of the interactive report on screen: open or closed, its test groups after the filter, its chart and points.</summary>
public sealed partial class InteractiveSectionViewModel : ObservableObject, IDisposable
{
    private Bitmap? _chartImage;
    private bool _chartRead;

    public InteractiveSectionViewModel(InteractiveSection section)
    {
        Section = section;
        VisibleGroups = section.Groups;
        ChartRows = section.ChartPoints
            .Select(p => new InteractiveChartRow(p.Date.ToString("d", CultureInfo.CurrentCulture),
                p.Value is { } v ? v.ToString("0.###", CultureInfo.CurrentCulture) : "—", string.Join(" · ", new[] { p.Status, p.ImportedText }.Where(t => !string.IsNullOrEmpty(t)))))
            .ToList();
    }

    public InteractiveSection Section { get; }
    public string Title => Section.Title;
    public bool HasTitle => !string.IsNullOrWhiteSpace(Section.Title);
    public string Text => Section.Text;
    public bool IsHeading => Section.Kind == InteractiveSectionKind.Heading;
    public bool IsText => Section.Kind == InteractiveSectionKind.Text;
    public bool IsTests => Section.Kind == InteractiveSectionKind.Tests;
    public bool IsFollowUps => Section.Kind == InteractiveSectionKind.FollowUps;
    public bool IsChart => Section.Kind == InteractiveSectionKind.Chart;

    /// <summary>A part with a body to open and close (not a heading).</summary>
    public bool IsCollapsible => !IsHeading;

    /// <summary>The part's title in its header; a paragraph with no title of its own says what it is.</summary>
    public string HeaderText => HasTitle ? Title : IsText ? "Text" : Title;

    /// <summary>The count beside a tests part's title.</summary>
    public string? CountText => IsTests ? VisibleGroups.Sum(g => g.Tests.Count).ToString(CultureInfo.CurrentCulture) : IsFollowUps ? Section.FollowUps.Count.ToString(CultureInfo.CurrentCulture) : null;

    [ObservableProperty] private bool _isExpanded = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CountText), nameof(IsShown))]
    private IReadOnlyList<InteractiveTestGroup> _visibleGroups;

    /// <summary>Hidden when Failed tests only leaves a tests part empty.</summary>
    public bool IsShown => !IsTests || VisibleGroups.Count > 0;

    /// <summary>The chart was tapped: its points show under it.</summary>
    [ObservableProperty] private bool _isChartOpen;

    [RelayCommand]
    private void ToggleChart() => IsChartOpen = !IsChartOpen;

    public IReadOnlyList<InteractiveChartRow> ChartRows { get; }
    public bool HasChartRows => ChartRows.Count > 0;

    /// <summary>The chart picture the PDF prints, read when first shown.</summary>
    public Bitmap? ChartImage
    {
        get
        {
            if (_chartRead || Section.ChartPng is not { } png) return _chartImage;
            _chartRead = true;
            _chartImage = new Bitmap(new MemoryStream(png));   // the PNG the report context drew for the PDF
            return _chartImage;
        }
    }

    internal void ApplyFilter(bool failedOnly)
    {
        if (!IsTests) return;
        VisibleGroups = !failedOnly
            ? Section.Groups
            : Section.Groups.Select(g => g with { Tests = g.Tests.Where(t => t.NeedsAttention).ToList() }).Where(g => g.Tests.Count > 0).ToList();
    }

    public void Dispose() => _chartImage?.Dispose();
}

/// <summary>One point of a chart under the opened chart: date, value and status.</summary>
public sealed record InteractiveChartRow(string Date, string Value, string Status);
