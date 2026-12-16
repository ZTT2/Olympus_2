using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Copy Link in the header (SHL.06): the record link of the site or unit the Site Workspace shows, for Messages or an email. Pasted
/// in the search box (Ctrl+K) it opens the same record, for an account that may see it (<see cref="RecordLinks.Resolve"/>).
/// A scanned unit label's Record today's QC opens the unit's QC (QC.18).
/// </summary>
public partial class HomeViewModel
{
    /// <summary>True while the Site Workspace shows a site or unit.</summary>
    public bool CanCopyLink => CurrentView is SiteWorkspaceViewModel { ShownRecord: not null };

    /// <summary>The Copy Link button's tooltip: what it copies.</summary>
    public string CopyLinkTip => CurrentView is SiteWorkspaceViewModel { ShownRecord: { UnitId: not null } }
        ? "Copy a link to this unit: paste it in the search box (Ctrl+K) to open it"
        : "Copy a link to this site: paste it in the search box (Ctrl+K) to open it";

    /// <summary>The link of the record on screen, or null (no record, or one not given a Uid yet).</summary>
    public string? ShownRecordLink() =>
        CurrentView is SiteWorkspaceViewModel { ShownRecord: { } record } ? RecordLinks.LinkFor(record.SiteId, record.UnitId) : null;

    [RelayCommand]
    private async Task CopyLink(Control? anchor)
    {
        if (ShownRecordLink() is not { } link)
        {
            Services.UserNotices.Warn("Copy link", "This record has no link yet. Try again after the next sync.");
            return;
        }
        var clipboard = (anchor is null ? null : TopLevel.GetTopLevel(anchor)?.Clipboard) ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null) return;
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, link);
        Services.UserNotices.Info("Copy link", "Link copied. Paste it in Messages or an email; the search box opens it.");
    }

    /// <summary>Runs a dialog step after the page just opened is laid out, so its dialog host is there to show it.</summary>
    private static void WhenShown(System.Action step) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(step, Avalonia.Threading.DispatcherPriority.Background);

    /// <summary>Site Groups (Q31), physicists and administrators only.</summary>
    [RelayCommand]
    private void GoToHealthSystems()
    {
        if (CanOpenPhysicistApplications) Open(ApplicationPageNames.HealthSystems, "Site Groups");
    }

    /// <summary>Agreements (Q30, Q92, Q93), physicists and administrators only.</summary>
    [RelayCommand]
    private void GoToServiceAgreements()
    {
        if (CanOpenPhysicistApplications) Open(ApplicationPageNames.ServiceAgreements, "Agreements");
    }

    /// <summary>One client's agreement (a notification, the Site Workspace).</summary>
    internal void OpenServiceAgreement(int agreementId)
    {
        if (!CanOpenPhysicistApplications) return;
        GoToServiceAgreements();
        if (CurrentView is Money.AgreementsViewModel page) page.ShowAgreement(agreementId);
    }

    /// <summary>A site group found with Ctrl+K: the Site Groups page with that group shown. False for any other result.</summary>
    private bool OpenSiteGroup(SearchHit hit)
    {
        if (hit.Kind != SearchHit.SiteGroup) return false;
        if (!CanOpenPhysicistApplications || !MayLeaveCurrentPage(() => OpenSearchHit(hit))) return true;
        GoToHealthSystems();
        if (CurrentView is HealthSystemsViewModel page) page.Show(hit.Id);
        CloseSearch();
        return true;
    }

    /// <summary>
    /// A scanned unit label's Record today's QC (QC.18): a site technologist lands on Daily QC with only that unit's checks and the
    /// cursor in the first value box; staff get the unit's QC tab in the Site Workspace.
    /// </summary>
    internal void OpenUnitQc(int siteId, int unitId)
    {
        if (GlobalConfig.currentUser is { IsDailyQcTechnologist: true })
        {
            Open<DailyQcViewModel>(ApplicationPageNames.DailyQc, DailyQcViewModel.Title, page =>
            {
                page.OpenAllChecks = GoToQualityControl;
                page.FocusUnit(siteId, unitId);
            });
            return;
        }
        if (CanOpenPhysicistApplications) OpenSiteWorkspace(Services.SiteWorkspaceRequest.Unit(siteId, unitId, WorkspaceTabKind.Qc));
    }

    private void FollowCopyLink()
    {
        OnPropertyChanged(nameof(CanCopyLink));
        OnPropertyChanged(nameof(CopyLinkTip));
    }
}
