using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The weekly admin digest (ADM.15) at the top of Administration: shown on the first opening of each week until dismissed;
/// Hide Weekly Digest switches it off on this computer (Show Weekly Digest on Maintenance switches it back on).
/// </summary>
public partial class AdminViewModel
{
    public BulkObservableCollection<AdminDigestLine> DigestLines { get; } = new();

    [ObservableProperty] private bool _isDigestVisible;

    /// <summary>"Week of 7 Dec".</summary>
    [ObservableProperty] private string _digestTitle = string.Empty;

    /// <summary>The digest is switched on for this computer (Maintenance tab check box).</summary>
    [ObservableProperty] private bool _isDigestEnabled = true;

    /// <summary>The folder of the digest settings file; tests point it at a folder of their own.</summary>
    internal string? DigestFolder { get; set; }

    private bool _readingDigestSetting, _digestRead;

    /// <summary>The digest read started with the accounts (tests await it).</summary>
    internal Task? DigestLoad { get; private set; }

    /// <summary>Reads the digest when it is due this week (after the accounts are read: it counts the dormant ones).</summary>
    internal async Task LoadDigestAsync()
    {
        var state = AdminDigest.Read(DigestFolder);
        _readingDigestSetting = true;
        IsDigestEnabled = state.Enabled;
        _readingDigestSetting = false;
        var now = DateTime.Now;
        if (!AdminDigest.IsDue(state, now))
        {
            IsDigestVisible = false;
            return;
        }

        var users = Users.ToList();
        var username = GlobalConfig.currentUser?.Username;
        await Loading.RunHeavy("the weekly digest", () => AdminDigest.Read(users, username, now), facts =>
        {
            DigestLines.ReplaceAll(AdminDigest.Lines(facts, now));
            DigestTitle = "Weekly digest · week of " + AdminDigest.WeekOf(now).ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture);
            IsDigestVisible = true;
        });
    }

    /// <summary>Dismiss: hides the digest until next week.</summary>
    [RelayCommand]
    private void DismissDigest()
    {
        IsDigestVisible = false;
        AdminDigest.Write(AdminDigest.Read(DigestFolder) with { DismissedWeek = AdminDigest.WeekOf(DateTime.Now) }, DigestFolder);
    }

    /// <summary>Hide Weekly Digest: switches it off on this computer.</summary>
    [RelayCommand]
    private void HideDigest()
    {
        IsDigestVisible = false;
        IsDigestEnabled = false;
    }

    partial void OnIsDigestEnabledChanged(bool value)
    {
        if (_readingDigestSetting) return;
        if (!AdminDigest.Write(AdminDigest.Read(DigestFolder) with { Enabled = value }, DigestFolder))
            NotifyUser("Weekly digest", "The setting could not be saved.", success: false);
    }
}
