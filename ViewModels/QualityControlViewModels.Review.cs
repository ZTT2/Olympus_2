using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A technologist's record in a check's history (D305): its review state, and Mark Reviewed or Reject for staff.</summary>
public sealed partial class QcHistoryRow
{
    /// <summary>"Waiting for review", "Reviewed" or "Rejected: note" (DailyQcWords, DQC-06); null for a record staff made.</summary>
    public string? ReviewText => DailyQcWords.Review(Record) is not { } review ? null
        : Record.IsRejected && !string.IsNullOrWhiteSpace(Record.ReviewNote) ? $"{review.Text}: {Record.ReviewNote}"
        : review.Text;

    /// <summary>The review pill's tone: info while waiting, ok once reviewed, bad when rejected.</summary>
    public string ReviewTone => DailyQcWords.Review(Record)?.Tone ?? StatusBadgeCell.Neutral;

    public bool HasReview => Record.ReviewState is not null;
    public bool IsAwaitingReview => Record.IsAwaitingReview;

    /// <summary>Staff review a technologist's record that waits for it.</summary>
    public bool CanReview => _owner?.CanEdit == true && Record.IsAwaitingReview;

    [RelayCommand]
    private void MarkReviewed() => _owner?.ReviewRecord(this, QualityControl.Reviewed);

    [RelayCommand]
    private void Reject() => _owner?.ReviewRecord(this, QualityControl.Rejected);
}

/// <summary>
/// Daily QC for a site technologist's client account (#39, D305): it opens the page for its own sites and records values, which
/// wait for a physicist's review; staff Mark Reviewed or Reject them (with a note) from the check's history.
/// </summary>
public partial class QualityControlViewModel
{
    /// <summary>A client account marked "Can enter Daily QC".</summary>
    public bool IsTechnologist => GlobalConfig.currentUser?.IsDailyQcTechnologist == true;

    /// <summary>Who may record a value: staff, and a technologist for its own sites (the model checks the site).</summary>
    public bool CanRecord => CanEdit || IsTechnologist;

    /// <summary>
    /// The sites the page lists: a site technologist's assigned sites; every site otherwise (staff, and the read-only views of
    /// other accounts, which the sidebar never opens this page for).
    /// </summary>
    private static System.Collections.Generic.IReadOnlySet<int>? VisibleSiteIds() =>
        GlobalConfig.currentUser is { IsDailyQcTechnologist: true } technologist ? ClientAccess.VisibleSiteIds(technologist) : null;

    private bool _decisionDialogRegistered;

    /// <summary>Mark Reviewed (no note needed) or Reject (asks for the note) a technologist's record.</summary>
    internal void ReviewRecord(QcHistoryRow row, string decision)
    {
        if (!row.CanReview) return;
        var unitId = row.Record.UnitId;
        if (decision == QualityControl.Reviewed)
        {
            _ = MarkReviewedAsync(row.Record.Id, unitId);
            return;
        }

        if (!_decisionDialogRegistered)
        {
            Dialog.Register<DecisionNoteView, DecisionNoteViewModel>();
            _decisionDialogRegistered = true;
        }
        Dialog.CreateDialog(new DecisionNoteViewModel(Dialog, "Reject QC Record", "The technologist's value stays in the history, marked Rejected.",
                $"{row.Record.Performed.ToIsoDay()} · {row.Record.Value?.ToString() ?? "no value"} · {row.Record.PerformedBy}", "Reject",
                "Could not reject the record.", note => QualityControl.Review(row.Record.Id, decision, note, System.DateTime.Now)))
            .WithSuccessCallback(closed =>
            {
                NotifyUser("QC", "Record rejected");
                _ = RefreshUnitAsync(unitId);
            })
            .Dismissible()
            .Show();
    }

    /// <summary>Mark Reviewed: the review is written off the UI thread, then only the record's unit is read again (QC-08).</summary>
    private async System.Threading.Tasks.Task MarkReviewedAsync(int recordId, int unitId)
    {
        if (await TryAsync("QC", () => Loader.Heavy(() =>
            {
                QualityControl.Review(recordId, QualityControl.Reviewed, null, System.DateTime.Now);
                return true;
            }), "Record reviewed", "Could not review the record."))
            await RefreshUnitAsync(unitId);
    }

    /// <summary>The page's words: the physicist's terms, or the Daily QC page's plain words for a site technologist (DQC-05).</summary>
    public QcWords Words => QcWords.For(IsTechnologist);

    private bool _requestDialogRegistered;

    /// <summary>The last request this page opened (tests read its prefilled note).</summary>
    internal ClientRequestDialogViewModel? LastRequest { get; private set; }

    /// <summary>
    /// Ask my physicist to set up checks (DQC-09): a technologist on a unit with no checks sends a visit request with the
    /// note prefilled, as on the Daily QC page. Staff keep Add check and Add standard checks.
    /// </summary>
    [RelayCommand]
    private void AskForChecks()
    {
        if (!IsTechnologist || SelectedSite is not { SiteID: { } siteId } site || ShownUnit?.Unit.Unit is not { } unit) return;
        if (!_requestDialogRegistered)
        {
            Dialog.Register<ClientRequestDialogView, ClientRequestDialogViewModel>();
            _requestDialogRegistered = true;
        }
        var request = new ClientRequestDialogViewModel(Dialog, siteId, site.Name ?? string.Empty, null);
        request.Request.Note = $"Please set up daily QC for {Olympus_2.Models.Units.MakeModelLabel(unit)}.";
        LastRequest = request;
        Dialog.CreateDialog(request)
            .WithSuccessCallback(_ => NotifyUser("QC", "Your request was sent to your medical physicist."))
            .Dismissible()
            .Show();
    }
}
