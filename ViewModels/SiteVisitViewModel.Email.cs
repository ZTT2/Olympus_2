using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>
/// Email Reports on the site visit plan (glossary: report email): one email with the ticked signed reports of the day, as one
/// PDF each or as the combined visit report; then "Did you send it?" marks them sent today.
/// </summary>
public partial class SiteVisitViewModel
{
    private ReportEmailSending? _email;

    /// <summary>The steps after the compose dialog (its <c>Launch</c> is replaced by tests).</summary>
    internal ReportEmailSending Email => _email ??= new ReportEmailSending(InnerDialog, (m, _) => Message = m, () =>
    {
        Reload();
        _changed?.Invoke();
    });

    /// <summary>Test seam: the Email Reports dialog while it is open.</summary>
    internal ReportEmailViewModel? Composer { get; private set; }

    /// <summary>Some test completed today is signed and its report not marked sent (the ticks of Mark Reports Sent choose which).</summary>
    public bool CanEmailReports => CanMarkReportsSent;

    /// <summary>Opens the Email Reports dialog for the ticked signed reports of the day.</summary>
    [RelayCommand]
    private void EmailReports(Control? anchor)
    {
        if (!CanEmailReports) return;
        var rows = DoneToday.Where(r => r.CanMarkSent && r.IsChecked).ToList();
        if (rows.Count == 0)
        {
            Message = "Tick the reports to email.";
            return;
        }

        List<SiteContact> contacts = [];
        if (Attempt(() => contacts = SiteContacts.ForSite(Site.SiteID ?? 0), "Could not read the site's contacts.") is { } failure)
        {
            Message = failure;
            return;
        }

        var unitText = rows.Select(r => r.Unit.id).Distinct().Count() == 1 ? ExportService.UnitLabel(rows[0].Unit) : $"{rows.Select(r => r.Unit.id).Distinct().Count()} units";
        var siteName = Site.Name.TextOr("Site");
        var request = new ReportEmailRequest(siteName, unitText, Day,
            rows.Count == 1 ? ReportEmail.Subject(siteName, ExportService.UnitLabel(rows[0].Unit), Day) : ReportEmail.VisitSubject(siteName, Day),
            rows.Select(r => new ReportEmailItem(r.SessionId, $"{r.Heading} · {Day.ToIsoDay()}", TestReportService.DefaultFileName(Site, r.Unit, r.Session))).ToList(),
            contacts, GlobalConfig.currentUser?.DisplayName ?? rows[0].Session.SignedBy,
            CombinedFileName: rows.Count > 1 ? VisitReportFileName : null);
        var compose = new ReportEmailViewModel(InnerDialog, request);
        Composer = compose;
        InnerDialog.CreateDialog(compose)
            .WithSuccessCallback(closed =>
            {
                Composer = null;
                if (compose.Result is { } choice) _ = SendReportsEmailAsync(anchor, rows, choice);
            })
            .WithCancelCallback(() => Composer = null)
            .Dismissible()
            .Show();
    }

    private string VisitReportFileName => $"{GlobalConfig.SafeFileName(Site.Name, "Site")}_site visit_{Day.ToIsoDay()}.pdf";

    /// <summary>Makes the PDFs (client copies) of the rows, one each or the combined visit report, and opens the email draft.</summary>
    internal async Task SendReportsEmailAsync(Control? anchor, IReadOnlyList<VisitSessionRow> rows, ReportEmailChoice choice)
    {
        var attachments = new List<EmailAttachment>();
        if (await AttemptAsync(async () =>
            {
                if (choice.Combined)
                    attachments.Add(new EmailAttachment(VisitReportFileName, await CreateVisitPdfAsync(rows.Select(r => (r.Unit, r.Session)).ToList())));
                else
                    foreach (var row in rows)
                        attachments.Add(new EmailAttachment(TestReportService.DefaultFileName(Site, row.Unit, row.Session),
                            await TestReportService.GeneratePdfAsync(Site, row.Unit, row.Session, new RenderOptions(ClientCopy: true), CancellationToken.None)));
            }, "Could not create the reports.") is { } failure)
        {
            Message = failure;
            return;
        }

        EmailDraft draft;
        try { draft = choice.ToDraft(attachments); }
        catch (InvalidOperationException e)
        {
            Message = e.Message;
            return;
        }

        await Email.OpenAsync(anchor, draft, rows.Select(r => r.SessionId).ToList());
    }
}
