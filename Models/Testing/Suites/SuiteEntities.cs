using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The states of a suite version and of a release (the words are the same, the objects aren't).</summary>
public static class SuiteStates
{
    public const string Draft = "Draft";
    public const string Published = "Published";
    public const string Retired = "Retired";
}

/// <summary>The tests for one unit modality. Exactly one per modality. Replaces the "test protocol".</summary>
public sealed class TestSuite
{
    public int Id { get; set; }

    /// <summary>The canonical <see cref="Data.Modalities"/> name.</summary>
    public string Modality { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
}

/// <summary>One revision of a suite: draft, published (immutable) or retired, holding a complete definition.</summary>
public sealed class SuiteVersion
{
    public int Id { get; set; }
    public int SuiteId { get; set; }

    /// <summary>Assigned at publish; null while a draft.</summary>
    public int? VersionNumber { get; set; }

    public string State { get; set; } = SuiteStates.Draft;
    public int SchemaVersion { get; set; } = SuiteDefinition.CurrentSchemaVersion;

    /// <summary>The stored JSON (see <see cref="SuiteDefinition"/>).</summary>
    public string Definition { get; set; } = "{}";

    /// <summary>SHA-256 over the canonical definition, set at publish.</summary>
    public string? ContentHash { get; set; }

    public int? BasedOnVersionId { get; set; }
    public string? ChangeNote { get; set; }

    /// <summary>Where it came from, e.g. "Imported from ct.json (protocol version 1)".</summary>
    public string? Source { get; set; }

    public DateTime? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedDate { get; set; }
    public DateTime? PublishedDate { get; set; }
    public string? PublishedBy { get; set; }
    public DateTime? RetiredDate { get; set; }
    public string? RetiredBy { get; set; }

    public SuiteDefinition ParseDefinition() => SuiteDefinition.FromJson(Definition);
}

/// <summary>A bundle: per modality one published suite version, plus a report-template reference.</summary>
public sealed class Release
{
    /// <summary>The report-template reference of a release that names no report template: the built-in standard report.</summary>
    public const string StandardTemplate = "standard";

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string State { get; set; } = SuiteStates.Draft;
    public string? Notes { get; set; }
    public string ReportTemplate { get; set; } = StandardTemplate;
    public DateTime? CreatedDate { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? PublishedDate { get; set; }
    public string? PublishedBy { get; set; }
    public DateTime? RetiredDate { get; set; }
    public string? RetiredBy { get; set; }
}

/// <summary>One modality's suite version in a release.</summary>
public sealed class ReleaseItem
{
    public int ReleaseId { get; set; }
    public string Modality { get; set; } = string.Empty;
    public int SuiteVersionId { get; set; }

    /// <summary>The published template version the release item's test reports use (<c>ReleaseItems.TemplateVersionID</c>); null means Standard version 1.</summary>
    public int? TemplateVersionID { get; set; }

    /// <summary>
    /// The make templates of the item (<c>ReleaseItemTemplates</c>): a template version for the units of one make, matched by brand
    /// (<see cref="MakeNames.SameBrand"/>); a unit of any other make gets <see cref="TemplateVersionID"/>.
    /// </summary>
    public List<ReleaseMakeTemplate> MakeTemplates { get; set; } = new();

    /// <summary>
    /// The template version a unit of this make gets: the make template whose make is the unit's brand, else
    /// <see cref="TemplateVersionID"/> (null means Standard version 1).
    /// </summary>
    public int? TemplateVersionFor(string? make) =>
        MakeTemplates.FirstOrDefault(m => MakeNames.SameBrand(m.Make, make))?.TemplateVersionID ?? TemplateVersionID;
}

/// <summary>One make template of a release item: the published template version the test reports of units of <see cref="Make"/> use.</summary>
/// <param name="Make">The make as written in the release (matched by brand: "GE" also means "GE HealthCare").</param>
/// <param name="TemplateVersionID">The published template version (<c>ReleaseItemTemplates.TemplateVersionID</c>).</param>
public sealed record ReleaseMakeTemplate(string Make, int TemplateVersionID);

/// <summary>A published release assigned to one user, overriding the practice default. Not a floorplan marker.</summary>
public sealed class UserReleasePin
{
    public int UserId { get; set; }
    public int ReleaseId { get; set; }
    public DateTime? PinnedDate { get; set; }
    public string? PinnedBy { get; set; }
}

/// <summary>The release a user last saw in the "What changed in your tests" release notes panel, and when.</summary>
public sealed class UserReleaseNotice
{
    public int UserId { get; set; }
    public int ReleaseId { get; set; }
    public DateTime? SeenDate { get; set; }
}
