using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A published or retired template version a new template can start from: "CT annual report v2".</summary>
public sealed record NewTemplateSource(int VersionId, string Label);

/// <summary>
/// The New template side sheet (RPT-10, standards S4): Name, Scope and Start from (Standard, an existing published or retired
/// version of any template, or a template file). Create makes the template and its draft with the chosen layout, then the page
/// opens the draft. Replaces the New Template flyout, New Draft From and Import as ways to start a template.
/// </summary>
public sealed partial class NewTemplateEditorViewModel : ViewModelBase
{
    private readonly Func<Task<string?>>? _pickOpenPath;

    /// <summary>Creates the sheet's editor; <paramref name="sources"/> are the versions offered under An existing version.</summary>
    public NewTemplateEditorViewModel(IReadOnlyList<NewTemplateSource> sources, Func<Task<string?>>? pickOpenPath)
    {
        Sources = sources;
        _pickOpenPath = pickOpenPath;
        _source = sources.FirstOrDefault();
    }

    /// <summary>The sheet that shows this editor; Create and Cancel close it.</summary>
    public SideSheetState<NewTemplateEditorViewModel>? Sheet { get; set; }

    /// <summary>The scopes a template can have: "Any", the modalities, then the template kinds (RPT.18).</summary>
    public IReadOnlyList<string> Scopes { get; } = ReportKinds.Scopes;

    /// <summary>The published and retired versions a template can start from.</summary>
    public IReadOnlyList<NewTemplateSource> Sources { get; }

    /// <summary>True when there is at least one version to start from.</summary>
    public bool HasSources => Sources.Count > 0;

    /// <summary>The new template's name.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] private string _name = string.Empty;

    /// <summary>"Any" or a modality.</summary>
    [ObservableProperty] private string _scope = "Any";

    /// <summary>Start from: Standard (the built-in layout).</summary>
    [ObservableProperty] private bool _fromStandard = true;

    /// <summary>Start from: an existing version (<see cref="Source"/>).</summary>
    [ObservableProperty] private bool _fromVersion;

    /// <summary>Start from: a template file (<see cref="FilePath"/>).</summary>
    [ObservableProperty] private bool _fromFile;

    /// <summary>The version to copy under An existing version.</summary>
    [ObservableProperty] private NewTemplateSource? _source;

    /// <summary>The template file picked under A template file.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FileText), nameof(IsDirty))] private string? _filePath;

    /// <summary>Why Create was refused; null when nothing is wrong. Shown in the sheet's footer.</summary>
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The picked file's name, or a prompt.</summary>
    public string FileText => string.IsNullOrEmpty(FilePath) ? "No file chosen" : Path.GetFileName(FilePath);

    /// <summary>True once something was typed or picked (Esc then asks before closing).</summary>
    public bool IsDirty => Name.Trim().Length > 0 || !string.IsNullOrEmpty(FilePath);

    /// <summary>The id of the draft Create made; null until then.</summary>
    public int? CreatedVersionId { get; private set; }

    /// <summary>Choose file…: picks the template file to start from.</summary>
    [RelayCommand]
    private async Task PickFileAsync()
    {
        if (_pickOpenPath is null) return;
        if (await _pickOpenPath() is { Length: > 0 } path)
        {
            FilePath = path;
            FromFile = true;
            FromStandard = FromVersion = false;
        }
    }

    /// <summary>Cancel: closes the sheet without creating anything.</summary>
    [RelayCommand]
    private void Cancel() => Sheet?.Close(saved: false);

    /// <summary>Create and open draft (Ctrl+Enter): makes the template and its draft from the chosen start, then closes the sheet.</summary>
    [RelayCommand]
    private async Task CreateAsync()
    {
        ValidationMessage = null;
        var name = Name.Trim();
        if (name.Length == 0)
        {
            ValidationMessage = "Type a name for the new template.";
            return;
        }
        var layout = await StartingLayoutAsync();
        if (layout is null) return;
        var failure = Attempt(() =>
        {
            var template = ReportTemplateManager.CreateTemplate(name, Scope, null);
            var draft = ReportTemplateManager.CreateDraft(template.Id, null);
            ReportTemplateManager.SaveDraft(draft.Id, layout);
            CreatedVersionId = draft.Id;
        }, "The template could not be created. Check the name, then try again.");
        if (failure is not null)
        {
            ValidationMessage = failure;
            return;
        }
        Sheet?.Close(saved: true);
    }

    /// <summary>The layout the draft starts with; null (with <see cref="ValidationMessage"/> set) when it could not be read.</summary>
    private async Task<ReportLayout?> StartingLayoutAsync()
    {
        if (FromFile) return await FileLayoutAsync();
        // RPT.18: a template kind starts from its own built-in layout, a copy of the built-in PDF.
        if (!FromVersion && ReportKinds.IsKind(Scope)) return Services.Reporting.ReportDocumentLayouts.For(Scope);
        var version = FromVersion
            ? (Source is { } source ? ReportTemplateManager.GetVersion(source.VersionId) : null)
            : ReportTemplateManager.GetStandardVersion1();
        if (FromVersion && version is null)
        {
            ValidationMessage = "Choose the version to start from.";
            return null;
        }
        if (version is null) return ReportTemplateManager.StandardLayout();   // a new database has no Standard template (D380)
        var layout = LayoutJson.Read(version.Layout).Layout;
        if (layout is null) ValidationMessage = "That version's layout could not be read. Choose another start.";
        return layout;
    }

    private async Task<ReportLayout?> FileLayoutAsync()
    {
        if (string.IsNullOrEmpty(FilePath))
        {
            ValidationMessage = "Choose the template file to start from.";
            return null;
        }
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(FilePath);
        }
        catch (SystemException e) when (e is IOException or UnauthorizedAccessException)
        {
            Services.LogService.Warn("New template: the template file could not be opened.", e);
            ValidationMessage = "The file could not be opened. Check that you can read it, then try again.";
            return null;
        }
        var read = TemplateExchange.Read(bytes);
        if (!read.Ok)
        {
            ValidationMessage = "The file was refused. " + string.Join(" ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}"));
            return null;
        }
        if (TemplateExchange.ImagesOf(read.Layout!).Count > 0)
        {
            ImageImportResult? stored = null;
            var failure = Attempt(() => stored = ReportTemplateManager.StoreImportedImages(read.Layout!, read.Images));
            if (failure is not null || stored is { Ok: false })
            {
                ValidationMessage = failure ?? "The file's pictures were refused. " + string.Join(" ", stored!.Errors.Take(3));
                return null;
            }
        }
        return read.Layout;
    }

    /// <summary>The published and retired versions of every template, newest first within a template, for Start from.</summary>
    public static IReadOnlyList<NewTemplateSource> SourcesOf(IEnumerable<TemplateGroup> groups) =>
        groups.SelectMany(g => g.Versions.Where(v => v.State != SuiteStates.Draft).Select(v => new NewTemplateSource(v.VersionId, $"{g.Name} {v.ShortLabel}")))
            .ToList();
}
