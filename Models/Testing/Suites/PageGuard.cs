using System;
using System.Collections.Generic;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites;

public static class PageGuard
{
    public static IReadOnlyList<SuitePage> OwnedBy(SuiteDefinition def, string testId) =>
        def.Pages.Where(p => string.Equals(p.Test, testId, StringComparison.OrdinalIgnoreCase)).ToList();
}