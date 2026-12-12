using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One test session in the preview's session picker: its id, the text shown ("site · unit · date") and its date.</summary>
/// <param name="SessionId">The id of the test session.</param>
/// <param name="Label">The text shown in the picker: site, unit and date, separated by " · ".</param>
/// <param name="Date">The date of the test session (the picker lists the newest first).</param>
/// <param name="SiteId">The site of the session's unit, for Open in Site Workspace; null when the unit has no site.</param>
/// <param name="UnitId">The unit of the session, for Open in Site Workspace; null when not known.</param>
/// <param name="Kind">RPT.18: the template kind when the choice is a dose report (SessionId is its id) or a site (SessionId is the site id) for an annual summary; null for a test session.</param>
public sealed record PreviewSessionChoice(int SessionId, string Label, DateTime Date, int? SiteId = null, int? UnitId = null, string? Kind = null);

/// <summary>
/// The steps of a preview that tests can replace, so a test does not need a database or a real PDF for every case. A null member means
/// the real step: the Complete test sessions of the database, <see cref="ReportContextBuilder"/>, <see cref="ReportRenderer"/>,
/// <see cref="PdfText"/> and the document viewer.
/// </summary>
public sealed record ReportPreviewSeams
{
    /// <summary>
    /// Lists the Complete test sessions of a template scope (a modality, or "Any"), in any order. A replacement runs where it is
    /// called (so a test sees the list at once); the real step reads the database on the thread pool (RPT-04).
    /// </summary>
    public Func<string, IReadOnlyList<PreviewSessionChoice>>? ListSessions { get; init; }

    /// <summary>
    /// Builds the report context of a test session for a layout (called on the UI thread). The real step does its reads on the
    /// thread pool and typesets only the formula pictures on the UI thread (<see cref="ReportContextBuilder.CreateInBackgroundAsync"/>).
    /// </summary>
    public Func<PreviewSessionChoice, ReportLayout, CancellationToken, Task<ReportContext>>? BuildContext { get; init; }

    /// <summary>Renders a layout to PDF bytes (called off the UI thread by the view model's default; a replacement may do as it likes).</summary>
    public Func<ReportLayout, ReportContext, RenderOptions, CancellationToken, Task<byte[]>>? Render { get; init; }

    /// <summary>Gives the text of each page of a PDF, for the page-break markers.</summary>
    public Func<byte[], IReadOnlyList<string>>? PageTexts { get; init; }

    /// <summary>Makes the document viewer for a preview file; a replacement may return null (no viewer).</summary>
    public Func<string, DocumentViewerViewModel?>? CreateViewer { get; init; }
}

/// <summary>
/// The Preview pane of the report designer: Refresh Preview renders the real PDF of the open template draft for the chosen Complete test
/// session (a client copy by default) and shows it in the document viewer. The test sessions are listed and the report context is built
/// on the thread pool (RPT-04, RPT-05; only formula pictures are typeset on the UI thread), the render runs there too, and a
/// <see cref="LatestOnly{T}"/> makes sure a slow render never replaces a newer one. It also gives the canvas the page map of the last
/// render (the page-break markers) and the sample facts of the chosen test session (the block summaries). A preview that fails shows its
/// message in <see cref="Error"/>; nothing here throws to the UI. It holds no Avalonia control type. The session picker's search, the last
/// used session and the hand-off to the Site Workspace are in ReportPreviewViewModel.Sessions.cs.
/// </summary>
public sealed partial class ReportPreviewViewModel : ViewModelBase, IDisposable
{
    private const int MaxSessions = 200;
    private const string PreviewFolder = "ReportPreview";

