using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Report preview switch of the Tests tab: a pane at the right that shows the report of the session as it is entered now
/// (<see cref="SessionReportPreviewViewModel"/>), made again a moment after each change. Remembered per account, as the layout is.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The timer the report preview looks for changes on; the app supplies a dispatcher timer. Null (the tests): a test calls <c>Poll</c>.</summary>
    public static Func<IDraftTimer?>? ReportPreviewTimerFactory { get; set; }

    /// <summary>Tests: makes the preview's pictures in place of the real report (a fake renderer); null, the real one.</summary>
    internal static Func<TestSession, CancellationToken, Task<IReadOnlyList<Bitmap>>>? ReportPreviewRenderer { get; set; }

    private SessionReportPreviewViewModel? _reportPreview;
    private ReportLayout? _reportPreviewLayout;

    /// <summary>The report preview pane (made on first use; its pictures exist only while it is shown).</summary>
    public SessionReportPreviewViewModel ReportPreview => _reportPreview ??= new SessionReportPreviewViewModel(
        CurrentState, () => BuildSession(_existing?.Status ?? TestSession.Draft), ReportPreviewRenderer ?? RenderReportPreview)
    {
        TimerFactory = () => ReportPreviewTimerFactory?.Invoke()
    };

    /// <summary>The Report preview switch: the report pane at the right of the Tests tab. Remembered per account.</summary>
    [ObservableProperty] private bool _isReportPreviewShown;

    /// <summary>The switch is offered wherever the dialog makes a report (Export PDF): not in a trial run, nor the test designer's live preview.</summary>
    public bool CanShowReportPreview => !IsTrial;

    partial void OnIsReportPreviewShownChanged(bool value)
    {
        if (IsClosed || IsTrial) return;
        ReportPreview.IsShown = value;
        if (!_loadingLayout && !IsTrial) TestingLayoutStore.SaveReportPreview(value);
    }

    /// <summary>The end of both constructors: the account's stored Report preview choice.</summary>
    private void InitReportPreview()
    {
        if (IsTrial || !TestingLayoutStore.LoadReportPreview()) return;
        _loadingLayout = true;
        IsReportPreviewShown = true;
        _loadingLayout = false;
    }

    /// <summary>The dialog has closed: the preview stops and lets go of its pictures.</summary>
    private void CloseReportPreview() => _reportPreview?.Dispose();

    /// <summary>The real preview of a session: its stamped template version (Standard version 1 when it has none), as Export PDF.</summary>
    private Task<IReadOnlyList<Bitmap>> RenderReportPreview(TestSession session, CancellationToken ct)
    {
        _reportPreviewLayout ??= ReportTemplateManager.LayoutFor(session.TemplateVersionID);
        return SessionReportPreviewViewModel.RenderPages(Site, Unit, session, _reportPreviewLayout, ct);
    }
}
