using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Copy Link in the header (SHL.06): the record link of the site or unit the Site Workspace shows, for Messages or an email. Pasted
/// in the search box (Ctrl+K) it opens the same record, for an account that may see it (<see cref="RecordLinks.Resolve"/>).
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

    private void FollowCopyLink()
    {
        OnPropertyChanged(nameof(CanCopyLink));
        OnPropertyChanged(nameof(CopyLinkTip));
    }
}
