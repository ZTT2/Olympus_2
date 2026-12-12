using System;
using System.Collections.Generic;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// One place in the shell's back and forward history (SHL.05): a page, and in the Site Workspace the site and unit on screen. The
/// title is what Back and Forward name in their tooltips.
/// </summary>
public sealed record ShellVisit(ApplicationPageNames Page, string Title, int? SiteId = null, int? UnitId = null);

/// <summary>
/// The pages and Site Workspace records visited in this sign-in, for Back and Forward (SHL.05, Alt+Left and Alt+Right, the header's
/// arrows), like a web browser: a new visit after going back drops the forward list. A visit equal to the current one is not added
/// twice. Pure; kept in memory for the sign-in only.
/// </summary>
public sealed class ShellHistory
{
    /// <summary>How many visits back the history keeps.</summary>
    public const int Capacity = 50;

    private readonly List<ShellVisit> _back = [];
    private readonly List<ShellVisit> _forward = [];

    /// <summary>The place on screen (null before the first page).</summary>
    public ShellVisit? Current { get; private set; }

    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Where Back goes, or null.</summary>
    public ShellVisit? BackTarget => _back.Count > 0 ? _back[^1] : null;

    /// <summary>Where Forward goes, or null.</summary>
    public ShellVisit? ForwardTarget => _forward.Count > 0 ? _forward[^1] : null;

    /// <summary>Raised after the history changes.</summary>
    public event EventHandler? Changed;

    /// <summary>A visit to a page without a record replaced by its record within this time is one visit (the record loads after the page).</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);

    private DateTime _currentSince;

    /// <summary>True when the two visits are the same place (page, site and unit; the title may differ).</summary>
    public static bool SamePlace(ShellVisit a, ShellVisit b) => a.Page == b.Page && a.SiteId == b.SiteId && a.UnitId == b.UnitId;

    /// <summary>
    /// A place was opened (not by Back or Forward) at <paramref name="now"/>: it becomes current and the forward list is dropped. The
    /// same place again only updates its title; a record shown on its page within <see cref="SettleTime"/> replaces the bare page.
    /// </summary>
    public void Visit(ShellVisit visit, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(visit);
        if (Current is { } same && SamePlace(same, visit))
        {
            Current = visit;
            return;
        }
        if (Current is { SiteId: null } bare && bare.Page == visit.Page && visit.SiteId is not null && now - _currentSince < SettleTime)
        {
            Current = visit;
            _currentSince = now;
            _forward.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        _currentSince = now;
        if (Current is { } current)
        {
            _back.Add(current);
            if (_back.Count > Capacity) _back.RemoveAt(0);
        }
        Current = visit;
        _forward.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Steps back: the place to open, or null when there is none.</summary>
    public ShellVisit? Back()
    {
        if (_back.Count == 0) return null;
        var target = _back[^1];
        _back.RemoveAt(_back.Count - 1);
        if (Current is { } current) _forward.Add(current);
        Current = target;
        Changed?.Invoke(this, EventArgs.Empty);
        return target;
    }

    /// <summary>Steps forward: the place to open, or null when there is none.</summary>
    public ShellVisit? Forward()
    {
        if (_forward.Count == 0) return null;
        var target = _forward[^1];
        _forward.RemoveAt(_forward.Count - 1);
        if (Current is { } current) _back.Add(current);
        Current = target;
        Changed?.Invoke(this, EventArgs.Empty);
        return target;
    }

    /// <summary>Forgets every visit (sign-in, sign-out).</summary>
    public void Clear()
    {
        _back.Clear();
        _forward.Clear();
        Current = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
