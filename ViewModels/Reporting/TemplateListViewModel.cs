using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One template version in the version list: its label, state and note, and how many releases include it.</summary>
public sealed class TemplateVersionRow : IVersionRow
{
    /// <summary>Wraps a template version; <paramref name="releaseCount"/> is the number of releases whose items use it.</summary>
    public TemplateVersionRow(ReportTemplateVersion version, int releaseCount = 0)
        : this(version, Enumerable.Repeat(string.Empty, Math.Max(0, releaseCount)).ToList())
    {
    }

    /// <summary>Wraps a template version with the names of the releases that use it, such as "Release 2026-Q4 (CT)" (RPT-09).</summary>
    public TemplateVersionRow(ReportTemplateVersion version, IReadOnlyList<string> usedBy)
    {
        Version = version;
        ReleaseCount = usedBy.Count;
        UsedByNames = usedBy.Where(n => n.Length > 0).ToList();
    }

    /// <summary>The names of the releases that use this template version (empty when they are not known).</summary>
    public IReadOnlyList<string> UsedByNames { get; }

    /// <summary>"Used by Release 2026-Q4 (CT)", at most two names then "+n more"; empty when no release uses it (RPT-09).</summary>
    public string UsedByText => ReleaseCount <= 0 ? string.Empty
        : UsedByNames.Count == 0 ? $"Used by {ReleaseCount.Plural("release")}"
        : "Used by " + string.Join(", ", UsedByNames.Take(2)) + (UsedByNames.Count > 2 ? $" +{UsedByNames.Count - 2} more" : string.Empty);

    /// <summary>True when a release uses this template version.</summary>
    public bool IsUsed => ReleaseCount > 0;

    /// <summary>The change note, or the source for a draft; empty when there is neither.</summary>
    public string Detail => Version.ChangeNote ?? Version.Source ?? string.Empty;

    /// <summary>The state pill's tone: Info for a draft, Ok for published, Neutral for retired.</summary>
    public string StateTone => Version.State switch
    {
        SuiteStates.Draft => Olympus_2.Controls.StatusBadgeCell.Info,
        SuiteStates.Published => Olympus_2.Controls.StatusBadgeCell.Ok,
        _ => Olympus_2.Controls.StatusBadgeCell.Neutral,
    };

    /// <summary>"v3" for a numbered version, "Draft" for a draft: the short label in the grouped list.</summary>
    public string ShortLabel => Version.VersionNumber is { } n ? $"v{n}" : "Draft";

    /// <summary>The stored template version.</summary>
    public ReportTemplateVersion Version { get; }

    /// <summary>How many releases include this template version (a release item with no template version counts for Standard version 1).</summary>
    public int ReleaseCount { get; }

    /// <summary>The stored template version's id.</summary>
    public int VersionId => Version.Id;

    /// <summary>"Version 3" or "Draft".</summary>
    public string Label => Version.VersionNumber is { } n ? $"Version {n}" : "Draft";

    /// <summary>Draft, Published or Retired.</summary>
    public string State => Version.State;

    /// <summary>The change note, or the source for a draft, followed by "Used by 2 releases" when releases include the template version.</summary>
    public string Note
    {
        get
        {
            var note = Version.ChangeNote ?? Version.Source ?? "";
            if (ReleaseCount <= 0) return note;
            var used = $"Used by {ReleaseCount.Plural("release")}";
            return note.Length == 0 ? used : note + " · " + used;
        }
    }
}

/// <summary>One line of the template diff: a heading and its detail text.</summary>
public sealed record DiffLine(string Heading, string Detail);

/// <summary>
/// What differs between two template versions of one test report template: the one-line summary and the changes in reading order.
/// Shown in the version list's diff area and, for a draft, in the publish dialog.
/// </summary>
public sealed class TemplateDiffViewModel : ViewModelBase
{
    /// <summary>Compares two layouts; the titles name them ("Version 2", "Draft").</summary>
    public TemplateDiffViewModel(string leftTitle, ReportLayout left, string rightTitle, ReportLayout right)
    {
        Title = $"{leftTitle} to {rightTitle}";
        Result = TemplateDiff.Compare(left, right);
        Summary = Result.Summary();
        var lines = new List<DiffLine>();
        foreach (var p in Result.PageChanges) lines.Add(new DiffLine("Page setting", p));
        foreach (var s in Result.StyleChanges) lines.Add(new DiffLine("Style setting", s));
        foreach (var b in Result.Added) lines.Add(new DiffLine("Block added", $"{b.Id} ({b.Type})"));
        foreach (var b in Result.Removed) lines.Add(new DiffLine("Block removed", $"{b.Id} ({b.Type})"));
        foreach (var m in Result.Moved) lines.Add(new DiffLine($"Block moved: {m.BlockId}", $"{m.FromPath} to {m.ToPath}"));
        foreach (var c in Result.Changed) lines.Add(new DiffLine($"{c.BlockId}: {c.Path}", $"{c.Old ?? "(none)"} to {c.New ?? "(none)"}"));
        Lines = lines;
    }

