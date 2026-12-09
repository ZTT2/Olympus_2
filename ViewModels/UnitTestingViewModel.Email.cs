using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Email Report… on the Test Results tab (glossary: report email): sign when needed, make the PDF, open the email draft, mark sent.</summary>
public partial class UnitTestingViewModel
{
    private ReportEmailSending? _email;

    /// <summary>The steps after the compose dialog (its <c>Launch</c> is replaced by tests).</summary>
    internal ReportEmailSending Email => _email ??= new ReportEmailSending(_dialog, (m, ok) => _notify("Testing", m, ok), Refresh);

    /// <summary>Test seam: the Email Report dialog while it is open.</summary>
    internal ReportEmailViewModel? Composer { get; private set; }

    /// <summary>A signed test, or a completed one this account can sign first (Sign and Email).</summary>
    public bool CanEmailReport => CanManage && SelectedSession is { IsComplete: true } s && (s.IsSigned || (!s.HasNewerRules && ReviewAllowsSigning(s)));

    /// <summary>Opens the Email Report dialog for the selected test; Sign and Email when it is not signed yet.</summary>
    [RelayCommand]
    private void EmailReport(Control? anchor)
    {
        if (!CanEmailReport || SelectedSession is not { Id: { } id } session || _site is null || _unit is null) return;
        var site = _site;
        var unit = _unit;
        List<SiteContact> contacts = [];
        if (Attempt(() => contacts = SiteContacts.ForSite(site.SiteID ?? 0), "Could not read the site's contacts.") is { } failure)
        {
            _notify("Testing", failure, false);
            return;
        }

        var unitLabel = ExportService.UnitLabel(unit);
        var siteName = site.Name.TextOr("Site");
        var request = new ReportEmailRequest(siteName, unitLabel, session.TestDate,
            ReportEmail.Subject(siteName, unitLabel, session.TestDate),
            [new ReportEmailItem(id, $"{unitLabel} · {session.TestType} · {session.TestDate.ToIsoDay()}", TestReportService.DefaultFileName(site, unit, session))],
            contacts, GlobalConfig.currentUser?.DisplayName ?? session.SignedBy ?? session.Physicist, NeedsSigning: !session.IsSigned);
        var compose = new ReportEmailViewModel(_dialog, request);
        Composer = compose;
        _dialog.CreateDialog(compose)
            .WithSuccessCallback(closed =>
            {
                Composer = null;
                if (compose.Result is not { } choice) return;
                if (session.IsSigned) _ = SendReportEmailAsync(anchor, site, unit, id, choice);
                else SignThen(session, () => _ = SendReportEmailAsync(anchor, site, unit, id, choice));
            })
            .WithCancelCallback(() => Composer = null)
            .Dismissible()
            .Show();
    }

    /// <summary>Makes the signed test's PDF (always a client copy: it goes to the site) and opens the email draft with it.</summary>
    internal async Task SendReportEmailAsync(Control? anchor, Sites site, Units unit, int sessionId, ReportEmailChoice choice)
    {
        EmailDraft? draft = null;
        if (!await TryAsync("Testing", async () =>
            {
                var session = TestManager.GetSession(sessionId) ?? throw new InvalidOperationException(TestGone);
                if (!session.IsSigned) throw new InvalidOperationException("Sign the test before emailing its report.");
                var pdf = await TestReportService.GeneratePdfAsync(site, unit, session, new RenderOptions(ClientCopy: true), CancellationToken.None);
                draft = choice.ToDraft([new EmailAttachment(TestReportService.DefaultFileName(site, unit, session), pdf)]);
            }, failure: "Could not create the report.") || draft is null)
            return;

        await Email.OpenAsync(anchor, draft, [sessionId]);
    }
}
