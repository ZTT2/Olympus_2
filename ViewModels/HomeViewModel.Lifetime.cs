using System;
using System.Collections.Generic;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// Page lifetime (FND-06 / P1): pages that are <see cref="IKeptPage"/> are kept between visits (<see cref="KeptPages"/>) and
/// read again in place when shown; every other page is new on each visit, as before.
/// </summary>
public partial class HomeViewModel
{
    /// <summary>The pages kept between visits for the signed-in account.</summary>
    internal KeptPages KeptPages { get; } = new();

    /// <summary>The account a page is kept for: the signed-in one.</summary>
    private static int? PageOwner => GlobalConfig.currentUser?.UserId;

    /// <summary>
    /// The page to show as <paramref name="name"/>: the kept one (read again by <see cref="ShowKeptPage"/>), else a new one from
    /// the page factory, kept when it is <see cref="IKeptPage"/>. <paramref name="kept"/> says which.
    /// </summary>
    private PageViewModel PageFor(ApplicationPageNames name, out bool kept)
    {
        if (KeptPages.Find(name, PageOwner) is { } page)
        {
            kept = true;
            return page;
        }

        kept = false;
        page = _pageFactory.GetPageViewModel(name);
        Release(KeptPages.Keep(name, page, PageOwner));
        return page;
    }

    /// <summary>A kept page is on screen again: it reads its data again in place (its filters, selection and tab stay).</summary>
    private static void ShowKeptPage(PageViewModel page)
    {
        if (page is IKeptPage kept) kept.RefreshOnReturn();
    }

    /// <summary>
    /// Forgets every kept page (each sign-in: nothing of one account is shown to the next). The page on screen is disposed when
    /// the start page replaces it (<see cref="OnCurrentViewChanged"/>), the others now.
    /// </summary>
    public void ForgetKeptPages() => Release(KeptPages.Clear());

    /// <summary>Disposes pages the cache let go of, except the one on screen.</summary>
    private void Release(IReadOnlyList<PageViewModel> pages)
    {
        foreach (var page in pages)
            if (!ReferenceEquals(page, CurrentView) && page is IDisposable disposable) disposable.Dispose();
    }
}