    /// <summary>The heading, such as "Version 2 to Draft".</summary>
    public string Title { get; }

    /// <summary>The structured diff.</summary>
    public TemplateDiff Result { get; }

    /// <summary>The one-line summary, such as "2 added, 1 removed, 3 changed; page: margins".</summary>
    public string Summary { get; }

    /// <summary>The changes, in reading order.</summary>
    public IReadOnlyList<DiffLine> Lines { get; }

    /// <summary>True when there are no differences to list.</summary>
    public bool IsEmpty => Result.IsEmpty;

    /// <summary>The diff as plain text, shown by a pane that has no template for this view model.</summary>
    public override string ToString() =>
        string.Join(Environment.NewLine, new[] { Title, Summary }.Concat(Lines.Select(l => l.Heading + ": " + l.Detail)));
}

/// <summary>
/// The Report Templates page's Templates pane: the test report templates with New, Delete Template and New Draft, and the
/// version list of the selected template (New Draft From..., Delete Draft, Retire, Compare). The version list part is the shared
/// <see cref="VersionListViewModel"/>; this class supplies the template behaviour. Every write goes through
/// <see cref="ReportTemplateManager"/>, which refuses a non-administrator; a refusal shows as <see cref="VersionListViewModel.Message"/>.
/// Export writes a <c>*.olympus-template.json</c> (or ZIP) file and Import reads one into the template's draft; file and confirmation
/// dialogs are delegates set by the view or page.
/// </summary>
public partial class TemplateListViewModel : VersionListViewModel
{
    private bool _reloading;

    /// <summary>Creates the list and loads it.</summary>
    public TemplateListViewModel() : this(autoSelectFirst: true)
    {
    }

