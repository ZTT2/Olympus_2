using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// One template in the Report Templates page's grouped list (RPT-02): the template row (name, scope) with its template versions under
/// it, newest first, each with its state pill and the releases that use it.
/// </summary>
public sealed class TemplateGroup
{
    /// <summary>Groups a template with its version rows.</summary>
    public TemplateGroup(ReportTemplate template, IReadOnlyList<TemplateVersionRow> versions)
    {
        Template = template;
        Versions = versions;
    }

    /// <summary>The stored template.</summary>
    public ReportTemplate Template { get; }

    /// <summary>The template's versions, newest first.</summary>
    public IReadOnlyList<TemplateVersionRow> Versions { get; }

    /// <summary>The template's name.</summary>
    public string Name => Template.Name;

    /// <summary>"Any" or the modality the template is for.</summary>
    public string Scope => Template.Scope;

    /// <summary>"3 versions".</summary>
    public string CountText => Versions.Count.Plural("version");

    /// <summary>True when the template has a draft (New draft is then off: a template has at most one draft).</summary>
    public bool HasDraft => Versions.Any(v => v.State == SuiteStates.Draft);

    /// <summary>True when the template has no versions yet.</summary>
    public bool HasNoVersions => Versions.Count == 0;
}

public partial class TemplateListViewModel
{
    /// <summary>
    /// True (the default, for the old two-list use) when a reload or a template choice selects the first version; the Report Templates
    /// page sets it false, so its list opens with no version open and a version opens only when the user opens it.
    /// </summary>
    public bool AutoSelectFirst { get; }

    /// <summary>Every template with its versions under it: the page's one grouped list (RPT-02).</summary>
    public BulkObservableCollection<TemplateGroup> Groups { get; } = new();

    /// <summary>"4 templates · 7 versions" over the grouped list.</summary>
    public string GroupsCountText => $"{Groups.Count.Plural("template")} · {Groups.Sum(g => g.Versions.Count).Plural("version")}";

    /// <summary>Refills <see cref="Groups"/> from the stored templates and versions (one read of the releases for the Used by lines).</summary>
    private void LoadGroups()
    {
        var use = Templates.Count > 0 ? ReleaseUse() : new Dictionary<int, List<string>>();
        Groups.ReplaceAll(Templates.Select(t => new TemplateGroup(t, ReportTemplateManager.GetVersions(t.Id).Select(v => RowOf(v, use)).ToList())).ToList());
        OnPropertyChanged(nameof(GroupsCountText));
    }

    /// <summary>
    /// Selects the given version (and its template) as one change: the version list is refilled for its template and one change notice
    /// of <see cref="SelectedVersion"/> goes out, so the page opens that version's designer once.
    /// </summary>
    public void OpenVersion(TemplateVersionRow row)
    {
        if (SelectedVersion?.Version.Id == row.Version.Id) return;
        _reloading = true;
        try
        {
            if (SelectedTemplate?.Id != row.Version.TemplateId)
            {
                SelectedTemplate = Templates.FirstOrDefault(t => t.Id == row.Version.TemplateId) ?? SelectedTemplate;
                LoadVersions();
                CompareWith = null;
            }
            SelectedVersion = Versions.FirstOrDefault(v => v.Version.Id == row.Version.Id);
        }
        finally
        {
            _reloading = false;
        }
        OnPropertyChanged(nameof(SelectedVersion));
    }

    /// <summary>Selects a template from the grouped list (no version is opened when <see cref="AutoSelectFirst"/> is off).</summary>
    public void SelectTemplate(TemplateGroup group)
    {
        if (SelectedTemplate?.Id != group.Template.Id) SelectedTemplate = Templates.FirstOrDefault(t => t.Id == group.Template.Id);
    }

    /// <summary>Delete (a draft row in the grouped list, or Del on it): deletes that draft after confirmation; true when it was deleted.</summary>
    public async Task<bool> DeleteDraftRowAsync(TemplateVersionRow row)
    {
        if (row.State != SuiteStates.Draft) return false;
        if (!await AskAsync("Delete this draft? It cannot be recovered.", "Delete Draft")) return false;
        if (!Try(ActionTitle, () => DeleteDraftVersion(row), failure: "The draft could not be deleted. It is still there. Try again in a moment.")) return false;
        Message = "Draft deleted.";
        Reload();
        return true;
    }

    /// <summary>
    /// New draft from a published or retired version row: copies it into its template's draft (asks before replacing an existing draft)
    /// and returns the new draft's row, or null when nothing was started.
    /// </summary>
    public async Task<TemplateVersionRow?> NewDraftFromRowAsync(TemplateVersionRow row)
    {
        if (row.State == SuiteStates.Draft) return null;
        var templateId = row.Version.TemplateId;
        var replace = ReportTemplateManager.GetVersions(templateId).Any(v => v.State == SuiteStates.Draft);
        if (replace && !await AskAsync(ReplaceDraftQuestion(row), "Replace Draft")) return null;
        ReportTemplateVersion? draft = null;
        if (!Try(ActionTitle, () => draft = ReportTemplateManager.CreateDraft(templateId, row.Version.Id, replace),
                failure: "The new draft could not be started, and nothing was changed. Try again in a moment.")) return null;
        Message = $"Draft started from {row.Label}.";
        Reload();
        return DraftRowOf(draft!.Id);
    }

    /// <summary>New draft (a template row): starts an empty draft of that template and returns its row, or null when it was refused.</summary>
    public TemplateVersionRow? NewDraftOf(TemplateGroup group)
    {
        ReportTemplateVersion? draft = null;
        if (!Try(ActionTitle, () => draft = ReportTemplateManager.CreateDraft(group.Template.Id, null))) return null;
        Message = "Draft started.";
        Reload();
        return DraftRowOf(draft!.Id);
    }

    /// <summary>The row of a stored version, from the grouped list.</summary>
    public TemplateVersionRow? DraftRowOf(int versionId) =>
        Groups.SelectMany(g => g.Versions).FirstOrDefault(v => v.Version.Id == versionId);
}
