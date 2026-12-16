using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Sign All and Mark Reports Sent on the site visit plan: the tests completed at the site on the visit day, signed or marked
/// sent in one step (<see cref="BulkSign"/>). Physicists and administrators only, as the single actions on the Test Results tab.
/// </summary>
public partial class SiteVisitViewModel
{
    /// <summary>The dialog layer inside the plan, where Sign All's Sign Test and Check Before Signing open over it.</summary>
    public DialogManager InnerDialog { get; } = new();

    /// <summary>Physicists and administrators sign and mark reports sent; clients and trainees see the list only.</summary>
    public bool CanEdit => ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>The tests completed on the visit day that nobody has signed yet and this build can sign.</summary>
    private List<VisitSessionRow> ToSign => DoneToday.Where(r => r.CanSign).ToList();

    public bool CanSignAll => CanEdit && Permissions.Allows(Permission.SignTests) && DoneToday.Any(r => r.CanSign);

    public string SignAllTip => CanSignAll
        ? $"Sign the {ToSign.Count.Plural("test")} completed here today that are not signed yet, with one name and credentials"
        : "Every test completed here today is signed";

    /// <summary>Some test completed today is signed and its report not marked sent.</summary>
    public bool CanMarkReportsSent => CanEdit && DoneToday.Any(r => r.CanMarkSent);

    /// <summary>The sent date Mark Reports Sent records; the visit day to start with.</summary>
    [ObservableProperty] private DateTime? _sentDate;

    /// <summary>Test seam: Sign All's Sign Test while it is open.</summary>
    internal SignTestViewModel? Signer { get; private set; }

    /// <summary>Test seam: Sign All's Check Before Signing while it is open.</summary>
    internal SignCheckViewModel? Check { get; private set; }

    /// <summary>
    /// Sign All: one Sign Test for every unsigned test completed today, then the check before signing of each (one list, by test
    /// session), then every signature. Go back or Cancel signs none.
    /// </summary>
    [RelayCommand]
    private void SignAll()
    {
        if (!CanSignAll) return;
        var rows = ToSign;
        string? by = null, credentials = null;
        var signer = new SignTestViewModel(InnerDialog, "Sign All", $"{rows.Count.Plural("test")} completed at {Site.Name} on {DayText}",
            rows[0].Session.Physicist, (b, c, _) => (by, credentials) = (b, c), confirmsEachLater: true);
        Signer = signer;
        InnerDialog.CreateDialog(signer)
            .WithSuccessCallback(_ => CheckThenSign(rows, by!, credentials!, signer.AsksToConfirm))
            .WithCancelCallback(() =>
            {
                signer.Closed();
                Signer = null;
            })
            .Dismissible()
            .Show();
    }

    /// <summary>
    /// The check before signing of each test session; nothing found signs them all at once, otherwise the combined Check Before
    /// Signing asks Go back or Sign anyway. A session that can't be checked is logged and counts as nothing found, as a single sign.
    /// </summary>
    /// <param name="promisedToAsk">The dialog said that each signature is confirmed: without that, nothing is signed.</param>
    internal void CheckThenSign(IReadOnlyList<VisitSessionRow> rows, string signedBy, string credentials, bool promisedToAsk)
    {
        Signer = null;
        var groups = new List<SignCheckGroup>();
        foreach (var row in rows)
        {
            IReadOnlyList<SignCheckItem> items = Array.Empty<SignCheckItem>();
            Attempt(() => items = SignCheck.ForStored(row.SessionId), "Could not check the test before signing.");
            if (items.Count > 0) groups.Add(new SignCheckGroup(row.Heading, items));
        }

        if (groups.Count == 0)
        {
            _ = SignRows(rows, signedBy, credentials, promisedToAsk);
            return;
        }

        var check = new SignCheckViewModel(InnerDialog, $"{rows.Count.Plural("test")} completed at {Site.Name} on {DayText}", groups,
            () => _ = SignRows(rows, signedBy, credentials, promisedToAsk));
        Check = check;
        InnerDialog.CreateDialog(check).WithCancelCallback(() => Check = null).Dismissible().Show();
    }

    /// <summary>Signs every row (one transaction and audit entry each) and says which ones were not signed, and why.</summary>
    private async Task SignRows(IReadOnlyList<VisitSessionRow> rows, string signedBy, string credentials, bool promisedToAsk)
    {
        Check = null;
        var asks = HelloUnlock.Current.StateFor(GlobalConfig.currentUser) != HelloState.Off;
        if (asks != promisedToAsk)
        {
            Message = asks
                ? "Nothing signed: Windows Hello was turned on meanwhile. Choose Sign All again."
                : "Nothing signed: Windows Hello was turned off meanwhile, so no signature could be confirmed. Choose Sign All again.";
            return;
        }

        if (asks)
        {
            await SignEachWithHello(rows, signedBy, credentials);
            return;
        }

        IReadOnlyList<BulkOutcome> outcomes = Array.Empty<BulkOutcome>();
        if (Attempt(() => outcomes = BulkSign.SignAll(rows.Select(r => r.SessionId), signedBy, credentials), "Could not sign the tests.") is { } failure)
        {
            Message = failure;
            return;
        }

        Message = Describe(outcomes, rows, "Signed", "Not signed");
        AfterChange(outcomes);
    }

