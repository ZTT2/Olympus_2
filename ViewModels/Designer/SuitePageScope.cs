using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;

/// <summary>The base scope of the input pages: reads and writes the pages of a suite definition directly.</summary>
public sealed class SuitePageScope : IPageScope
{
    private readonly SuiteDefinition _definition;
    private readonly Action? _changed;

    /// <summary>Creates the scope on a definition; <paramref name="changed"/> runs after every write (the draft's dirty flag).</summary>
    public SuitePageScope(SuiteDefinition definition, Action? changed = null)
    {
        _definition = definition;
        _changed = changed;
    }

    /// <summary>The base scope is never a layer.</summary>
    public bool IsLayer => false;

    /// <summary>Every page of the definition, tagged <see cref="PageOrigin.Base"/>.</summary>
    public IReadOnlyList<ScopedPage> Pages => _definition.Pages.Select(p => new ScopedPage(p, PageOrigin.Base)).ToList();

    /// <summary>The page with the id, or null.</summary>
    public SuitePage? BasePage(string id) => _definition.Pages.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));

    /// <summary>The ids of the definition's tests.</summary>
    public IReadOnlyList<string> TestIds => _definition.Tests.Select(t => t.Id).ToList();

    /// <summary>Replaces the page with the id (appends when new); null removes it. Needs an administrator.</summary>
    public void Write(string pageId, SuitePage? edited)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change input pages.");
        var index = _definition.Pages.FindIndex(p => string.Equals(p.Id, pageId, StringComparison.Ordinal));
        if (edited is null) { if (index >= 0) _definition.Pages.RemoveAt(index); }
        else if (index >= 0) _definition.Pages[index] = edited;
        else _definition.Pages.Add(edited);
        _changed?.Invoke();
    }
}
