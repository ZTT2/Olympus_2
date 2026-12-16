using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A site, unit or year to choose; a null value stands for every one.</summary>
public sealed record DownloadChoice(int? Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Download Signed Reports (Q78): every signed report of a site for a year, or of one unit, as one ZIP. It offers only what the account may see
/// already (<see cref="SignedReportArchive"/>).
/// </summary>
public sealed partial class SignedReportsDownloadViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<SignedReport> _reports;
    private CancellationTokenSource? _cancel;

    /// <summary>How the ZIP is saved; tests replace it.</summary>
    internal Func<Control?, string, byte[], ExportContext, Task<string?>> Save { get; set; } = (anchor, name, zip, context) =>
        ExportService.SaveAsync(anchor, "Save the signed reports", name, ExportService.ZipFile, () => Task.FromResult(zip), context);

    /// <summary>How one report is made; tests replace it.</summary>
    internal Func<SignedReport, CancellationToken, Task<byte[]>>? Make { get; set; }

    public SignedReportsDownloadViewModel(DialogManager dialog, IReadOnlyList<SignedReport> reports, int? siteId, int? unitId = null)
    {
        _dialog = dialog;
        _reports = reports;
        Sites = reports.Select(r => r.Site).DistinctBy(s => s.SiteID).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new DownloadChoice(s.SiteID, (s.Name ?? "Site") + (s.IsArchived ? SiteArchive.NameSuffix : ""))).ToList();
        Site = Sites.FirstOrDefault(s => s.Value == siteId) ?? Sites.FirstOrDefault();
        if (unitId is not null && UnitChoices.FirstOrDefault(u => u.Value == unitId) is { } unit)
        {
            Unit = unit;
            Year = Years[0];   // one unit: every year
        }
    }

    public IReadOnlyList<DownloadChoice> Sites { get; }
    public bool HasSeveralSites => Sites.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitChoices), nameof(Years))]
    private DownloadChoice? _site;

    partial void OnSiteChanged(DownloadChoice? value)
    {
        Unit = UnitChoices[0];
        Year = Years.Count > 1 ? Years[1] : Years[0];   // the newest year
        ShowCount();
    }

    private IEnumerable<SignedReport> OfSite => _reports.Where(r => r.Site.SiteID == Site?.Value);

    public IReadOnlyList<DownloadChoice> UnitChoices => OfSite.Select(r => r.Unit).DistinctBy(u => u.id).OrderBy(ExportService.UnitLabel, StringComparer.CurrentCultureIgnoreCase)
        .Select(u => new DownloadChoice(u.id, string.Join(" · ", new[] { ExportService.UnitLabel(u), string.IsNullOrWhiteSpace(u.SerialNumber) ? null : $"S/N {u.SerialNumber}", u.IsRetired ? "retired" : null }.OfType<string>())))
        .Prepend(new DownloadChoice(null, "Every unit")).ToList();

    public IReadOnlyList<DownloadChoice> Years => OfSite.Select(r => r.TestDate.Year).Distinct().OrderDescending()
        .Select(y => new DownloadChoice(y, y.ToString(CultureInfo.InvariantCulture))).Prepend(new DownloadChoice(null, "Every year")).ToList();

    [ObservableProperty] private DownloadChoice? _unit;
    [ObservableProperty] private DownloadChoice? _year;

    partial void OnUnitChanged(DownloadChoice? value) => ShowCount();
    partial void OnYearChanged(DownloadChoice? value) => ShowCount();

    private IReadOnlyList<SignedReport> Chosen => Site?.Value is { } site ? SignedReportArchive.Choose(_reports, site, Unit?.Value, Year?.Value) : [];

    private void ShowCount()
    {
        ValidationMessage = null;
        OnPropertyChanged(nameof(CountText));
        DownloadCommand.NotifyCanExecuteChanged();
    }

    /// <summary>"12 signed reports", or why there is nothing to download.</summary>
    public string CountText => Chosen.Count == 0 ? "No signed reports for this choice." : $"{Chosen.Count.Plural("signed report")} in one ZIP file, with a list.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    private bool _isWorking;

    public bool IsReady => !IsWorking;

    [ObservableProperty] private string? _progressText;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>What the page says after the dialog closed.</summary>
    public string? ResultText { get; private set; }

    private bool CanDownload() => !IsWorking && Chosen.Count > 0;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task Download(Control? anchor)
    {
        var chosen = Chosen;
        ValidationMessage = null;
        IsWorking = true;
        _cancel = new CancellationTokenSource();
        try
        {
            string? saved = null;
            var left = 0;
            var context = ExportContext.For(chosen[0].Site, Unit?.Value is null ? null : chosen[0].Unit, "Signed reports", Year?.Value is { } y ? new DateTime(y, 12, 31) : null, "Signed reports");
            ValidationMessage = await AttemptAsync(async () =>
            {
                byte[] zip;
                IReadOnlyList<PackedFile> files;
                try
                {
                    (zip, files) = await SignedReportArchive.BuildAsync(chosen, new Progress<string>(t => ProgressText = t), _cancel.Token, Make);
                }
                catch (OperationCanceledException)
                {
                    return;   // the dialog is closed
                }

                left = files.Count(f => f.Bytes is null);
                if (left == files.Count) throw new InvalidOperationException("The reports could not be made. Ask your medical physicist for them.");
                saved = await Save(anchor, SignedReportArchive.FileName(chosen, Unit?.Value is not null, Year?.Value), zip, context);
            }, "Could not make the ZIP file.");
            if (ValidationMessage is not null || saved is null) return;
            ResultText = left == 0 ? $"{chosen.Count.Plural("report")} saved to {saved}" : $"{(chosen.Count - left).Plural("report")} saved to {saved}. {left.Plural("report")} could not be made: the list in the ZIP names them.";
            _dialog.Close(this, new CloseDialogOptions { Success = true });
        }
        finally
        {
            IsWorking = false;
            ProgressText = null;
            _cancel.Dispose();
            _cancel = null;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _cancel?.Cancel();
        _dialog.Close(this);
    }
}
