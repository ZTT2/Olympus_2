using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Lists;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A suite to replay against, by its name and modality.</summary>
public sealed record ReplaySuiteChoice(TestSuite Suite)
{
    public override string ToString() => string.Equals(Suite.Name, Suite.Modality, StringComparison.OrdinalIgnoreCase) ? Suite.Name : $"{Suite.Name} ({Suite.Modality})";
}

/// <summary>A suite version whose limits are proposed: "Draft", "Version 5 · published 2026-03-02".</summary>
public sealed record ReplayVersionChoice(SuiteVersion Version)
{
    public bool IsDraft => Version.State == SuiteStates.Draft;

    public string Name => IsDraft ? "Draft" : $"Version {Version.VersionNumber?.ToString(CultureInfo.CurrentCulture)}";

    public override string ToString() => IsDraft ? "Draft"
        : Version.State == SuiteStates.Retired ? $"{Name} · retired"
        : $"{Name} · published {Version.PublishedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
}

/// <summary>A requirement set whose limits are proposed.</summary>
public sealed record ReplaySetChoice(RequirementSet Set)
{
    public override string ToString() => Set.Name;
}

/// <summary>The changes on one unit of one site: "Cedar Ridge · GE Revolution · CT 2 (3)".</summary>
public sealed record LimitReplayGroup(string Title, IReadOnlyList<LimitReplayChange> Changes);

