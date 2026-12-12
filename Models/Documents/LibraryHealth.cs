using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Documents;

/// <summary>The four Library health checks (RES.15).</summary>
public enum LibraryHealthCheck
{
    /// <summary>A reference model with an empty core field or an unconfirmed name.</summary>
    NeedsSpecs,

    /// <summary>A reference model no unit uses.</summary>
    NoUnits,

    /// <summary>A document whose stored file can no longer be found.</summary>
    MissingFiles,

    /// <summary>A document whose review day has come, or that another document replaces (RES.04).</summary>
    ReviewDue
}

/// <summary>
/// The Library health strip (RES.15): how many entries of a tab fail each check. Pure: the caller gives the unit counts and the
/// needs-specs rule, so it runs without the database.
/// </summary>
public static class LibraryHealth
{
    public static string Label(LibraryHealthCheck check) => check switch
    {
        LibraryHealthCheck.NeedsSpecs => "Needs specs",
        LibraryHealthCheck.NoUnits => "No units",
        LibraryHealthCheck.MissingFiles => "Missing files",
        _ => "Review due"
    };

    public static string Tip(LibraryHealthCheck check) => check switch
    {
        LibraryHealthCheck.NeedsSpecs => "Reference models with an empty core field or an unconfirmed name",
        LibraryHealthCheck.NoUnits => "Reference models that no unit uses",
        LibraryHealthCheck.MissingFiles => "Documents whose file can no longer be found",
        _ => "Documents due for review, or replaced by a newer document"
    };

    /// <summary>True when the model fails a model check.</summary>
    public static bool Fails(LibraryHealthCheck check, ReferenceModel model, Func<ReferenceModel, int> unitCount, Func<ReferenceModel, bool> needsSpecs) =>
        check switch
        {
            LibraryHealthCheck.NeedsSpecs => needsSpecs(model),
            LibraryHealthCheck.NoUnits => unitCount(model) == 0,
            _ => false
        };

    /// <summary>True when the document fails a document check.</summary>
    public static bool Fails(LibraryHealthCheck check, ResourceItem document, DateTime today) => check switch
    {
        LibraryHealthCheck.MissingFiles => document.FileMissing,
        LibraryHealthCheck.ReviewDue => document.IsStale(today),
        _ => false
    };

    public static bool IsModelCheck(LibraryHealthCheck check) => check is LibraryHealthCheck.NeedsSpecs or LibraryHealthCheck.NoUnits;

    /// <summary>The count of each check over the tab's models and documents.</summary>
    public static IReadOnlyDictionary<LibraryHealthCheck, int> Count(IEnumerable<ReferenceModel> models, IEnumerable<ResourceItem> documents,
        Func<ReferenceModel, int> unitCount, Func<ReferenceModel, bool> needsSpecs, DateTime today)
    {
        var modelList = models.ToList();
        var documentList = documents.ToList();
        return Enum.GetValues<LibraryHealthCheck>().ToDictionary(check => check, check => IsModelCheck(check)
            ? modelList.Count(m => Fails(check, m, unitCount, needsSpecs))
            : documentList.Count(d => Fails(check, d, today)));
    }
}
