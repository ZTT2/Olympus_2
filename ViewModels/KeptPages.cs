using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// The pages the shell keeps between visits (page lifetime, FND-06 / P1): at most <see cref="Capacity"/> pages that are
/// <see cref="IKeptPage"/>, each for the account that opened it, the least recently shown let go first. A page kept for
/// another account is never handed out. Every method that lets pages go returns them, so the shell can dispose them
/// (this class never disposes anything itself and holds no UI).
/// </summary>
public sealed class KeptPages
{
    /// <summary>How many pages the shell keeps: enough for a round of the pages in daily use, small enough for memory.</summary>
    public const int DefaultCapacity = 5;

    private readonly LinkedList<Entry> _entries = new(); // most recently shown first

    private sealed record Entry(ApplicationPageNames Name, PageViewModel Page, int? Owner);

    public KeptPages(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        Capacity = capacity;
    }

    public int Capacity { get; }

    public int Count => _entries.Count;

    /// <summary>The kept pages, most recently shown first.</summary>
    public IReadOnlyList<PageViewModel> Pages => _entries.Select(e => e.Page).ToList();

    /// <summary>The page kept as <paramref name="name"/> for <paramref name="owner"/> (now the most recently shown), or null.</summary>
    public PageViewModel? Find(ApplicationPageNames name, int? owner)
    {
        var node = NodeOf(name);
        if (node is null || node.Value.Owner != owner) return null;
        _entries.Remove(node);
        _entries.AddFirst(node);
        return node.Value.Page;
    }

    /// <summary>True when <paramref name="page"/> is kept (the shell must not dispose it when it leaves the screen).</summary>
    public bool Contains(PageViewModel? page) => page is not null && _entries.Any(e => ReferenceEquals(e.Page, page));

    /// <summary>
    /// Keeps <paramref name="page"/> as <paramref name="name"/> for <paramref name="owner"/>, as the most recently shown.
    /// Returns the pages let go: another page kept under the same name, and the least recently shown beyond
    /// <see cref="Capacity"/>. A page that is not <see cref="IKeptPage"/> is not kept (nothing is let go).
    /// </summary>
    public IReadOnlyList<PageViewModel> Keep(ApplicationPageNames name, PageViewModel page, int? owner)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page is not IKeptPage) return Array.Empty<PageViewModel>();
        var released = new List<PageViewModel>();
        if (NodeOf(name) is { } old)
        {
            _entries.Remove(old);
            if (!ReferenceEquals(old.Value.Page, page)) released.Add(old.Value.Page);
        }
        _entries.AddFirst(new Entry(name, page, owner));
        while (_entries.Count > Capacity)
        {
            released.Add(_entries.Last!.Value.Page);
            _entries.RemoveLast();
        }
        return released;
    }

    /// <summary>Lets the page kept as <paramref name="name"/> go (Pop out: the window has its own copy); returns it, or null.</summary>
    public PageViewModel? Forget(ApplicationPageNames name)
    {
        if (NodeOf(name) is not { } node) return null;
        _entries.Remove(node);
        return node.Value.Page;
    }

    /// <summary>Lets every page go (sign-in: nothing of one account is shown to the next); returns them.</summary>
    public IReadOnlyList<PageViewModel> Clear()
    {
        var released = _entries.Select(e => e.Page).ToList();
        _entries.Clear();
        return released;
    }

    private LinkedListNode<Entry>? NodeOf(ApplicationPageNames name)
    {
        for (var node = _entries.First; node is not null; node = node.Next)
            if (node.Value.Name == name) return node;
        return null;
    }
}
