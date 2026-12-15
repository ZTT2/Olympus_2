using System;
using System.Collections.Generic;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing;

public static partial class SignCheck
{
    /// <summary>
    /// What the check before signing finds in a stored test session: compared with the unit's previous completed test, through
    /// the suite of its stamped version (renamed tests, and which Not performed tests a test it reads made so). Empty when the
    /// session no longer exists. Reads the database; a read error is thrown to the caller.
    /// </summary>
    public static IReadOnlyList<SignCheckItem> ForStored(int sessionId)
    {
        if (TestManager.GetSession(sessionId) is not { } stored) return Array.Empty<SignCheckItem>();
        var previous = TestManager.GetPreviousCompleted(stored.UnitId, stored.Id, stored.TestDate, stored.SignedDate)?.Counted();
        Func<string, IReadOnlyList<string>>? idsOf = null;
        Func<string, IEnumerable<string>>? dependsOn = null;
        Func<string, double?>? changeFlagOf = null;
        if (stored.SuiteVersionId is not null && ReleaseManager.AssignmentFor(stored) is { Resolved: { } resolved })
        {
            idsOf = resolved.IdsOf;
            dependsOn = SuiteDependencyGraph.Build(resolved.TestList).DependsOn;
            changeFlagOf = id => (resolved.Find(id) ?? resolved.Find(ForEachKinds.BaseId(id)))?.Test.ChangeFlagPercent;
        }

        return Find(stored, previous, idsOf, dependsOn, changeFlagOf);
    }
}