    private readonly ILayoutHost _host;
    private readonly string _scope;
    private readonly Func<string, Task<IReadOnlyList<PreviewSessionChoice>>> _listSessions;
    private readonly Func<PreviewSessionChoice, ReportLayout, CancellationToken, Task<ReportContext>> _buildContext;
    private readonly Func<ReportLayout, ReportContext, RenderOptions, CancellationToken, Task<byte[]>> _render;
    private readonly Func<byte[], IReadOnlyList<string>> _pageTexts;
    private readonly Func<string, DocumentViewerViewModel?> _createViewer;
    private readonly LatestOnly<PreviewOutcome> _latest = new();
    private readonly LatestOnly<SampleFacts?> _factsLatest = new();
    private bool _disposed;
    private DocumentViewerViewModel? _viewer;
    private double _zoom = 100;
    private double _viewportWidth;
    private PageMap? _pageMap;
    private SampleFacts? _facts;
    private string? _previewPdf;
    private bool _isBusy;
    private bool _markersStale;
    private string _error = string.Empty;
    private bool _clientCopy = true;
    private PreviewSessionChoice? _selectedSession;

    /// <summary>What one render produced (or why it did not).</summary>
    private sealed record PreviewOutcome(string? Path, PageMap? Map, SampleFacts? Facts, ReportLayout Layout, string? Error);

