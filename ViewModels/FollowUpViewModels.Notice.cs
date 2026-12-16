using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Draft the client notice (FUP.02, the letters block LetterDrafts) and the site's open-items PDF (FUP.09). The notice is drafted in
// the sheet from the unit, the failed result and the clinical impact; the user changes the text if needed, then copies it (and
// marks the site told), opens it in the mail app as an unsent draft, or saves it as a PDF letter. Olympus never sends it.
public partial class FollowUpsViewModel
{
    private LetterDraft? _notice;

    /// <summary>The notice is drafted and shown in the sheet.</summary>
    [ObservableProperty] private bool _isNoticeOpen;

    /// <summary>The notice's text, as the user may change it.</summary>
    [ObservableProperty] private string? _noticeText;

    [ObservableProperty] private string _noticeTo = string.Empty;

    [ObservableProperty] private string _noticeSubject = string.Empty;

    /// <summary>A notice can be drafted: the user may edit and the follow-up is open.</summary>
    public bool CanDraftNotice => CanChange;

    /// <summary>Tests: replaces opening the mail app (the draft's path is kept in <see cref="LastNoticeDraftPath"/>).</summary>
    internal Func<Control?, string, Task<bool>>? LaunchMail { get; set; }

    internal string? LastNoticeDraftPath { get; private set; }

    private void ResetNotice()
    {
        _notice = null;
        IsNoticeOpen = false;
        NoticeText = null;
        NoticeTo = string.Empty;
        NoticeSubject = string.Empty;
        OnPropertyChanged(nameof(CanDraftNotice));
    }

    /// <summary>The notice as it is on screen (the subject and text as the user changed them).</summary>
    private LetterDraft? CurrentNotice => _notice is { } n && NoticeText is { } body ? n with { Subject = NoticeSubject, Body = body } : null;

    /// <summary>*Draft Notice*: drafts the notice to the site from the failed result (read off the UI thread).</summary>
    [RelayCommand]
    private async Task DraftNotice()
    {
        if (!CanChange || Selected is not { } row) return;
        var input = (Id: row.Issue.Id, Site: row.SiteId, SiteName: row.SiteText, Unit: row.UnitText, TestId: row.Issue.TestId, Test: row.Issue.TestName,
            Modality: row.Unit?.Modality, Severity, Opened: row.Issue.OpenedDate, Impact: ClinicalImpact, Note: ImpactNote);
        LetterDraft? notice = null;
        var failure = await AttemptAsync(async () => notice = await Loader.Heavy(() =>
        {
            var contact = input.Site is { } siteId ? ContactNotices.RecipientsFor(SiteContacts.ForSite(siteId), ContactNotices.FollowUps).FirstOrDefault() : null;
            return FollowUpNotices.Build(new FollowUpNoticeInput(input.SiteName, contact?.Name, contact?.Email, input.Unit, input.Test,
                input.Severity, TestIssues.ResultFacts(input.Id), input.Opened, input.Impact, input.Note,
                // A failed shielding barrier states its shortfall and remedy (SHD.11), else the standard finding's recommendation.
                TestIssues.VerificationShortfall(input.Id) ?? FollowUpNotices.RecommendationFor(input.TestId, input.Test, input.Modality),
                GlobalConfig.currentUser?.DisplayName));
        }), "Could not draft the notice.");
        if (failure is not null)
        {
            NotifyUser("Follow-ups", failure, success: false);
            return;
        }

        if (notice is null || Selected?.Issue.Id != input.Id) return;
        _notice = notice;
        NoticeTo = notice.ToLine;
        NoticeSubject = notice.Subject;
        NoticeText = notice.Body;
        IsNoticeOpen = true;
    }

    /// <summary>*Close* on the notice: hides it (the draft is dropped).</summary>
    [RelayCommand]
    private void CloseNotice() => ResetNotice();

