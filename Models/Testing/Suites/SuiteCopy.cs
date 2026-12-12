using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>A published or retired suite version that a new draft can start from (Copy From, SUI.10).</summary>
/// <param name="Suite">The suite the version belongs to.</param>
/// <param name="Version">The suite version.</param>
public sealed record SuiteCopySource(TestSuite Suite, SuiteVersion Version)
{
    /// <summary>"CT annual survey (CT) · v3" or "… · v2 (retired)".</summary>
    public string Display =>
        $"{Suite.Name} ({Suite.Modality}) · v{Version.VersionNumber?.ToString(CultureInfo.InvariantCulture) ?? "?"}"
        + (Version.State == SuiteStates.Retired ? " (retired)" : string.Empty);

    /// <inheritdoc />
    public override string ToString() => Display;
}

/// <summary>
/// Start a suite from another suite (SUI.10): a draft whose definition is a copy of a published or retired version of any suite,
/// another modality included. A copy from the same suite is an ordinary draft based on that version; a copy from another suite has
/// no based-on version (the version history is the other suite's) and records where it came from in <see cref="SuiteVersion.Source"/>.
/// </summary>
public static class SuiteCopy
{
    /// <summary>Every published or retired suite version, by suite name and then newest first; empty before the suite tables exist.</summary>
    public static List<SuiteCopySource> Sources()
    {
        var list = new List<SuiteCopySource>();
        foreach (var suite in SuiteManager.GetSuites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            foreach (var v in SuiteManager.GetVersions(suite.Id).Where(v => v.State != SuiteStates.Draft))
                list.Add(new SuiteCopySource(suite, v));
        return list;
    }

    /// <summary>
    /// Creates the draft of <paramref name="suiteId"/> as a copy of <paramref name="sourceVersionId"/> (administrators only). Refused while the
    /// suite has a draft, and for a draft source.
    /// </summary>
    public static SuiteVersion CreateDraftFrom(int suiteId, int sourceVersionId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can create a draft suite version.");
        var source = SuiteManager.GetVersion(sourceVersionId) ?? throw new SuiteLifecycleException("That suite version no longer exists.");
        if (source.State == SuiteStates.Draft) throw new SuiteLifecycleException("A draft cannot be copied; copy a published or retired suite version.");
        if (source.SuiteId == suiteId) return SuiteManager.CreateDraft(suiteId, sourceVersionId);
        var from = SuiteManager.GetSuites().FirstOrDefault(s => s.Id == source.SuiteId);
        var now = DateTime.UtcNow;
        var draft = new SuiteVersion
        {
            SuiteId = suiteId, State = SuiteStates.Draft, SchemaVersion = SuiteDefinition.CurrentSchemaVersion, Definition = source.Definition,
            Source = $"Copied from {from?.Name ?? "another suite"} version {source.VersionNumber?.ToString(CultureInfo.InvariantCulture) ?? "?"}",
            CreatedDate = now, CreatedBy = AuditTrail.CurrentUserName, ModifiedDate = now
        };
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", ("$s", suiteId)) > 0)
            throw new SuiteLifecycleException("This test suite already has a draft.");
        draft.Id = SuiteManager.InsertVersion(transaction, draft);
        transaction.Commit();
        return draft;
    }
}
