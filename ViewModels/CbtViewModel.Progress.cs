using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Trainee progress (CBT-09): Mark as Done on each content block (a video watched to 90 % marks itself), "8 of 12 done" with a bar on
/// section rows and library cards, and a "New" pill on blocks someone else added since the account's last visit to the page on this
/// computer. Done marks are kept per account and synced (<see cref="CbtProgress"/>); the last visit is a page choice of this computer
/// (<see cref="CbtViewStore.LoadLastVisit"/>).
/// </summary>
public sealed partial class CbtViewModel
{
    private HashSet<int> _done = [];

    /// <summary>The account's previous visit (what counts as New); null the first time, when nothing is New.</summary>
    private DateTime? _lastVisit;

    /// <summary>Reads the previous visit and records this one (called once, by the constructor).</summary>
    private void StartVisit()
    {
        _lastVisit = CbtViewStore.LoadLastVisit();
        CbtViewStore.SaveLastVisit(DateTime.UtcNow);
    }

    /// <summary>Done, New and the progress counts of the blocks, sections and library cards on screen, from the last read.</summary>
    private void ApplyProgress()
    {
        ApplyKeep();   // CBT.18
        var me = GlobalConfig.currentUser;
        foreach (var item in Items.Concat(Items.SelectMany(i => i.Addenda)))
        {
            item.CanMarkDone = me is not null && item.IsContent;
            item.IsDone = _done.Contains(item.Id);
            item.IsNew = IsNewForMe(item.Node, me);
            if (item.IsSection && Library is { } library)
                (item.ProgressDone, item.ProgressTotal) = CbtProgress.Count(_all, library, item.Id, _done);
        }
        if (me is null) return;
        var cards = Libraries.Select(card =>
        {
            var (done, total) = CbtProgress.Count(_all, card.Library, null, _done);
            return card with { ProgressDone = done, ProgressTotal = total };
        }).ToList();
        Libraries.ReplaceAll(cards);
    }

    /// <summary>A block is New when someone else added it after the account's previous visit (pure, for tests).</summary>
    internal bool IsNewForMe(CbtNode node, User? me) => IsNew(node, _lastVisit, me?.Username);

    /// <summary>Added after <paramref name="lastVisit"/> by someone other than <paramref name="username"/> (pure, for tests).</summary>
    internal static bool IsNew(CbtNode node, DateTime? lastVisit, string? username) =>
        lastVisit is { } since && !node.IsSection && node.CreatedDate is { } created && created.ToUniversalTime() > since
        && !string.Equals(node.CreatedBy, username, StringComparison.OrdinalIgnoreCase);

    /// <summary>Mark as Done / Done: toggles the signed-in account's mark on a content block.</summary>
    [RelayCommand]
    private void ToggleDone(CbtItemViewModel? item)
    {
        if (item is not { IsContent: true }) return;
        SetDone(item, !item.IsDone);
    }

    /// <summary>A video played to 90 % marks itself Done (nothing when it already is).</summary>
    internal void MarkWatched(CbtItemViewModel item)
    {
        if (!item.IsDone) SetDone(item, true);
    }

    private void SetDone(CbtItemViewModel item, bool done)
    {
        if (GlobalConfig.currentUser?.UserId is not { } userId) return;
        if (!Try("Progress", () => CbtProgress.SetDone(userId, item.Id, done), failure: "Your progress could not be saved.")) return;
        if (done) _done.Add(item.Id);
        else _done.Remove(item.Id);
        ApplyProgress();
    }
}