    /// <summary>*Copy and Mark Told*: copies subject and text to the clipboard, then marks the site told today (with Undo).</summary>
    [RelayCommand]
    private async Task CopyNotice(Control? anchor)
    {
        if (CurrentNotice is not { } notice) return;
        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null)
        {
            NotifyUser("Follow-ups", "Could not reach the clipboard.", success: false);
            return;
        }

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, LetterDrafts.CopyText(notice));
        if (CanMarkSiteTold && Selected?.IsSiteNotTold == true) await MarkSiteTold();
        else NotifyUser("Follow-ups", "Notice copied");
    }

    /// <summary>*Open in Mail App*: an unsent email draft with the subject and text; the user sends it from the mail app.</summary>
    [RelayCommand]
    private async Task OpenNoticeInMail(Control? anchor)
    {
        if (CurrentNotice is not { } notice) return;
        string? path = null;
        if (Attempt(() => path = EmailDraftFile.Write(LetterDrafts.ToEmail(notice)), "Could not write the email.") is { } failure)
        {
            NotifyUser("Follow-ups", failure, success: false);
            return;
        }

        LastNoticeDraftPath = path;
        if (!await LauncherService.OpenEmailDraftAsync(anchor, path!, LaunchMail))
            NotifyUser("Follow-ups", $"Could not open the mail app. The email is saved as {path}: open it from there.", success: false);
    }

    /// <summary>*Save PDF…*: the notice as a letter on the practice letterhead.</summary>
    [RelayCommand]
    private async Task SaveNoticePdf(Control? anchor)
    {
        if (CurrentNotice is not { } notice || Selected is not { } row) return;
        await TryAsync("Follow-ups", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save Notice", LetterDrafts.FileName("Notice", DateTime.Today, row.SiteText, row.UnitText),
                ExportService.PdfFile, () => Task.Run(() => LetterDrafts.Pdf(notice, DateTime.Today, PracticeBrandManager.LoadLetterhead())));
            if (saved is not null) NotifyUser("Follow-ups", $"Saved {saved}");
        }, failure: "Could not save the notice.");
    }

    // ------------------------------------------------------------------ Open-items PDF of a site (FUP.09)

    /// <summary>Schedule This List… (the page menu): the follow-ups with the filters that are on, emailed as a PDF or CSV on a schedule.</summary>
    [RelayCommand]
    private void ScheduleList()
    {
        var list = new Models.Lists.ListSnapshot("Open follow-ups", [], []) { Filters = FiltersInWords(), NamesFilters = true };
        if (ScheduleExportViewModel.OpenForList(Dialog, list) is { } problem) NotifyUser("Schedule this list", problem, false);
    }

    /// <summary>The site the open-items PDF is for: the scope chip's site, else the selected follow-up's.</summary>
    private int? ReportSiteId => SelectedSite?.SiteId ?? Selected?.SiteId;

    /// <summary>*Site PDF…*: the open follow-ups of the site (scope chip or selected row) as a PDF grouped by severity.</summary>
    [RelayCommand]
    private async Task ExportSitePdf(Control? anchor)
    {
        if (ReportSiteId is not { } siteId)
        {
            NotifyUser("Export", "Choose a site in the site box (or select one of its follow-ups) first.", success: false);
            return;
        }

        var rows = _all.Where(r => r.Issue.IsOpen && r.SiteKey == siteId).ToList();
        var siteName = rows.FirstOrDefault()?.SiteText ?? SelectedSite?.Label ?? "Site";
        var items = rows.Select(r => new FollowUpSiteItem(r.Issue.Severity, r.Issue.TestName, r.UnitText, r.Issue.OpenedDate.ToLocalTime(), r.DaysOpen,
            r.Status, r.Issue.NotifiedDate, r.DueDate, r.HasImpact ? r.ImpactText : null)).ToList();
        await TryAsync("Export", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save Open Follow-ups", FollowUpSiteReport.FileName(siteName, DateTime.Today), ExportService.PdfFile,
                () => Task.Run(() => FollowUpSiteReport.GeneratePdf(new FollowUpSiteReportData(siteName, items, DateTime.Now)
                    { Letterhead = PracticeBrandManager.LoadLetterhead() })));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not save the open follow-ups.");
    }
}