    /// <summary>Creates the list and loads it; <paramref name="autoSelectFirst"/> false starts (and reloads) with no version selected.</summary>
    public TemplateListViewModel(bool autoSelectFirst)
    {
        AutoSelectFirst = autoSelectFirst;
        Templates.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(TemplatesCountText));
            OnPropertyChanged(nameof(HasTemplates));
        };
        Versions.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(VersionsCountText));
            OnPropertyChanged(nameof(HasVersions));
            OnPropertyChanged(nameof(NoVersionsText));
        };
        Reload();
    }

    /// <summary>The count shown in the Templates section header, such as "3 templates".</summary>
    public string TemplatesCountText => Templates.Count.Plural("template");

    /// <summary>True when there is at least one test report template; false shows the Templates section's empty state.</summary>
    public bool HasTemplates => Templates.Count > 0;

    /// <summary>The count shown in the Versions section header, such as "2 versions".</summary>
    public string VersionsCountText => Versions.Count.Plural("version");

    /// <summary>True when the selected template has at least one template version.</summary>
    public bool HasVersions => Versions.Count > 0;

    /// <summary>Why the Versions section is empty and what fills it.</summary>
    public string NoVersionsText => HasTemplate
        ? "This template has no versions yet. Select New Draft in the ribbon to start one."
        : "Select a template to see its versions.";

    /// <summary>Every test report template, by name (Standard included).</summary>
    public BulkObservableCollection<ReportTemplate> Templates { get; } = new();

    /// <summary>The selected template's template versions, newest first (the same rows as <see cref="VersionListViewModel.Rows"/>).</summary>
    public BulkObservableCollection<TemplateVersionRow> Versions { get; } = new();

    /// <summary>The scopes a new template can have: "Any", the modalities, then the template kinds (RPT.18).</summary>
    public IReadOnlyList<string> Scopes { get; } = ReportKinds.Scopes;

    /// <summary>The selected test report template.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasTemplate))] private ReportTemplate? _selectedTemplate;

    /// <summary>The name typed for a new template.</summary>
    [ObservableProperty] private string _newName = string.Empty;

    /// <summary>The scope chosen for a new template: "Any" or a modality.</summary>
    [ObservableProperty] private string _newScope = "Any";

    /// <summary>The selected template version.</summary>
    public TemplateVersionRow? SelectedVersion
    {
        get => SelectedRow as TemplateVersionRow;
        set => SelectedRow = value;
    }

    /// <summary>The template version picked as the other side of a comparison.</summary>
    public TemplateVersionRow? CompareWith
    {
        get => CompareWithRow as TemplateVersionRow;
        set => CompareWithRow = value;
    }

    /// <summary>The open diff, or null.</summary>
    public TemplateDiffViewModel? Diff
    {
        get => DiffContent as TemplateDiffViewModel;
        set => DiffContent = value;
    }

    /// <summary>The pane's title: "Template Versions".</summary>
    public override string VersionsTitle => "Template Versions";

    /// <summary>The title of the toasts shown when an action fails.</summary>
    protected override string ActionTitle => "Report Templates";

    /// <summary>True when a template is selected.</summary>
    public bool HasTemplate => SelectedTemplate is not null;

    /// <summary>True when a template is selected, so its template versions can be acted on.</summary>
    protected override bool HasOwner => HasTemplate;

    /// <summary>Reloads the lists, keeping the selected template and template version where they still exist.</summary>
    public override void Reload()
    {
        var keepTemplate = SelectedTemplate?.Id;
        var keepVersion = SelectedVersion?.Version.Id;
        var keepCompare = CompareWith?.Version.Id;
        // The lists are emptied and refilled, and the list controls report the transient selections back. Nothing may react to those:
        // the page would close and reopen the open draft's designer (losing its Undo history). One change notice goes out at the end,
        // and only when the selected version really is another one.
        _reloading = true;
        try
        {
            Templates.ReplaceAll(ReportTemplateManager.GetTemplates());
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id == keepTemplate) ?? Templates.FirstOrDefault();
            LoadVersions();
            SelectedVersion = Versions.FirstOrDefault(v => v.Version.Id == keepVersion) ?? (AutoSelectFirst ? Versions.FirstOrDefault() : null);
            LoadGroups();
            CompareWith = keepCompare is { } id ? Versions.FirstOrDefault(v => v.Version.Id == id) : null;
        }
        finally
        {
            _reloading = false;
        }
        if (SelectedVersion?.Version.Id != keepVersion) OnPropertyChanged(nameof(SelectedVersion));
    }

    partial void OnSelectedTemplateChanged(ReportTemplate? value)
    {
        OnPropertyChanged(nameof(NoVersionsText));
        if (_reloading) return;
        LoadVersions();
        SelectedVersion = AutoSelectFirst ? Versions.FirstOrDefault() : null;
        CompareWith = null;
    }

    /// <summary>Tells the view that <see cref="SelectedVersion"/> changed.</summary>
    protected override void OnSelectedRowReplaced(IVersionRow? value)
    {
        if (!_reloading) OnPropertyChanged(nameof(SelectedVersion));
    }

    /// <summary>Tells the view that <see cref="CompareWith"/> changed.</summary>
    protected override void OnCompareWithRowReplaced(IVersionRow? value) => OnPropertyChanged(nameof(CompareWith));

    /// <summary>Tells the view that <see cref="Diff"/> changed.</summary>
    protected override void OnDiffContentReplaced(object? value) => OnPropertyChanged(nameof(Diff));

    private void LoadVersions()
    {
        Rows.Clear();
        if (SelectedTemplate is null)
        {
            Versions.ReplaceAll(Array.Empty<TemplateVersionRow>());
            return;
        }

        var versions = ReportTemplateManager.GetVersions(SelectedTemplate.Id);
        var use = versions.Any(v => v.State != SuiteStates.Draft) ? ReleaseUse() : new Dictionary<int, List<string>>();
        var built = versions.Select(v => RowOf(v, use)).ToList();
        Versions.ReplaceAll(built);
        foreach (var row in built) Rows.Add(row);
    }

    /// <summary>The row of a template version with the releases that use it.</summary>
    private static TemplateVersionRow RowOf(ReportTemplateVersion version, Dictionary<int, List<string>> use) =>
        new(version, use.TryGetValue(version.Id, out var names) ? names : Array.Empty<string>());

    /// <summary>
    /// For each template version id, the releases that include it, as "Release 2026-Q4 (CT)" (an item with no template version counts
    /// for Standard version 1); the modalities that use it follow the release name.
    /// </summary>
    internal static Dictionary<int, List<string>> ReleaseUse()
    {
        var counts = new Dictionary<int, List<string>>();
        try
        {
            var standardId = ReportTemplateManager.GetStandardVersion1()?.Id;
            foreach (var release in ReleaseManager.GetReleases())
            {
                var uses = ReleaseManager.GetItems(release.Id)
                    .SelectMany(i => i.MakeTemplates.Select(m => (int?)m.TemplateVersionID).Prepend(i.TemplateVersionID ?? standardId)
                        .Where(id => id is not null).Select(id => (Id: id!.Value, i.Modality)))
                    .GroupBy(u => u.Id);
                foreach (var use in uses)
                {
                    var modalities = use.Select(u => u.Modality).Where(m => !string.IsNullOrEmpty(m)).Distinct().ToList();
                    var name = modalities.Count switch
                    {
                        0 => release.Name,
                        <= 2 => $"{release.Name} ({string.Join(", ", modalities)})",
                        _ => $"{release.Name} ({modalities.Count} modalities)",
                    };
                    if (!counts.TryGetValue(use.Key, out var list)) counts[use.Key] = list = new List<string>();
                    list.Add(name);
                }
            }
        }
        catch (System.Data.Common.DbException)
        {
            // The release tables are not there yet: nothing is used by a release.
            counts.Clear();
        }
        return counts;
    }

    /// <summary>The question asked before an existing draft is replaced.</summary>
    protected override string ReplaceDraftQuestion(IVersionRow row) =>
        "This template already has a draft. Delete it and start a new draft from " + row.Label + "?";

    /// <summary>The question asked before a template version is retired.</summary>
    protected override string RetireQuestion(IVersionRow row) =>
        $"Retire {row.Label}? It stays readable for test sessions already on it but is never offered for new releases, and cannot be un-retired."
        + (row is TemplateVersionRow { UsedByNames.Count: > 0 } used ? $" Used by {string.Join(", ", used.UsedByNames)}." : " No release uses it.");

    /// <summary>True when the selected template has a draft.</summary>
    protected override bool OwnerHasDraft() =>
        SelectedTemplate is { } template && ReportTemplateManager.GetVersions(template.Id).Any(v => v.State == SuiteStates.Draft);

    /// <summary>Copies the given template version into the template's draft (replacing the existing draft when asked).</summary>
    protected override void CreateDraftFrom(IVersionRow row, bool replaceExisting) =>
        ReportTemplateManager.CreateDraft(SelectedTemplate!.Id, ((TemplateVersionRow)row).Version.Id, replaceExisting);

    /// <summary>Deletes the given draft template version.</summary>
    protected override void DeleteDraftVersion(IVersionRow row) => ReportTemplateManager.DeleteDraft(((TemplateVersionRow)row).Version.Id);

    /// <summary>Retires the given published template version.</summary>
    protected override void RetireVersion(IVersionRow row) => ReportTemplateManager.Retire(((TemplateVersionRow)row).Version.Id);

    /// <summary>Builds the template file (a ZIP when it is large) of the given template version.</summary>
    protected override VersionExport BuildExport(IVersionRow row)
    {
        var template = SelectedTemplate!;
        var bytes = ReportTemplateManager.ExportVersionFile(((TemplateVersionRow)row).Version.Id, out var isZip, out var missing);
        var baseName = string.Concat($"{template.Name} {row.Label}".Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '-' : c)).Replace(' ', '-');
        var notice = missing.Count > 0
            ? $" {missing.Count} template picture(s) are missing from the Assets folder and are not in the file."
            : string.Empty;
        return new VersionExport(bytes, TemplateExchange.SuggestedFileName(baseName, isZip), notice);
    }

    /// <summary>Builds the <see cref="TemplateDiffViewModel"/> of two template versions.</summary>
    protected override object BuildDiff(IVersionRow older, IVersionRow newer)
    {
        var a = (TemplateVersionRow)older;
        var b = (TemplateVersionRow)newer;
        return new TemplateDiffViewModel(a.Label, LayoutOf(a), b.Label, LayoutOf(b));
    }

    /// <summary>The layout of a version; refuses (the message shows in <see cref="VersionListViewModel.Message"/>) when it cannot be read, so a diff never reads as "everything removed".</summary>
    private static ReportLayout LayoutOf(TemplateVersionRow row) =>
        LayoutJson.Read(row.Version.Layout).Layout ?? throw new InvalidOperationException($"The layout of {row.Label} could not be read.");

    /// <summary>New: creates a template from <see cref="NewName"/> and <see cref="NewScope"/> and selects it.</summary>
    [RelayCommand]
    public void New()
    {
        var name = NewName.Trim();
        if (name.Length == 0)
        {
            Message = "Type a name for the new template.";
            return;
        }
        ReportTemplate? created = null;
        if (!Try(ActionTitle, () => created = ReportTemplateManager.CreateTemplate(name, NewScope, null))) return;
        NewName = string.Empty;
        Reload();
        SelectedTemplate = Templates.FirstOrDefault(t => t.Id == created!.Id) ?? SelectedTemplate;
        Message = $"Template {created!.Name} created.";
    }

    /// <summary>New Draft: starts an empty draft of the selected template (the manager refuses when it already has one).</summary>
    [RelayCommand]
    public void NewDraft()
    {
        if (SelectedTemplate is not { } template) return;
        ReportTemplateVersion? draft = null;
        if (!Try(ActionTitle, () => draft = ReportTemplateManager.CreateDraft(template.Id, null))) return;
        Reload();
        SelectedVersion = Versions.FirstOrDefault(v => v.Version.Id == draft!.Id) ?? SelectedVersion;
        Message = "Draft started.";
    }

    /// <summary>
    /// Import: reads a template file and makes it the draft of the template it names (the template is created when the name is new).
    /// Asks before replacing an existing draft; a refused file lists its problems with their JSON paths and nothing is imported.
    /// </summary>
    [RelayCommand]
    public async Task ImportAsync()
    {
        if (PickOpenPath is null) return;
        var path = await PickOpenPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        byte[] fileBytes;
        try
        {
            fileBytes = await File.ReadAllBytesAsync(path);
        }
        catch (SystemException e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error("TemplateListViewModel: the import file could not be opened.", e);
            Message = "The file could not be opened. Check that you can read it, then try again.";
            return;
        }
        var read = TemplateExchange.Read(fileBytes);
        if (!read.Ok)
        {
            Message = "Nothing was imported. " + string.Join(" ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}"));
            return;
        }
        var replace = false;
        if (ReportTemplateManager.GetTemplateByName(read.Name) is { } existing && ReportTemplateManager.GetVersions(existing.Id).Any(v => v.State == SuiteStates.Draft))
        {
            if (!await AskAsync("This template already has a draft. Replace it with the imported file?", "Replace Draft")) return;
            replace = true;
        }
        // Pictures are stored before the draft that names them is saved, so a saved draft never names a file that was not written.
        var pictureWarnings = new List<string>();
        if (TemplateExchange.ImagesOf(read.Layout!).Count > 0)
        {
            var stored = new ImageImportResult(Array.Empty<string>(), Array.Empty<string>());
            if (!Try(ActionTitle, () => stored = ReportTemplateManager.StoreImportedImages(read.Layout!, read.Images))) return;
            if (!stored.Ok)
            {
                Message = "Nothing was imported. " + string.Join(" ", stored.Errors.Take(3));
                return;
            }
            pictureWarnings.AddRange(stored.Warnings);
        }
        ReportTemplateVersion? draft = null;
        if (!Try(ActionTitle, () => draft = ReportTemplateManager.ImportDraft(read, "Imported from " + Path.GetFileName(path), replace))) return;
        Reload();
        SelectedTemplate = Templates.FirstOrDefault(t => t.Id == draft!.TemplateId) ?? SelectedTemplate;
        SelectedVersion = Versions.FirstOrDefault(v => v.Version.Id == draft!.Id) ?? SelectedVersion;
        Message = "Imported as a draft." + (pictureWarnings.Count > 0 ? " " + string.Join(" ", pictureWarnings.Take(3)) : string.Empty);
    }

    /// <summary>Delete Template: deletes the selected template after confirmation; a template with a published or retired version is kept.</summary>
    [RelayCommand]
    public async Task DeleteTemplateAsync()
    {
        if (SelectedTemplate is not { } template) return;
        if (!await AskAsync($"Delete the template {template.Name}? Its draft is lost and this cannot be undone.", "Delete Template")) return;
        var deleted = false;
        if (!Try(ActionTitle, () => deleted = ReportTemplateManager.DeleteTemplate(template.Id))) return;
        if (deleted)
        {
            Reload();
            Message = $"Template {template.Name} deleted.";
        }
        else
        {
            Message = $"{template.Name} has a published or retired version, so it cannot be deleted.";
        }
    }
}