    /// <summary>
    /// Sign All of a person with Windows Hello on (Q33): one question and one confirmation for each signature. The first one that is not
    /// confirmed stops the rest.
    /// </summary>
    private async Task SignEachWithHello(IReadOnlyList<VisitSessionRow> rows, string signedBy, string credentials)
    {
        if (GlobalConfig.currentUser is not { } account) return;
        var outcomes = new List<BulkOutcome>();
        string? failure = null;
        var locks = IdleLock.TimesLocked;
        foreach (var row in rows)
        {
            if (await HelloUnlock.Current.ConfirmAsync(account, $"Sign {row.Heading}") != HelloResult.Confirmed
                || !HelloUnlock.IsStillThere(account, locks)) break;
            failure = Attempt(() => outcomes.AddRange(BulkSign.SignAll([row.SessionId], signedBy, credentials, confirmedWith: HelloUnlock.MethodName)),
                "Could not sign the tests.");
            if (failure is not null) break;
        }

        var left = rows.Count - outcomes.Count;
        var parts = new List<string>();
        if (outcomes.Count > 0) parts.Add(Describe(outcomes, rows, "Signed", "Not signed"));
        if (failure is not null) parts.Add(failure);
        else if (left > 0) parts.Add($"{left.Plural("test")} not signed: Windows Hello did not confirm. You can sign each test with your password.");
        Message = string.Join(" ", parts);
        AfterChange(outcomes);
    }

    /// <summary>Mark Reports Sent: records the sent date for every ticked signed test whose report is not marked sent.</summary>
    [RelayCommand]
    private void MarkReportsSent()
    {
        if (!CanMarkReportsSent) return;
        var rows = DoneToday.Where(r => r.CanMarkSent && r.IsChecked).ToList();
        if (rows.Count == 0)
        {
            Message = "Tick the reports to mark as sent.";
            return;
        }

        if (SentDate is not { } date)
        {
            Message = "Enter the date the reports were sent.";
            return;
        }

        IReadOnlyList<BulkOutcome> outcomes = Array.Empty<BulkOutcome>();
        if (Attempt(() => outcomes = BulkSign.MarkSentAll(rows.Select(r => r.SessionId), date), "Could not mark the reports as sent.") is { } failure)
        {
            Message = failure;
            return;
        }

        Message = Describe(outcomes, rows, $"Marked sent on {date.ToIsoDay()}:", "Not marked");
        AfterChange(outcomes);
    }

    private void AfterChange(IReadOnlyList<BulkOutcome> outcomes)
    {
        Reload();
        if (outcomes.Any(o => o.Succeeded)) _changed?.Invoke();
    }

    /// <summary>"Signed 3 tests." or "Signed 2 of 3 tests. Not signed: CT Room 1 · CT (This test is already signed.)".</summary>
    private static string Describe(IReadOnlyList<BulkOutcome> outcomes, IReadOnlyList<VisitSessionRow> rows, string done, string notDone)
    {
        var failed = outcomes.Where(o => !o.Succeeded).ToList();
        if (failed.Count == 0) return $"{done} {outcomes.Count.Plural("test")}.";
        var names = failed.Select(o =>
            $"{rows.FirstOrDefault(r => r.SessionId == o.SessionId)?.Heading ?? o.SessionId.ToString(CultureInfo.InvariantCulture)} " +
            $"({UserMessages.For(o.Error!, "the details are in the log")})");
        return $"{done} {outcomes.Count - failed.Count} of {outcomes.Count.Plural("test")}. {notDone}: {string.Join("; ", names)}";
    }
}

/// <summary>
/// One test completed at the site on the visit day: its unit and result, whether it is signed and its report sent, and the tick
/// Mark Reports Sent reads (ticked to start with when the report can be marked sent).
/// </summary>
public sealed partial class VisitSessionRow : ObservableObject
{
    public VisitSessionRow(Units unit, TestSession session, ReportDelivery? delivery, bool canEdit)
    {
        Unit = unit;
        Session = session;
        Delivery = delivery;
        CanTick = canEdit && CanMarkSent;
        _isChecked = CanTick;
    }

    public Units Unit { get; }
    public TestSession Session { get; }
    public ReportDelivery? Delivery { get; }
    public int SessionId => Session.Id ?? 0;

    /// <summary>The line of the Completed today list.</summary>
    public string Label => $"{ExportService.UnitLabel(Unit)} · {Unit.Modality} · {Session.OverallResult}";

    /// <summary>The unit and test, as Check Before Signing and the outcome message name the test session.</summary>
    public string Heading => $"{ExportService.UnitLabel(Unit)} · {Session.TestType}";

    /// <summary>Not signed, Signed (report not sent), Sent … or Acknowledged ….</summary>
    public string StateText => !Session.IsSigned ? "Not signed"
        : Delivery switch
        {
            null => "Signed, report not sent",
            { AcknowledgedDate: { } a } => $"Acknowledged {a:yyyy-MM-dd}",
            var d => $"Sent {d.SentDate:yyyy-MM-dd}"
        };

    public bool CanSign => !Session.IsSigned && !Session.HasNewerRules;
    public bool CanMarkSent => Session.IsSigned && Delivery is null;

    /// <summary>The tick is shown for a report the account may mark sent; the other rows show a plain check mark.</summary>
    public bool CanTick { get; }
    public bool ShowsCheckMark => !CanTick;

    [ObservableProperty] private bool _isChecked;
}
