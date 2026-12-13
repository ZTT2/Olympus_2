using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>One row of the batch check's result list: the test session, "ok" or its findings.</summary>
public sealed record BatchCheckRow(string Label, string PagesText, bool IsOk, IReadOnlyList<string> Findings)
{
    /// <summary>The findings as one line each, for the row.</summary>
    public string FindingsText => string.Join(Environment.NewLine, Findings);
}

public sealed partial class PublishTemplateViewModel
{
    /// <summary>Lists the test sessions to check (for tests); null reads the latest Complete test sessions of the template's scope.</summary>
    internal Func<string, IReadOnlyList<BatchCheckSession>>? ListSessions { get; set; }

    /// <summary>Builds a session's report context (for tests); null builds it from the database as the preview does.</summary>
    internal Func<BatchCheckSession, ReportLayout, CancellationToken, Task<ReportContext>>? BuildContext { get; set; }

    /// <summary>Renders a report (for tests); null is the real renderer.</summary>
    internal Func<ReportLayout, ReportContext, RenderOptions, byte[]>? Render { get; set; }

    /// <summary>Reads the page texts of a PDF (for tests); null is the real reader.</summary>
    internal Func<byte[], IReadOnlyList<string>>? PageTexts { get; set; }

    /// <summary>The rows of the last batch check, sessions with findings first.</summary>
    [ObservableProperty] private IReadOnlyList<BatchCheckRow> _checkRows = Array.Empty<BatchCheckRow>();

    /// <summary>"Checked 20 test sessions: 3 with findings", "Checking 4 of 20…", or empty before a check.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCheckSummary))] private string _checkSummary = string.Empty;

    /// <summary>True while the batch check runs.</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CheckSessionsCommand))] private bool _isChecking;

    /// <summary>True when <see cref="CheckSummary"/> has text.</summary>
    public bool HasCheckSummary => CheckSummary.Length > 0;

    /// <summary>The line above the Check button.</summary>
    public string CheckIntro => $"Render the draft for the latest {TemplateBatchCheck.SessionCount} completed test sessions of its scope and list pages that end by themselves, empty blocks, unknown tokens and page-count jumps. It does not stop publishing.";

    /// <summary>
    /// Check on Recent Sessions (RPT.15): renders the client copy of the draft for each of the latest Complete test sessions and lists
    /// the findings, sessions with findings first. Advice only: Publish stays as it is.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCheckSessions))]
    private async Task CheckSessionsAsync()
    {
        if (_layout is not { } layout) return;
        IsChecking = true;
        var problem = await AttemptAsync(async () =>
        {
            var sessions = await ListAsync();
            if (sessions.Count == 0)
            {
                CheckRows = Array.Empty<BatchCheckRow>();
                CheckSummary = "There are no completed test sessions of this scope to check.";
                return;
            }

            CheckSummary = $"Checking 0 of {sessions.Count}…";
            var progress = new Progress<int>(done => { if (IsChecking) CheckSummary = $"Checking {done} of {sessions.Count}…"; });
            var results = await TemplateBatchCheck.RunAsync(layout, sessions, BuildContext ?? BuildFromDatabase, Render, PageTexts, progress);
            CheckRows = RowsOf(results);
            var withFindings = results.Count(r => !r.IsOk);
            CheckSummary = $"Checked {sessions.Count.Plural("test session")}: " + (withFindings == 0 ? "no findings." : $"{withFindings} with findings.");
        }, "The check could not be run.");
        if (problem is not null) CheckSummary = problem;
        IsChecking = false;
    }

    private bool CanCheckSessions() => !IsChecking && _layout is not null;

    /// <summary>The result rows, sessions with findings first, each "ok" or with one line per finding.</summary>
    public static IReadOnlyList<BatchCheckRow> RowsOf(IReadOnlyList<BatchCheckResult> results) =>
        results.OrderBy(r => r.IsOk).Select(r => new BatchCheckRow(r.Label, r.PageCount == 0 ? string.Empty : r.PageCount.Plural("page"),
            r.IsOk, r.Issues.Select(i => i.Text).ToList())).ToList();

    private async Task<IReadOnlyList<BatchCheckSession>> ListAsync()
    {
        if (ListSessions is { } list) return list(_scope);
        return await Task.Run(() => (IReadOnlyList<BatchCheckSession>)ReportPreviewViewModel.ListCompleteSessions(_scope)
            .OrderByDescending(s => s.Date).ThenByDescending(s => s.SessionId)
            .Take(TemplateBatchCheck.SessionCount)
            .Select(s => new BatchCheckSession(s.SessionId, s.Label)).ToList());
    }

    private Task<ReportContext> BuildFromDatabase(BatchCheckSession session, ReportLayout layout, CancellationToken ct) =>
        ReportPreviewViewModel.BuildContextFor(new PreviewSessionChoice(session.SessionId, session.Label, DateTime.MinValue, Kind: ReportKinds.Of(_scope)), layout, ct);
}