    /// <summary>Creates the preview for an open template draft.</summary>
    /// <param name="host">The open draft: its layout is what is rendered, and its changes make the page-break markers stale.</param>
    /// <param name="scope">The scope of the template: a modality, or "Any". The session picker lists Complete test sessions of that modality (any modality for "Any").</param>
    /// <param name="seams">Replacement steps for tests; null (or a null member) means the real step.</param>
    public ReportPreviewViewModel(ILayoutHost host, string scope, ReportPreviewSeams? seams = null)
    {
        _host = host;
        _scope = scope.TextOr("Any");
        _listSessions = seams?.ListSessions is { } list
            ? s => Task.FromResult(list(s))
            : s => Task.Run(() => ListCompleteSessions(s));
        _buildContext = seams?.BuildContext ?? BuildContextFor;
        _render = seams?.Render ?? ((layout, context, options, ct) => Task.Run(() => ReportRenderer.Render(layout, context, options), ct));
        _pageTexts = seams?.PageTexts ?? PdfText.PageTexts;
        _createViewer = seams?.CreateViewer ?? (path => new DocumentViewerViewModel(new DialogManager(), "Report preview", path, ownsTemporaryFile: true));
        RefreshPreviewCommand = new AsyncRelayCommand(RefreshAsync, () => SelectedSession is not null,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        _host.PropertyChanged += OnHostChanged;
        ReloadSessions();
    }

    /// <summary>The Complete test sessions of the template's scope, newest first, each shown as "site · unit · date".</summary>
    public BulkObservableCollection<PreviewSessionChoice> Sessions { get; } = new();

    /// <summary>The chosen test session; null when there is none. Choosing one reads its facts, so the canvas summaries show without a render.</summary>
    public PreviewSessionChoice? SelectedSession
    {
        get => _selectedSession;
        set
        {
            // While the search replaces the picker's list, the picker clears its choice for a moment: keep the chosen session.
            if (value is null && _replacingSessions) return;
            if (!SetProperty(ref _selectedSession, value)) return;
            RefreshPreviewCommand.NotifyCanExecuteChanged();
            OnSessionChosen();
            FactsTask = LoadFactsAsync(value);
        }
    }

    /// <summary>True to render a client copy (blocks tagged Internal left out); on by default.</summary>
    public bool ClientCopy
    {
        get => _clientCopy;
        set => SetProperty(ref _clientCopy, value);
    }

    /// <summary>Refresh Preview: renders the real PDF for the chosen test session. Disabled while no test session is chosen.</summary>
    public IAsyncRelayCommand RefreshPreviewCommand { get; }

    /// <summary>True while a preview is being made.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>Why the last preview failed; empty when it did not.</summary>
    public string Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    /// <summary>True when <see cref="Error"/> has text.</summary>
    public bool HasError => _error.Length > 0;

    /// <summary>The path of the temporary PDF of the last preview; null before the first one. Older preview files are deleted.</summary>
    public string? PreviewPdf
    {
        get => _previewPdf;
        private set => SetProperty(ref _previewPdf, value);
    }

    /// <summary>The document viewer showing <see cref="PreviewPdf"/>; null before the first preview.</summary>
    public DocumentViewerViewModel? Viewer
    {
        get => _viewer;
        private set
        {
            if (SetProperty(ref _viewer, value)) OnPropertyChanged(nameof(HasViewer));
        }
    }

    /// <summary>True when there is a preview to show.</summary>
    public bool HasViewer => _viewer is not null;

    /// <summary>
    /// The zoom of the preview page in percent. It belongs to the pane, not to one rendering: Refresh Preview makes a new viewer and
    /// gives it this zoom, so the page does not jump back to 100 % after every refresh.
    /// </summary>
    public double Zoom
    {
        get => _viewer?.Zoom ?? _zoom;
        set
        {
            _zoom = value;
            if (_viewer is not null) _viewer.Zoom = value;
        }
    }

    /// <summary>The width of the pane's page area (the pane sets it); the toolbar's Fit Width fills it, in this preview and the next.</summary>
    public double ViewportWidth
    {
        get => _viewportWidth;
        set
        {
            _viewportWidth = value;
            if (_viewer is not null) _viewer.ViewportWidth = value;
        }
    }

    /// <summary>Which page each top-level body block starts on in the last preview (the page-break markers); null before the first preview.</summary>
    public PageMap? PageMap
    {
        get => _pageMap;
        private set => SetProperty(ref _pageMap, value);
    }

    /// <summary>The facts of the chosen test session that the canvas summaries quote; null when no test session is chosen or its facts could not be read.</summary>
    public SampleFacts? Facts
    {
        get => _facts;
        private set => SetProperty(ref _facts, value);
    }

    /// <summary>True when the draft has changed since the last preview, so its page-break markers no longer match (the canvas greys them).</summary>
    public bool MarkersStale
    {
        get => _markersStale;
        private set => SetProperty(ref _markersStale, value);
    }

    /// <summary>The facts load started by the last choice of a test session (completed when none has started).</summary>
    public Task FactsTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Lists the test sessions again (the database is read on the thread pool; <see cref="SessionsTask"/> completes when the list is in),
    /// keeping the chosen one when it is still listed, otherwise choosing the last used one, otherwise the newest.
    /// </summary>
    public void ReloadSessions() => SessionsTask = ReloadSessionsAsync();

    private async Task ReloadSessionsAsync()
    {
        IsLoadingSessions = true;
        IReadOnlyList<PreviewSessionChoice> found = Array.Empty<PreviewSessionChoice>();
        var problem = await AttemptAsync(async () => found = await _listSessions(_scope), "The test sessions could not be listed.");
        if (_disposed) return;
        IsLoadingSessions = false;
        if (problem is not null)
        {
            found = Array.Empty<PreviewSessionChoice>();
            Error = problem;
        }

        TakeSessions(found.OrderByDescending(s => s.Date).ThenByDescending(s => s.SessionId).Take(MaxSessions));
    }

    /// <summary>
    /// Makes the preview: builds the context (reads on the thread pool), renders on the thread pool with the client copy choice and the page-break anchors,
    /// reads the page map and facts, and shows the PDF. When another refresh starts meanwhile, this one's result is dropped.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (_disposed || SelectedSession is not { } choice) return;

        var layout = _host.Layout;
        var options = new RenderOptions(ClientCopy, Anchors: true);
        IsBusy = true;
        Error = string.Empty;

        var (isCurrent, outcome) = await _latest.Run(async ct =>
        {
            PreviewOutcome? made = null;
            var problem = await AttemptAsync(async () =>
            {
                try
                {
                    var context = await _buildContext(choice, layout, ct);
                    ct.ThrowIfCancellationRequested();
                    var bytes = await _render(layout, context, options, ct);
                    ct.ThrowIfCancellationRequested();
                    var (map, file) = await Task.Run(() => (ReadPageMap(bytes, layout), WritePreviewFile(bytes)), ct);
                    made = new PreviewOutcome(file, map, FactsFrom(context), layout, null);
                }
                catch (OperationCanceledException)
                {
                    // A newer refresh (or closing) took over: nothing to show and nothing to report.
                }
            }, "The preview could not be made.");
            return made ?? new PreviewOutcome(null, null, null, layout, problem);
        });

        if (_disposed || !isCurrent)
        {
            DeleteFile(outcome.Path);   // a newer refresh (or closing) took over: this render's file is not wanted
            return;
        }

        IsBusy = false;
        if (outcome.Error is not null)
        {
            Error = outcome.Error;
            return;
        }

        if (outcome.Path is null) return;

        var oldViewer = Viewer;
        var oldPath = PreviewPdf;
        PreviewPdf = outcome.Path;
        PageMap = outcome.Map;
        Facts = outcome.Facts ?? Facts;
        MarkersStale = !ReferenceEquals(_host.Layout, outcome.Layout);
        IsOutOfDate = MarkersStale;
        LastUsedSessionId = choice.SessionId;

        if (oldViewer is not null) _zoom = oldViewer.Zoom;
        var viewer = CreateViewerSafely(outcome.Path);
        if (viewer is not null)
        {
            viewer.Zoom = _zoom;
            viewer.ViewportWidth = _viewportWidth;
        }
        Viewer = viewer;
        if (viewer is not null) _ = viewer.LoadAsync();

        oldViewer?.Dispose();
        if (oldPath is not null && oldPath != outcome.Path) DeleteFile(oldPath);
    }