/// <summary>
/// The Limit Replay dialog (B4.07, glossary: limit replay): pick proposed limits (a suite's draft or another version, or a requirement set),
/// replay every stored Pass or Fail result of the affected tests through them, and see per site and unit what would turn round, with the
/// value, the old limit and the new one. Export CSV or PDF. Read-only: no stored result changes.
/// </summary>
public sealed partial class LimitReplayViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private bool _loadingChoices;

    public LimitReplayViewModel(DialogManager? dialog, int? suiteId = null)
    {
        _dialog = dialog;
        Suites = SuiteManager.GetSuites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => new ReplaySuiteChoice(s)).ToList();
        SelectedSuite = Suites.FirstOrDefault(s => s.Suite.Id == suiteId) ?? Suites.FirstOrDefault();
    }

    public IReadOnlyList<ReplaySuiteChoice> Suites { get; }

    public bool HasSuites => Suites.Count > 0;
    public bool HasNoSuites => !HasSuites;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ReplayCommand))]
    private ReplaySuiteChoice? _selectedSuite;

    /// <summary>True when the proposed limits come from a requirement set; false for a suite version.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UsesVersion))] [NotifyCanExecuteChangedFor(nameof(ReplayCommand))]
    private bool _usesRequirementSet;

    public bool UsesVersion => !UsesRequirementSet;

    [ObservableProperty] private IReadOnlyList<ReplayVersionChoice> _versions = Array.Empty<ReplayVersionChoice>();

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ReplayCommand))]
    private ReplayVersionChoice? _selectedVersion;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoSets))] private IReadOnlyList<ReplaySetChoice> _sets = Array.Empty<ReplaySetChoice>();

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ReplayCommand))]
    private ReplaySetChoice? _selectedSet;

    /// <summary>True when the suite's modality has no requirement set to replay.</summary>
    public bool HasNoSets => UsesRequirementSet && Sets.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult), nameof(Summary), nameof(SkippedText), nameof(HasSkipped), nameof(HasChanges), nameof(HasNoChanges))]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand), nameof(ExportPdfCommand))]
    private LimitReplayResult? _result;

    [ObservableProperty] private IReadOnlyList<LimitReplayGroup> _groups = Array.Empty<LimitReplayGroup>();

    /// <summary>The footer's line: what was saved, or why an export failed.</summary>
    [ObservableProperty] private string? _message;

    public bool HasResult => Result is not null;
    public bool HasChanges => Result is { Changes.Count: > 0 };
    public bool HasNoChanges => Result is { Changes.Count: 0 };
    public string Summary => Result?.Summary ?? string.Empty;
    public string SkippedText => Result?.SkippedText ?? string.Empty;
    public bool HasSkipped => SkippedText.Length > 0;

    partial void OnSelectedSuiteChanged(ReplaySuiteChoice? value)
    {
        _loadingChoices = true;
        try
        {
            var versions = value is null ? new List<SuiteVersion>() : SuiteManager.GetVersions(value.Suite.Id);
            Versions = versions.OrderBy(v => v.State == SuiteStates.Draft ? 0 : 1).ThenByDescending(v => v.VersionNumber ?? 0)
                .Select(v => new ReplayVersionChoice(v)).ToList();
            SelectedVersion = Versions.FirstOrDefault();
            Sets = value is null ? Array.Empty<ReplaySetChoice>()
                : RequirementDataset.Current.SetsFor(value.Suite.Modality).Select(s => new ReplaySetChoice(s)).ToList();
            SelectedSet = Sets.FirstOrDefault();
        }
        finally
        {
            _loadingChoices = false;
        }

        ClearResult();
    }

    partial void OnUsesRequirementSetChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoSets));
        ClearResult();
    }

    partial void OnSelectedVersionChanged(ReplayVersionChoice? value)
    {
        if (!_loadingChoices) ClearResult();
    }

    partial void OnSelectedSetChanged(ReplaySetChoice? value)
    {
        if (!_loadingChoices) ClearResult();
    }

    private void ClearResult()
    {
        Result = null;
        Groups = Array.Empty<LimitReplayGroup>();
        Message = null;
    }

    private bool CanReplay() => SelectedSuite is not null && (UsesRequirementSet ? SelectedSet is not null : SelectedVersion is not null);

    /// <summary>Reads every stored test of the suite's modality and replays it through the chosen limits (on the pool).</summary>
    [RelayCommand(CanExecute = nameof(CanReplay))]
    private Task Replay()
    {
        if (SelectedSuite is not { } suite) return Task.CompletedTask;
        var modality = suite.Suite.Modality;
        var version = SelectedVersion;
        var set = UsesRequirementSet ? SelectedSet : null;
        return Loading.RunHeavy("the stored test results", () =>
        {
            LimitReplaySource source;
            if (set is not null)
            {
                var mapping = LimitReplayData.MappingFor(modality) ?? new SuiteDefinition();
                source = new RequirementLimitSource(RequirementDataset.Current, set.Set, mapping);
            }
            else
            {
                var stored = SuiteManager.GetVersion(version!.Version.Id) ?? version.Version;
                source = new SuiteLimitSource(stored.ParseDefinition(), $"{suite.Suite.Name} · {version.Name}");
            }

            return LimitReplay.Run(source, LimitReplayData.Sessions(modality));
        }, result =>
        {
            Result = result;
            Groups = result.Changes.GroupBy(c => (c.Site, c.Unit))
                .Select(g => new LimitReplayGroup($"{g.Key.Site} · {g.Key.Unit} ({g.Count().ToString(CultureInfo.CurrentCulture)})", g.ToList()))
                .ToList();
        });
    }

    public static readonly IReadOnlyList<string> Headers = ["Site", "Unit", "Test date", "Test", "Value", "Old limit", "New limit", "Change"];

    /// <summary>The changes as a list for the PDF and CSV: the source and summary above the rows.</summary>
    internal ListSnapshot? Snapshot() => Result is not { } r ? null
        : new ListSnapshot($"Limit replay - {r.SourceName}", Headers,
            r.Changes.Select(c => (IReadOnlyList<string>)[c.Site, c.Unit, c.DateText, c.TestName, c.ValueText, c.OldLimit, c.NewLimit, c.ChangeText]).ToList())
        {
            Filters = new[] { "Proposed limits: " + r.SourceName, r.Summary, r.SkippedText, "Read-only: no stored result was changed." }
                .Where(t => !string.IsNullOrWhiteSpace(t)).ToList()
        };

    internal Func<Control?, string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } = ExportService.SaveAsync;

    private bool CanExport() => Result is not null;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportCsv(Control? anchor)
    {
        if (Snapshot() is not { } list) return;
        string? saved = null;
        var name = $"{GlobalConfig.SafeFileName(list.Title, "Limit replay")}_{list.Date.ToIsoDay()}.csv";
        Message = await AttemptAsync(async () => saved = await SaveFile(anchor, "Export Limit Replay", name, ExportService.CsvFile,
            () => Task.FromResult(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(
                CsvWriter.Build(list.Headers, list.Rows))).ToArray())),
            "Could not save the limit replay CSV.") ?? (saved is null ? null : $"Saved {System.IO.Path.GetFileName(saved)}.");
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportPdf(Control? anchor)
    {
        if (Snapshot() is not { } list) return;
        string? saved = null;
        Message = await AttemptAsync(async () => saved = await SaveFile(anchor, "Export Limit Replay", ListPdfService.FileName(list), ExportService.PdfFile,
            () => Task.Run(() => ListPdfService.GeneratePdf(list, PracticeBrandManager.LoadLetterhead()))),
            "Could not make the limit replay PDF.") ?? (saved is null ? null : $"Saved {System.IO.Path.GetFileName(saved)}.");
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this);
}
