using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>One page of the testing dialog's report preview: its number and its picture (released when the preview is hidden or closed).</summary>
public sealed partial class SessionReportPreviewPage : ObservableObject, IDisposable
{
    /// <summary>Creates page <paramref name="number"/> showing <paramref name="image"/>.</summary>
    public SessionReportPreviewPage(int number, Bitmap image)
    {
        Number = number;
        _image = image;
    }

    /// <summary>The page number, from 1.</summary>
    public int Number { get; }

    /// <summary>The rendered page; null once released.</summary>
    [ObservableProperty] private Bitmap? _image;

    /// <summary>Shows a newer picture of this page in place (so the pane keeps its scroll position) and releases the old one.</summary>
    internal void Replace(Bitmap image)
    {
        var old = Image;
        Image = image;
        old?.Dispose();
    }

    /// <summary>Releases the picture.</summary>
    public void Dispose()
    {
        var old = Image;
        Image = null;
        old?.Dispose();
    }
}

/// <summary>
/// The testing dialog's report preview pane (the Report preview switch beside Tabs | Side by side): the report of the session as
/// it is entered now (not saved), drawn page by page as pictures, beside Data Entry. While it is shown a timer looks at what is
/// entered every <see cref="PollInterval"/>; once a change has stood still for <see cref="Debounce"/> the report is made again
/// (the session from the dialog on the UI thread, then <see cref="ReportContextBuilder"/>, <see cref="ReportRenderer"/> and the
/// PDF pages to pictures as the designer's Preview tab does). The newest request wins (<see cref="LatestOnly{T}"/>); a slower,
/// older render is dropped. Hiding or closing releases every picture. Nothing here throws to the UI.
/// </summary>
public sealed partial class SessionReportPreviewViewModel : ViewModelBase, IDisposable
{
    /// <summary>How often the pane looks at what is entered while it is shown.</summary>
    public static TimeSpan PollInterval { get; } = TimeSpan.FromMilliseconds(500);

    /// <summary>How long what is entered must stay unchanged before the report is made again.</summary>
    public static TimeSpan Debounce { get; } = TimeSpan.FromSeconds(1.5);

    /// <summary>The preview pages fit inside this size in pixels (sharp at the pane's widths, a quarter of the document viewer's pixels).</summary>
    private const int ShortSide = 1000;
    private const int LongSide = 1300;

    private readonly Func<string> _state;
    private readonly Func<TestSession> _session;
    private readonly LatestOnly<RenderOutcome> _latest = new();
    private IDraftTimer? _timer;
    private string? _seenState;
    private string? _requestedState;
    private DateTime _changedAt;
    private bool _disposed;

    /// <summary>What one render produced, or why it did not.</summary>
    private sealed record RenderOutcome(IReadOnlyList<Bitmap>? Pages, string? Error);

    /// <summary>Creates the pane of a testing dialog.</summary>
    /// <param name="state">What is entered, in a form that can be compared (the dialog's autosave state).</param>
    /// <param name="session">The session as it is entered now, not saved (<see cref="TestSessionEditorViewModel.BuildSession"/>).</param>
    /// <param name="render">Makes the page pictures of a session; called on the UI thread, it does its heavy work off it.</param>
    public SessionReportPreviewViewModel(Func<string> state, Func<TestSession> session,
        Func<TestSession, CancellationToken, Task<IReadOnlyList<Bitmap>>> render)
    {
        _state = state;
        _session = session;
        Render = render;
    }

    /// <summary>Makes the page pictures of a session. Tests replace it with a fake renderer.</summary>
    internal Func<TestSession, CancellationToken, Task<IReadOnlyList<Bitmap>>> Render { get; set; }

    /// <summary>The timer the pane looks for changes on; the app supplies a dispatcher timer. Null (the tests): no automatic look, a test calls <see cref="Poll"/>.</summary>
    internal Func<IDraftTimer?> TimerFactory { get; set; } = () => null;

    /// <summary>The clock of the debounce; tests set it.</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>The pages of the last render, in order.</summary>
    public ObservableCollection<SessionReportPreviewPage> Pages { get; } = new();

    /// <summary>True while the pane is shown (the Report preview switch is on).</summary>
    [ObservableProperty] private bool _isShown;

    /// <summary>True while a newer report is being made ("Updating…").</summary>
    [ObservableProperty] private bool _isUpdating;

    /// <summary>Why the last report could not be made; empty when it was.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = string.Empty;

    /// <summary>True when <see cref="Error"/> has text.</summary>
    public bool HasError => Error.Length > 0;

    /// <summary>True before the first pages of a shown preview arrive (and no error explains why).</summary>
    public bool ShowPlaceholder => Pages.Count == 0 && !HasError;

    /// <summary>The render started last (completed when none has started).</summary>
    internal Task RenderTask { get; private set; } = Task.CompletedTask;

    partial void OnIsShownChanged(bool value)
    {
        if (_disposed) return;
        if (value) Start();
        else Stop();
    }

