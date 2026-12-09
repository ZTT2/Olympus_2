using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>A tab whose content is read when it is first opened (<see cref="LazyTab{T}"/>), as <see cref="LazyTabs"/> drives it.</summary>
public interface ILazyTab
{
    /// <summary>The content has been read and shown at least once (until then the view shows a skeleton, never an empty list or 0).</summary>
    bool IsLoaded { get; }

    /// <summary>Reads the content unless it is already read and not marked stale. Never throws.</summary>
    Task EnsureLoadedAsync();

    /// <summary>Marks the content stale: the next <see cref="EnsureLoadedAsync"/> reads it again (what is shown stays meanwhile).</summary>
    void Invalidate();
}

/// <summary>
/// One tab's content, read once: the first time the tab is opened, on the thread pool (<see cref="LoadState.RunHeavy{T}"/>),
/// then applied on the UI thread; again only after <see cref="Invalidate"/> (page lifetime, FND-06 / P2). A failed read shows
/// in the page's <c>LoadErrorBanner</c> through the page's <see cref="LoadState"/> and Retry reads it again.
/// </summary>
/// <remarks>
/// <c>read</c> runs off the UI thread: it reads the database and returns plain data, and must not touch the page's
/// collections or properties. <c>apply</c> fills them. Like <see cref="LoadState.Run{T}"/>, both may run again on Retry, so
/// they read anything that can change meanwhile (the selection to restore) when they run.
/// </remarks>
public sealed partial class LazyTab<T> : ObservableObject, ILazyTab
{
    private readonly LoadState _loading;
    private readonly string _what;
    private readonly Func<T> _read;
    private readonly Action<T> _apply;
    private Task? _pending;
    private bool _stale;

    /// <param name="loading">The page's <see cref="ViewModelBase.Loading"/>.</param>
    /// <param name="what">A noun phrase for the error message ("the site's documents"); unique on the page.</param>
    public LazyTab(LoadState loading, string what, Func<T> read, Action<T> apply)
    {
        _loading = loading ?? throw new ArgumentNullException(nameof(loading));
        _what = what ?? throw new ArgumentNullException(nameof(what));
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
    }

    /// <inheritdoc />
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSkeleton))]
    private bool _isLoaded;

    /// <summary>A read is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSkeleton))]
    private bool _isReading;

    /// <summary>Skeleton rows instead of content: the first read has not finished (a later read keeps the content shown).</summary>
    public bool ShowsSkeleton => !IsLoaded;

    /// <inheritdoc />
    public Task EnsureLoadedAsync()
    {
        if (_stale) return ReloadAsync();
        if (_pending is { IsCompleted: false } running) return running;
        return IsLoaded ? Task.CompletedTask : ReloadAsync();
    }

    /// <summary>Reads the content now, whether or not it was read before (a running read is superseded: its result is dropped).</summary>
    public Task ReloadAsync()
    {
        _stale = false;
        _reads++;
        IsReading = true;
        _pending = Run();
        return _pending;
    }

    private int _reads; // reads running, superseded ones included

    private async Task Run()
    {
        try
        {
            await _loading.RunHeavy(_what, _read, value =>
            {
                _apply(value);
                IsLoaded = true;
            });
        }
        finally
        {
            IsReading = --_reads > 0;
        }
    }

    /// <inheritdoc />
    public void Invalidate() => _stale = true;
}

/// <summary>
/// A page's tabs with content read on first open (<see cref="ILazyTab"/>; null for a tab with nothing to read): opening a tab
/// reads it once, and <see cref="RefreshAsync"/> (a kept page's <see cref="IKeptPage.RefreshOnReturn"/>, F5) reads the open
/// tab again and marks the others stale, so a tab never opened is never read.
/// </summary>
public sealed class LazyTabs
{
    private readonly IReadOnlyList<ILazyTab?> _tabs;

    public LazyTabs(params ILazyTab?[] tabs) => _tabs = tabs.ToArray();

    /// <summary>The open tab's index, or -1 before <see cref="OpenAsync"/>.</summary>
    public int OpenIndex { get; private set; } = -1;

    public ILazyTab? this[int index] => index >= 0 && index < _tabs.Count ? _tabs[index] : null;

    /// <summary>The page shows tab <paramref name="index"/> (bind the tab control's SelectedIndex here): read it if it is due.</summary>
    public Task OpenAsync(int index)
    {
        OpenIndex = index;
        return this[index]?.EnsureLoadedAsync() ?? Task.CompletedTask;
    }

    /// <summary>Marks every tab stale and reads the open one again.</summary>
    public Task RefreshAsync()
    {
        foreach (var tab in _tabs) tab?.Invalidate();
        return this[OpenIndex]?.EnsureLoadedAsync() ?? Task.CompletedTask;
    }
}
