using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Which file the Annual Summary / Regulatory Pack dialog saves.</summary>
public enum SiteAnnualExportKind
{
    /// <summary>The annual summary PDF.</summary>
    Summary,

    /// <summary>The regulatory pack ZIP (physicists and administrators).</summary>
    Pack
}

/// <summary>What the dialog saved: the path, and how many pack files could not be made (listed in the pack's index).</summary>
public sealed record SiteAnnualExportResult(string Path, int LeftOut);

/// <summary>
/// The Annual Summary… and Regulatory Pack… dialog of a site (Site Workspace site record ⋯, Equipment Manager site ⋯): the period
/// (the last 12 months by default, or a calendar year), then Save asks where and builds the file, showing its progress. Closes
/// with <see cref="Result"/> once saved.
/// </summary>
public partial class SiteAnnualExportViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Sites _site;
    private CancellationTokenSource? _cancel;

    public SiteAnnualExportViewModel(DialogManager dialog, Sites site, SiteAnnualExportKind kind, DateTime today)
    {
        _dialog = dialog;
        _site = site;
        Kind = kind;
        Periods = AnnualPeriod.Choices(today);
        _selectedPeriod = Periods[0];
    }

    /// <summary>The annual summary of every site of a site group, and of the groups in it, in one PDF (Q31).</summary>
    public SiteAnnualExportViewModel(DialogManager dialog, HealthSystem system, DateTime today) : this(dialog, new Sites { Name = system.Name }, SiteAnnualExportKind.Summary, today) => _system = system;

    private readonly HealthSystem? _system;

    public SiteAnnualExportKind Kind { get; }
    public bool IsPack => Kind == SiteAnnualExportKind.Pack;

    public string Title => IsPack ? "Regulatory Pack" : "Annual Summary";

    public string Lead => IsPack
        ? $"Save one ZIP file of {_site.Name.TextOr("the site")} for inspectors: the annual summary, the signed test reports, approved shielding designs, signed shielding verifications, the site documents, the follow-up closures and an index of every file."
        : _system is not null ? $"Save one PDF of {_system.Name}'s year: the totals over its sites, a subtotal for each group in it, a line for each site, then each site's own annual summary."
        : $"Save a PDF of {_site.Name.TextOr("the site")}'s year: every unit with its latest test, open follow-ups and due state, a summary and the period's test sessions.";

    public string PrimaryText => IsPack ? "Save Pack…" : "Save PDF…";

    public IReadOnlyList<AnnualPeriod> Periods { get; }

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private AnnualPeriod? _selectedPeriod;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveCommand))] [NotifyPropertyChangedFor(nameof(CanChoose))]
    private bool _isBusy;

    public bool CanChoose => !IsBusy;

    /// <summary>The pack holds every signed test report of the period, not only each unit's latest (SWS.18; on by default).</summary>
    [ObservableProperty] private bool _everyReport = true;

    /// <summary>What is being made ("Making 3 of 9: …"); empty when idle.</summary>
    [ObservableProperty] private string? _progressText;

    [ObservableProperty] private string? _message;

    public SiteAnnualExportResult? Result { get; private set; }

    /// <summary>Test seam: shows the save dialog and writes what the second argument makes (<see cref="ExportService.SaveAsync"/>).</summary>
    internal Func<string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } =
        (title, name, type, produce) => ExportService.SaveAsync(null, title, name, type, produce);

    /// <summary>Test seam: how the pack's files are made.</summary>
    internal IRegulatoryPackContent PackContent { get; set; } = new RegulatoryPackContent();

    private bool CanSave() => !IsBusy && SelectedPeriod is not null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        if (SelectedPeriod is not { } period || (_site.SiteID ?? _system?.Id) is not { } siteId) return;
        Message = null;
        if (IsPack && !ClientAccess.CanEdit(GlobalConfig.currentUser))
        {
            Message = "Only physicists and administrators can save a regulatory pack.";
            return;
        }

        IsBusy = true;
        _cancel = new CancellationTokenSource();
        var ct = _cancel.Token;
        var leftOut = 0;
        string? saved = null;
        var error = await AttemptAsync(async () =>
        {
            try
            {
                saved = IsPack
                    ? await SaveFile("Save " + Title, RegulatoryPack.DefaultFileName(_site, period), ZipFile, async () =>
                    {
                        var (zip, left) = await MakePack(siteId, period, ct);
                        leftOut = left;
                        return zip;
                    })
                    : await SaveFile("Save " + Title, _system is null ? AnnualSiteSummaryService.DefaultFileName(_site, period) : HealthSystemSummary.DefaultFileName(_system, period), ExportService.PdfFile, () => MakeSummary(siteId, period, ct));
            }
            catch (OperationCanceledException)
            {
                saved = null;
            }
        }, IsPack ? "Could not make the regulatory pack." : "Could not make the annual summary.");
        IsBusy = false;
        ProgressText = null;
        if (error is not null)
        {
            Message = error;
            return;
        }

        if (saved is null || ct.IsCancellationRequested) return;
        Result = new SiteAnnualExportResult(saved, leftOut);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    private async Task<byte[]> MakeSummary(int siteId, AnnualPeriod period, CancellationToken ct)
    {
        if (_system is not null)
        {
            ProgressText = "Reading the sites' tests…";
            var rollUp = await Task.Run(() => HealthSystemSummary.Read(_system.Id, period, DateTime.Now), ct) ?? throw new InvalidOperationException("The site group no longer exists.");
            ProgressText = "Making the PDF…";
            return await Task.Run(rollUp.ToPdf, ct);
        }

        ProgressText = "Reading the site's tests…";
        var summary = await Task.Run(() => AnnualSiteSummaryData.Read(siteId, period, DateTime.Now), ct)
                      ?? throw new InvalidOperationException("The site no longer exists.");
        ProgressText = "Making the PDF…";
        return await Task.Run(() => Olympus_2.Services.Reporting.ReportDocuments.AnnualSummaryPdf(summary), ct);
    }

    private async Task<(byte[] Zip, int LeftOut)> MakePack(int siteId, AnnualPeriod period, CancellationToken ct)
    {
        ProgressText = "Reading the site's records…";
        var sources = await Task.Run(() => RegulatoryPackData.Read(siteId, period, DateTime.Now, EveryReport), ct)
                      ?? throw new InvalidOperationException("The site no longer exists.");
        var entries = RegulatoryPack.Plan(sources, PackContent);
        var (zip, files) = await RegulatoryPack.BuildAsync(sources, entries, new Progress<string>(text => ProgressText = text), ct);
        return (zip, files.Count(f => f.Bytes is null));
    }

    /// <summary>The toast after saving: where, and any pack files left out.</summary>
    public static string SavedText(SiteAnnualExportResult result) => result.LeftOut == 0
        ? $"Saved {result.Path}"
        : $"Saved {result.Path}. {result.LeftOut.Plural("file")} could not be made: the pack's index lists {(result.LeftOut == 1 ? "it" : "them")}.";

    public static readonly FilePickerFileType ZipFile = new("ZIP archive")
    {
        Patterns = new[] { "*.zip" },
        AppleUniformTypeIdentifiers = new[] { "public.zip-archive" },
        MimeTypes = new[] { "application/zip" }
    };

    [RelayCommand]
    private void Cancel()
    {
        _cancel?.Cancel();
        Result = null;
        _dialog.Close(this);
    }

    /// <summary>
    /// Opens the dialog on <paramref name="dialog"/> for <paramref name="site"/>; <paramref name="notify"/> gets the toast once a
    /// file is saved. Used by the Site Workspace and the Equipment Manager.
    /// </summary>
    public static void Show(DialogManager dialog, Sites site, SiteAnnualExportKind kind, Action<string, string> notify)
    {
        Show(dialog, new SiteAnnualExportViewModel(dialog, site, kind, DateTime.Today), notify);
    }

    /// <summary>Opens the dialog for a whole site group (Q31).</summary>
    public static void Show(DialogManager dialog, HealthSystem system, Action<string, string> notify)
    {
        UnitTabDialogs.Ensure<Views.SiteAnnualExportView, SiteAnnualExportViewModel>(dialog);
        Show(dialog, new SiteAnnualExportViewModel(dialog, system, DateTime.Today), notify);
    }

    private static void Show(DialogManager dialog, SiteAnnualExportViewModel export, Action<string, string> notify)
    {
        dialog.CreateDialog(export)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is { } result) notify(closed.Title, SavedText(result));
            })
            .Show();
    }
}