    partial void OnErrorChanged(string value) => OnPropertyChanged(nameof(ShowPlaceholder));

    /// <summary>Shown: makes the report at once and starts looking for changes.</summary>
    private void Start()
    {
        if (TimerFactory() is { } timer)
        {
            _timer = timer;
            _timer.Tick += Poll;
            _timer.Start(PollInterval);
        }

        RequestRender(_state());
    }

    /// <summary>Hidden: stops looking, drops a render in progress and releases every picture.</summary>
    private void Stop()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= Poll;
            _timer = null;
        }

        _latest.Cancel();
        _seenState = null;
        _requestedState = null;
        IsUpdating = false;
        Error = string.Empty;
        ReleasePages();
    }

    /// <summary>
    /// One look at what is entered: a change starts the debounce again; once it has stood still for <see cref="Debounce"/> and differs
    /// from what was last rendered, the report is made again.
    /// </summary>
    internal void Poll()
    {
        if (!IsShown || _disposed) return;
        var state = _state();
        var now = Clock();
        if (state != _seenState)
        {
            _seenState = state;
            _changedAt = now;
            return;
        }

        if (state != _requestedState && now - _changedAt >= Debounce) RequestRender(state);
    }

    private void RequestRender(string state)
    {
        _seenState ??= state;
        _requestedState = state;
        RenderTask = RenderAsync();
    }

    private async Task RenderAsync()
    {
        IsUpdating = true;
        var (isCurrent, outcome) = await _latest.Run(async ct =>
        {
            IReadOnlyList<Bitmap>? pages = null;
            var problem = await AttemptAsync(async () =>
            {
                try
                {
                    var session = _session();   // the UI thread: what is entered now
                    pages = await Render(session, ct);
                }
                catch (OperationCanceledException)
                {
                    // A newer request (or hiding the pane) took over.
                }
            }, "The report preview could not be made.");
            return new RenderOutcome(pages, problem);
        });

        if (!isCurrent || !IsShown || _disposed)
        {
            Release(outcome.Pages);   // a newer request, hiding or closing took over: these pictures are not wanted
            return;
        }

        IsUpdating = false;
        if (outcome.Error is not null)
        {
            Error = outcome.Error;   // the last pages stay, with the message
            return;
        }

        if (outcome.Pages is { } pages)
        {
            Error = string.Empty;
            Show(pages);
        }
    }

    /// <summary>Puts the new pictures in the pages that are there already (so the scroll position stays), adding or removing pages at the end.</summary>
    private void Show(IReadOnlyList<Bitmap> pictures)
    {
        for (var i = 0; i < pictures.Count; i++)
        {
            if (i < Pages.Count) Pages[i].Replace(pictures[i]);
            else Pages.Add(new SessionReportPreviewPage(i + 1, pictures[i]));
        }

        while (Pages.Count > pictures.Count)
        {
            var last = Pages[^1];
            Pages.RemoveAt(Pages.Count - 1);
            last.Dispose();
        }

        OnPropertyChanged(nameof(ShowPlaceholder));
    }

    private void ReleasePages()
    {
        var pages = new List<SessionReportPreviewPage>(Pages);
        Pages.Clear();
        foreach (var page in pages) page.Dispose();
        OnPropertyChanged(nameof(ShowPlaceholder));
    }

    private static void Release(IReadOnlyList<Bitmap>? pictures)
    {
        if (pictures is null) return;
        foreach (var picture in pictures) picture.Dispose();
    }

    /// <summary>The dialog has closed: stops and releases everything.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        _disposed = true;
        IsShown = false;
    }

    // ---- the real renderer ----

    /// <summary>
    /// The real report of a session as page pictures: the report context is built on the calling (UI) thread, as for Export PDF;
    /// <see cref="ReportRenderer"/> draws the client copy PDF on the thread pool, and its pages become pictures there one at a time
    /// (PDFium, as the document viewer and the designer's Preview tab show a report).
    /// </summary>
    public static async Task<IReadOnlyList<Bitmap>> RenderPages(Sites site, Units unit, TestSession session, ReportLayout layout, CancellationToken ct)
    {
        var context = await ReportContextBuilder.CreateAsync(site, unit, session, layout, ct);
        ct.ThrowIfCancellationRequested();
        return await Task.Run(() =>
        {
            var pdf = ReportRenderer.Render(layout, context, new RenderOptions(ClientCopy: true));
            ct.ThrowIfCancellationRequested();
            var pictures = new List<Bitmap>();
            try
            {
                using var reader = new PdfRenderer(pdf, ShortSide, LongSide);
                for (var i = 0; i < reader.PageCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    pictures.Add(DocumentViewerViewModel.ToBitmap(reader.RenderPage(i)));
                }

                return (IReadOnlyList<Bitmap>)pictures;
            }
            catch
            {
                Release(pictures);
                throw;
            }
        }, ct);
    }
}
