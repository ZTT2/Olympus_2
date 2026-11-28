using System;
using System.Collections.Generic;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites;

public static class PageGuard
{
    /// <summary>The definition's shared pages: those no test owns (<c>Test</c> blank). Duplicate and Save To Library offer these, and only these, as pages a test may read.</summary>
    public static IReadOnlyList<SuitePage> SharedPages(SuiteDefinition def) =>
        def.Pages.Where(p => string.IsNullOrWhiteSpace(p.Test)).ToList();

    public static IReadOnlyList<SuitePage> OwnedBy(SuiteDefinition def, string testId) =>
        def.Pages.Where(p => string.Equals(p.Test, testId, StringComparison.OrdinalIgnoreCase)).ToList();
}