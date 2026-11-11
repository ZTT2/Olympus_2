using System;
using System.Collections.Generic;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites;

public static class PageGuard
{
    public const string RefusalMessage = "This test uses input pages; copying them arrives in a later version.";
    // P2 adds the applies condition to this check.
    public static bool UsesPages(SuiteDefinition def, SuiteTest test) =>
        OwnedBy(def, test.Id).Count > 0 ||
        new[] { test.Formula, test.When, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass }
            .Any(text => text?.Contains("{data.", StringComparison.OrdinalIgnoreCase) == true);
    public static IReadOnlyList<SuitePage> OwnedBy(SuiteDefinition def, string testId) =>
        def.Pages.Where(p => string.Equals(p.Test, testId, StringComparison.OrdinalIgnoreCase)).ToList();
}