    /// <summary>Deletes the temporary preview file and stops following the draft.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _host.PropertyChanged -= OnHostChanged;
        _latest.Cancel();
        _factsLatest.Cancel();
        var path = PreviewPdf;
        Viewer?.Dispose();
        Viewer = null;
        DeleteFile(path);
        PreviewPdf = null;
    }

    // ---- following the draft and the chosen test session ----

    private void OnHostChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ILayoutHost.Layout) or null or "")) return;
        if (PageMap is not null) MarkersStale = true;
        if (PreviewPdf is not null) IsOutOfDate = true;
    }

    private async Task LoadFactsAsync(PreviewSessionChoice? choice)
    {
        if (choice is null)
        {
            Facts = null;
            return;
        }

        var (isCurrent, facts) = await _factsLatest.Run(async ct =>
        {
            SampleFacts? read = null;
            await AttemptAsync(async () =>
            {
                try
                {
                    var context = await _buildContext(choice, FactsLayout(), ct);
                    read = FactsFrom(context);
                }
                catch (OperationCanceledException)
                {
                    // A newer choice took over.
                }
            }, "The facts of the test session could not be read.");
            return read;
        });
        if (isCurrent && !_disposed) Facts = facts;
    }

    /// <summary>A layout holding just the blocks whose counts the summaries quote, so reading the facts builds only those parts of the context.</summary>
    private static ReportLayout FactsLayout()
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "keyImages", Id = "b1", Props = new JsonObject() });
        layout.Body.Add(new ReportBlock { Type = "followUps", Id = "b2", Props = new JsonObject() });
        return layout;
    }

    // ---- facts ----

    /// <summary>
    /// The facts the canvas summaries quote, read from a report context: the number of tests and failed tests, the readings (entered values,
    /// not counting targets), key images, test equipment items and follow-ups (and how many are open), the site name, the unit label,
    /// the physicist, the overall result as written and the test date.
    /// </summary>
    public static SampleFacts FactsFrom(ReportContext context)
    {
        var session = context.Session;
        var readings = session.Results.Sum(r =>
            r.Inputs.Count(kv => !string.IsNullOrWhiteSpace(kv.Value) && !kv.Key.EndsWith(":target", StringComparison.Ordinal)));
        return new SampleFacts(
            TestCount: session.Results.Count,
            FailedCount: session.Results.Count(r => r.Status == TestStatus.Fail),
            ReadingCount: readings,
            KeyImageCount: context.KeyImages.Count,
            InstrumentCount: session.Instruments.Count,
            FollowUpCount: context.FollowUps.Count,
            OpenFollowUpCount: context.FollowUps.Count(f => f.IsOpen),
            SiteName: context.Site.Name,
            UnitLabel: ExportService.UnitLabel(context.Unit),
            PhysicistName: session.Physicist,
            ResultText: session.OverallResult,
            SessionDate: session.TestDate);
    }

    // ---- files and viewer ----

    /// <summary>The page map of a rendered PDF; null (no markers, the preview still shows) when the page texts cannot be read.</summary>
    private PageMap? ReadPageMap(byte[] pdf, ReportLayout layout)
    {
        PageMap? map = null;
        Attempt(() => map = Services.Reporting.PageMap.From(_pageTexts(pdf), layout),
            "The page texts of the report preview could not be read; the page-break markers are left out.");
        return map;
    }

    private static string WritePreviewFile(byte[] bytes)
    {
        var folder = Path.Combine(Path.GetTempPath(), "Olympus", PreviewFolder);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "preview-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(file, bytes);
        return file;
    }

    private static void DeleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException e)
        {
            LogService.Warn($"Could not remove the temporary report preview {path}", e);
        }
        catch (UnauthorizedAccessException e)
        {
            LogService.Warn($"Could not remove the temporary report preview {path}", e);
        }
    }

    private DocumentViewerViewModel? CreateViewerSafely(string path)
    {
        DocumentViewerViewModel? viewer = null;
        var problem = Attempt(() => viewer = _createViewer(path), "The preview could not be shown in the viewer.");
        if (problem is not null) Error = problem;
        return viewer;
    }

    // ---- the real steps ----

    /// <summary>The Complete test sessions of a scope (any modality for "Any"), newest first, up to a limit.</summary>
    internal static IReadOnlyList<PreviewSessionChoice> ListCompleteSessions(string scope)
    {
        if (ReportKinds.IsKind(scope)) return ListDocuments(scope);
        var any = string.Equals(scope, "Any", StringComparison.OrdinalIgnoreCase);
        var sql = """
                  SELECT s.ID, s.TestDate, st.SiteName, u.Make, u.Model, u.Modality, st.ID, u.ID
                  FROM TestSessions s
                  JOIN Units u ON u.ID = s.UnitID
                  LEFT JOIN Sites st ON st.ID = CAST(u.SiteID AS INTEGER)
                  WHERE s.Status = 'Complete'
                  """ + (any ? "" : " AND s.UnitType = $m COLLATE NOCASE") + $" ORDER BY s.TestDate DESC, s.ID DESC LIMIT {MaxSessions}";
        var rows = any
            ? Db.Query(sql, ReadChoice)
            : Db.Query(sql, ReadChoice, ("$m", scope));
        return rows;
    }

    private static PreviewSessionChoice ReadChoice(Microsoft.Data.Sqlite.SqliteDataReader r)
    {
        var date = r.Date(1) ?? DateTime.MinValue;
        var unit = new Units { Make = r.Str(3), Model = r.Str(4), Modality = r.Str(5) };
        var site = string.IsNullOrWhiteSpace(r.Str(2)) ? "No site" : r.Str(2)!;
        return new PreviewSessionChoice(r.Int(0) ?? 0,
            $"{site} · {ExportService.UnitLabel(unit)} · {date.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)}", date,
            SiteId: r.Int(6), UnitId: r.Int(7));
    }

    internal static async Task<ReportContext> BuildContextFor(PreviewSessionChoice choice, ReportLayout layout, CancellationToken ct)
    {
        if (choice.Kind is { } kind) return await BuildDocumentContext(kind, choice.SessionId, ct);
        var (site, unit, session) = await Task.Run(() =>
        {
            var found = TestManager.GetSession(choice.SessionId)
                        ?? throw new InvalidOperationException("The test session could not be found.");
            var itsUnit = EquipmentManager.GetUnit(found.UnitId)
                          ?? throw new InvalidOperationException("The unit of the test session could not be found.");
            var itsSite = itsUnit.SiteID is { } siteId ? EquipmentManager.GetSite(siteId) : null;
            return (itsSite, itsUnit, found);
        }, ct);
        return await ReportContextBuilder.CreateInBackgroundAsync(site ?? new Sites(), unit, session, layout, ct);
    }
}
