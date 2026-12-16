using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Archive Site… (Q75): what stays, what stops until the site is restored, what happens to its client accounts, and a reason. The
/// work is <see cref="SiteArchive"/>.
/// </summary>
public sealed partial class ArchiveSiteViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<DateTime> _now;

    public ArchiveSiteViewModel(DialogManager dialog, ArchivePreview preview, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _now = now ?? (() => DateTime.Now);
        Preview = preview;
    }

    public ArchivePreview Preview { get; }

    public string DialogTitle => $"Archive {Preview.Name}?";

    public string Subtitle => "For a client you no longer serve. Nothing is deleted, and you can restore the site at any time.";

    public string KeptText => $"{Preview.Units.Plural("unit")} and {Preview.Tests.Plural("test")} kept"
                              + (Preview.SignedTests > 0 ? $", {Preview.SignedTests.Plural("signed test")} unchanged" : "")
                              + ", with every document, dose report and message.";

    /// <summary>What leaves the lists, one line each; only what the site has.</summary>
    public IReadOnlyList<string> Stops =>
    [
        .. new[]
        {
            (Preview.DueDates, $"Stops {Preview.DueDates.Plural("due date")}"),
            (Preview.PlannedVisits, $"Takes {Preview.PlannedVisits.Plural("planned visit or task", "planned visits and tasks")} off the calendar and boards"),
            (Preview.OpenFollowUps, $"Hides {Preview.OpenFollowUps.Plural("open follow-up")}"),
            (Preview.OpenRequests, $"Hides {Preview.OpenRequests.Plural("open client request")}")
        }.Where(x => x.Item1 > 0).Select(x => x.Item2),
        "Stops its notices, message emails and scheduled sends. A send that comes due while the site is archived is not sent later."
    ];

    /// <summary>Work that is not finished: worth a look before the site leaves the lists.</summary>
    public string? UnfinishedText
    {
        get
        {
            var parts = new List<string>();
            if (Preview.UnbilledVisits > 0) parts.Add(Preview.UnbilledVisits.Plural("visit") + " not billed");
            if (Preview.UnsignedTests > 0) parts.Add(Preview.UnsignedTests.Plural("test") + " not signed");
            if (Preview.Drafts > 0) parts.Add(Preview.Drafts.Plural("test") + " in draft");
            return parts.Count == 0 ? null : $"Not finished: {string.Join(", ", parts)}. They leave your lists too.";
        }
    }

    public bool HasUnfinished => UnfinishedText is not null;

    public bool HasClients => Preview.ClientAccounts.Count > 0;

    public string ClientsTitle => "CLIENT ACCOUNTS";

    public string ClientsText => $"{string.Join(", ", Preview.ClientAccounts)}: {SiteArchive.ClientsText}";

    [ObservableProperty] private string _reason = string.Empty;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Archive()
    {
        ValidationMessage = Attempt(() => SiteArchive.Archive(Preview.SiteId, Reason, _now()), "Could not archive the site. Nothing was changed.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog for a site; <paramref name="done"/> runs after it was archived.</summary>
    public static void Open(DialogManager dialog, Sites site, Action done)
    {
        if (site.SiteID is not { } id) return;
        UnitTabDialogs.Ensure<Views.ArchiveSiteView, ArchiveSiteViewModel>(dialog);
        dialog.CreateDialog(new ArchiveSiteViewModel(dialog, SiteArchive.Preview(id, DateTime.Today))).Dismissible().WithSuccessCallback(_ => done()).Show();
    }
}
