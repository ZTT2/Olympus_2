using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A unit the patient dose page can be made for, with its label.</summary>
public sealed record DoseExplainerUnit(Units Unit, string Label);

/// <summary>One exam line of the page being written: its name, its dose in mSv and where the value comes from; the comparison follows the dose.</summary>
public sealed partial class DoseExplainerLine : ObservableObject
{
    public DoseExplainerLine(string exam, string dose, string source)
    {
        _exam = exam;
        _dose = dose;
        _source = source;
    }

    [ObservableProperty] private string _exam;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Comparison))]
    private string _dose;

    [ObservableProperty] private string _source;

    /// <summary>The dose in mSv, or null when it is not a number above 0.</summary>
    public double? Msv => double.TryParse(Dose?.Replace("mSv", "", StringComparison.OrdinalIgnoreCase).Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var v) && v > 0 ? v : null;

    public string Comparison => Msv is { } msv ? DoseExplainers.Comparison(msv) : "Enter the dose in mSv";
}

/// <summary>
/// Patient Dose Page… (B3.09): for one X-ray-type unit, the plain-language page of typical doses with comparisons, drafted from the unit's own CT
/// medians or built-in typical values and editable line by line; Publish puts it on the sync service at a fixed address, Save Poster… makes the QR
/// poster, Take Down ends the page. The page needs the sync service and the practice's expiring links setting.
/// </summary>
public sealed partial class DoseExplainerViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<DoseMonitoringStudy> _studies;
    private readonly Func<DateTime> _now;

    public DoseExplainerViewModel(DialogManager dialog, IReadOnlyList<DoseExplainerUnit> units, IReadOnlyList<DoseMonitoringStudy> studies, int? unitId,
        Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _studies = studies;
        _now = now ?? (() => DateTime.Now);
        Units = units;
        SelectedUnit = units.FirstOrDefault(u => u.Unit.id == unitId) ?? units.FirstOrDefault();
    }

    public IReadOnlyList<DoseExplainerUnit> Units { get; }
    public bool HasUnits => Units.Count > 0;

    /// <summary>Test seams: the service's address, the practice's name, publishing, taking down and saving the poster.</summary>
    internal Func<Uri?> ServiceRoot { get; init; } = () => SyncSettings.ServerAddress(GlobalConfig.ConnectionString);
    internal Func<string> PracticeName { get; init; } = () => PracticeBrandManager.LoadLetterhead().Name is { Length: > 0 } name ? name : "Medical physics";
    internal Func<bool> LinksOn { get; init; } = () => ExpiringLinkCalls.IsOn;
    internal Func<int, DoseExplainerContent, string> Publish { get; init; } = (unit, content) => DoseExplainers.Publish(unit, content, GlobalConfig.currentUser!, DateTime.Now);
    internal Action<int> TakeDown { get; init; } = unit => DoseExplainers.Revoke(unit, GlobalConfig.currentUser!, DateTime.Now);
    internal Func<Control?, string, byte[], Task<string?>> SavePoster { get; init; } = (anchor, name, pdf) =>
        ExportService.SaveAsync(anchor, "Save Poster", name, ExportService.PdfFile, () => Task.FromResult(pdf));

    public ObservableCollection<DoseExplainerLine> Lines { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedUnit))]
    private DoseExplainerUnit? _selectedUnit;

    public bool HasSelectedUnit => SelectedUnit is not null;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPublished), nameof(StatusText), nameof(Address), nameof(HasAddress))]
    private DoseExplainer? _stored;

    public bool IsPublished => Stored?.IsPublished == true;

    public string StatusText => Stored switch
    {
        { IsPublished: true, PublishedDate: { } on } => $"Published on {on.ToIsoDay()} by {Stored.PublishedBy}. Publish again after a change; the address stays the same.",
        { IsPublished: false } => "Taken down. Publish again to bring it back at the same address.",
        _ => "Not published yet."
    };

    /// <summary>The page's address on the sync service (null before it is published or without a service).</summary>
    public string? Address => Stored is { } s && ServiceRoot() is { } root ? DoseExplainerPages.Address(root, s.Code) : null;

    public bool HasAddress => Address is not null;

    /// <summary>Why a page can't be published here (no sync service, or expiring links off), or null.</summary>
    public string? Blocker => ServiceRoot() is null ? ExpiringLinkCalls.NoServiceText : !LinksOn() ? ExpiringLinkCalls.OffText : null;

    public bool HasBlocker => Blocker is not null;

    [ObservableProperty] private string? _validationMessage;

    partial void OnSelectedUnitChanged(DoseExplainerUnit? value) => Load();

    private void Load()
    {
        Lines.Clear();
        ValidationMessage = null;
        if (SelectedUnit is not { Unit.id: { } id } unit)
        {
            Stored = null;
            return;
        }
        Stored = DoseExplainers.For(id);
        if (Stored?.Content is { } content)
            foreach (var row in content.Rows) Lines.Add(new DoseExplainerLine(row.Exam, row.Dose.Replace(" mSv", "", StringComparison.Ordinal), row.Source));
        else
            foreach (var (exam, msv, source) in DoseExplainers.Draft(unit.Unit, _studies))
                Lines.Add(new DoseExplainerLine(exam, DoseExplainers.DoseText(msv).Replace(" mSv", "", StringComparison.Ordinal), source));
    }

    [RelayCommand]
    private void AddLine() => Lines.Add(new DoseExplainerLine(string.Empty, string.Empty, "Set by your physicist"));

    [RelayCommand]
    private void RemoveLine(DoseExplainerLine? line)
    {
        if (line is not null) Lines.Remove(line);
    }

    /// <summary>The page as it would be published, or null with <see cref="ValidationMessage"/> set.</summary>
    internal DoseExplainerContent? Content()
    {
        if (SelectedUnit is not { } unit) return null;
        var bad = Lines.FirstOrDefault(l => string.IsNullOrWhiteSpace(l.Exam) || l.Msv is null);
        if (bad is not null)
        {
            ValidationMessage = string.IsNullOrWhiteSpace(bad.Exam) ? "Every line needs the exam's name." : $"Enter the dose of {bad.Exam} in mSv, as a number above 0.";
            return null;
        }
        var content = new DoseExplainerContent(PracticeName(), unit.Label, unit.Unit.LastTested?.ToIsoDay(),
            Lines.Select(l => new DoseExplainerRow(l.Exam.Trim(), DoseExplainers.DoseText(l.Msv!.Value), DoseExplainers.Comparison(l.Msv.Value), l.Source.Trim())).ToList());
        ValidationMessage = DoseExplainers.Problem(content);
        return ValidationMessage is null ? content : null;
    }

    [RelayCommand]
    private void PublishPage()
    {
        if (Blocker is { } blocked)
        {
            ValidationMessage = blocked;
            return;
        }
        if (SelectedUnit?.Unit.id is not { } id || Content() is not { } content) return;
        ValidationMessage = Attempt(() => Publish(id, content), "Could not publish the page.");
        if (ValidationMessage is not null) return;
        Stored = DoseExplainers.For(id);
        NotifyUser("Patient dose page", "Published. Save the poster to put it up at the unit.");
    }

    [RelayCommand]
    private void TakeDownPage()
    {
        if (SelectedUnit?.Unit.id is not { } id || !IsPublished) return;
        ValidationMessage = Attempt(() => TakeDown(id), "Could not take the page down.");
        if (ValidationMessage is null) Stored = DoseExplainers.For(id);
    }

    [RelayCommand]
    private async Task SavePosterPdf(Control? anchor)
    {
        if (Address is not { } address || Stored?.Content is not { } content || SelectedUnit is not { } unit) return;
        await TryAsync("Patient dose page", async () =>
        {
            var pdf = await Task.Run(() => DoseExplainerPoster.Pdf(content, address, PracticeBrandManager.LoadLetterhead()));
            var saved = await SavePoster(anchor, $"{GlobalConfig.SafeFileName(unit.Label, "Unit")}_dose poster.pdf", pdf);
            if (saved is not null) NotifyUser("Patient dose page", $"Saved {saved}");
        }, failure: "Could not save the poster.");
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
