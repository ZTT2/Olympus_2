using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Olympus_2.Models.Reporting;

/// <summary>A test report template: a named family of template versions for one scope.</summary>
public sealed class ReportTemplate
{
    /// <summary>The row id.</summary>
    public int Id { get; set; }

    /// <summary>The unique template name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A canonical unit modality, or "Any".</summary>
    public string Scope { get; set; } = "Any";

    /// <summary>What the template is for.</summary>
    public string? Description { get; set; }

    /// <summary>When it was created.</summary>
    public DateTime? CreatedDate { get; set; }

    /// <summary>Who created it.</summary>
    public string? CreatedBy { get; set; }
}

/// <summary>One template version: draft, published (immutable) or retired, holding a complete layout.</summary>
public sealed class ReportTemplateVersion
{
    /// <summary>The row id.</summary>
    public int Id { get; set; }

    /// <summary>The template it belongs to.</summary>
    public int TemplateId { get; set; }

    /// <summary>Assigned at publish; null while a draft.</summary>
    public int? VersionNumber { get; set; }

    /// <summary>One of the suite version states (Draft, Published, Retired).</summary>
    public string State { get; set; } = Testing.Suites.SuiteStates.Draft;

    /// <summary>The layout schema version.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>The stored layout JSON.</summary>
    public string Layout { get; set; } = "{}";

    /// <summary>SHA-256 over the canonical layout, set at publish.</summary>
    public string? ContentHash { get; set; }

    /// <summary>The template version this draft started from.</summary>
    public int? BasedOnVersionId { get; set; }

    /// <summary>The change note given at publish.</summary>
    public string? ChangeNote { get; set; }

    /// <summary>Where it came from, such as an import.</summary>
    public string? Source { get; set; }

    /// <summary>When it was created.</summary>
    public DateTime? CreatedDate { get; set; }

    /// <summary>Who created it.</summary>
    public string? CreatedBy { get; set; }

    /// <summary>When the draft was last saved.</summary>
    public DateTime? ModifiedDate { get; set; }

    /// <summary>When it was published.</summary>
    public DateTime? PublishedDate { get; set; }

    /// <summary>Who published it.</summary>
    public string? PublishedBy { get; set; }

    /// <summary>When it was retired.</summary>
    public DateTime? RetiredDate { get; set; }

    /// <summary>Who retired it.</summary>
    public string? RetiredBy { get; set; }
}

/// <summary>The outcome of publishing a template version: whether it was published, and the problems found.</summary>
public sealed record TemplatePublishResult(bool Published, IReadOnlyList<TemplateProblem> Problems);

/// <summary>Storage and lifecycle of test report templates and their template versions (ReportTemplates, ReportTemplateVersions).</summary>
public sealed class ReportTemplateManager
{
    internal static void CreateTables(SqliteConnection connection) => throw new NotImplementedException();

    /// <summary>Every template.</summary>
    public List<ReportTemplate> GetTemplates() => throw new NotImplementedException();

    /// <summary>One template, or null.</summary>
    public ReportTemplate? GetTemplate(int id) => throw new NotImplementedException();

    /// <summary>The template versions of a template.</summary>
    public List<ReportTemplateVersion> GetVersions(int templateId) => throw new NotImplementedException();

    /// <summary>One template version, or null.</summary>
    public ReportTemplateVersion? GetVersion(int id) => throw new NotImplementedException();

    /// <summary>Standard version 1, the template version a null TemplateVersionID means; null when not seeded.</summary>
    public ReportTemplateVersion? GetStandardVersion1() => throw new NotImplementedException();

    /// <summary>Creates a template (administrator only).</summary>
    public ReportTemplate CreateTemplate(string name, string scope, string? description) => throw new NotImplementedException();

    /// <summary>Creates the draft of a template, optionally from an existing template version.</summary>
    public ReportTemplateVersion CreateDraft(int templateId, int? basedOnVersionId) => throw new NotImplementedException();

    /// <summary>Saves the layout of a draft.</summary>
    public void SaveDraft(int versionId, ReportLayout layout) => throw new NotImplementedException();

    /// <summary>Deletes a draft.</summary>
    public void DeleteDraft(int versionId) => throw new NotImplementedException();

    /// <summary>Deletes a template that has no published version; false when it cannot be deleted.</summary>
    public bool DeleteTemplate(int templateId) => throw new NotImplementedException();

    /// <summary>Retires a published template version (refused while a published release includes it).</summary>
    public void Retire(int versionId) => throw new NotImplementedException();

    /// <summary>Validates and publishes a draft with a change note.</summary>
    public TemplatePublishResult Publish(int versionId, string changeNote) => throw new NotImplementedException();

    /// <summary>The embedded Standard layout that reproduces today's PDF.</summary>
    public static ReportLayout StandardLayout() => throw new NotImplementedException();

    /// <summary>The layout of a template version; null means Standard version 1. Never throws: falls back to <see cref="StandardLayout"/>.</summary>
    public ReportLayout LayoutFor(int? templateVersionId) => throw new NotImplementedException();

    internal static void SeedStandard(SqliteConnection connection) => throw new NotImplementedException();
}
