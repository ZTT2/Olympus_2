using System;
using System.Linq;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Opens the expiring link dialog for a signed report (Q87) or a follow-up (Q91), or says why no link can be made.</summary>
public sealed class ExpiringLinkDialogs : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, bool> _say;

    public ExpiringLinkDialogs(DialogManager dialog, Action<string, bool> say)
    {
        (_dialog, _say) = (dialog, say);
        UnitTabDialogs.Ensure<ExpiringLinkView, ExpiringLinkViewModel>(dialog);
    }

    /// <summary>Tests: the calls to the sync service.</summary>
    internal Func<IExpiringLinkCalls?> Calls { get; set; } = ExpiringLinkCalls.Current;

    /// <summary>Tests: the dialog while it is open.</summary>
    internal ExpiringLinkViewModel? Open { get; private set; }

    /// <summary>Makes the subject (the report's PDF takes a moment), then opens the dialog.</summary>
    public async Task StartAsync(Func<Task<ExpiringLinkSubject>> read)
    {
        if (Calls() is not { } calls)
        {
            _say(ExpiringLinkCalls.NoServiceText, false);
            return;
        }

        if (!ExpiringLinkCalls.IsOn)
        {
            _say(ExpiringLinkCalls.OffText, false);
            return;
        }

        ExpiringLinkSubject? subject = null;
        if (await AttemptAsync(async () => subject = await read(), "Could not prepare the link.") is { } failure)
        {
            _say(failure, false);
            return;
        }

        // Not dismissible by a click beside it: the address shows only once.
        Open = new ExpiringLinkViewModel(_dialog, subject!, calls);
        _dialog.CreateDialog(Open).WithSuccessCallback(_ => Open = null).WithCancelCallback(() => Open = null).Show();
    }

    internal const string WaitsForSync = "This test has changes that are not on the sync server yet. Sync now, then make the link again.";

    internal static string UidOf(string table, int id) =>
        Reminders.UidOf(table, id) ?? throw new InvalidOperationException("This record is not on the sync server yet. Sync now, then try again.");

    /// <summary>The change number of a test that the sync service has as it is here; otherwise the link has to wait for a sync.</summary>
    internal static long SyncedSeq(string sessionUid) =>
        ExpiringLinkCalls.SyncedSeq("TestSessions", sessionUid) ?? throw new InvalidOperationException(WaitsForSync);

    /// <summary>A follow-up: the facts of its unit and a first text from the finding, which the physicist edits.</summary>
    public static ExpiringLinkSubject ForFollowUp(ServiceDeskSource source, int issueId)
    {
        var unit = source.Unit;
        string?[] facts = [$"Site: {source.SiteName}", $"Unit: {ExportService.UnitLabel(unit)}", unit.SerialNumber.NullIfBlank() is { } serial ? $"Serial number: {serial}" : null,
            unit.Room.NullIfBlank() is { } room ? $"Room: {room}" : null];
        var problem = string.Join(Environment.NewLine, source.Findings.SelectMany(f => new[] { $"{f.Title}{(f.Found is null ? "" : $": {f.Found}")}." }
            .Concat(f.Readings.Count == 0 ? [] : f.Readings.Select(r => "- " + r).Prepend("Readings:"))));
        return new ExpiringLinkSubject(ExpiringLinks.EngineerFix, UidOf("TestIssues", issueId), $"{ExportService.UnitLabel(unit)} · {source.SiteName}", facts.OfType<string>().ToList(),
            $"Service record: {ExportService.UnitLabel(unit)}{(unit.SerialNumber.NullIfBlank() is { } s ? $", serial {s}" : "")}", Problem: problem.Length > ExpiringLinks.MaxProblemLength ? problem[..ExpiringLinks.MaxProblemLength] : problem);
    }

    /// <summary>A signed, complete test: its client copy is made now, so the person sees the bytes that go out. <paramref name="seq"/> is the version it was made from.</summary>
    internal static ExpiringLinkSubject ForReport(Sites site, Units unit, TestSession session, string uid, long seq, byte[] pdf)
    {
        var label = ExportService.UnitLabel(unit);
        return new ExpiringLinkSubject(ExpiringLinks.Report, uid, $"{label} · {session.TestType} · {session.TestDate.ToIsoDay()}", [],
            ReportEmail.Subject(site.Name.TextOr("Site"), label, session.TestDate), pdf, TestReportService.DefaultFileName(site, unit, session), RecordSeq: seq);
    }
}
