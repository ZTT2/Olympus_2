using System;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A page popped out into a page window (Pop out, Ctrl+Shift+O): a copy of the page from the page factory, its title, and its own
/// Views menu. The page brings its own dialog and toast hosts. <see cref="Close"/> (the window closing) keeps the page's filters
/// for the account that popped it out and disposes the page.
/// </summary>
public sealed class PageWindowViewModel
{
    private readonly int? _userId;

    public PageWindowViewModel(PageViewModel page, ApplicationPageNames pageName, string title, int? userId)
    {
        Page = page ?? throw new ArgumentNullException(nameof(page));
        PageName = pageName;
        Title = title;
        _userId = userId;
        ListViews.Attach(page);
    }

    public PageViewModel Page { get; }

    public ApplicationPageNames PageName { get; }

    /// <summary>The page's route ("Dashboard"): the window gives the page its hue (colour coding), as the main window does.</summary>
    public string Route => PageName.ToString();

    /// <summary>The page's name, as the main window's header shows it.</summary>
    public string Title { get; }

    /// <summary>The window's title: "Follow-ups · Olympus".</summary>
    public string WindowTitle => $"{Title} · Olympus";

    /// <summary>The window header's Views menu (saved views of this copy of the page).</summary>
    public SavedViewsViewModel ListViews { get; } = new();

    public bool IsClosed { get; private set; }

    /// <summary>The window closed: the filters are kept, then the page is disposed. Once.</summary>
    public void Close()
    {
        if (IsClosed) return;
        IsClosed = true;
        ListViewMemory.Remember(Page, _userId);
        if (Page is IDisposable disposable) disposable.Dispose();
    }
}
