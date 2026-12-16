using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Services;
using Olympus_2.Services.Money;
using Olympus_2.Views.Money;
using ShadUI;

namespace Olympus_2.ViewModels.Money;

/// <summary>A unit in the capital plan's list.</summary>
public sealed record CapitalPlanItem(CapitalPlanUnit Unit, bool ShowsSite)
{
    public string Title => Unit.MakeModel.NullIfBlank() ?? Unit.Modality;
    public string Caption => string.Join(" · ", new[] { ShowsSite ? Unit.SiteName : null, Unit.Modality, Unit.Room, Unit.SerialNumber is { Length: > 0 } s ? $"S/N {s}" : null }.Where(t => !string.IsNullOrWhiteSpace(t)));
    public string Age => Unit.AgeText;
    public string Support => Unit.SupportText;
    public string Trend => Unit.Trend.Text;
    public string ReplaceBy => Unit.ReplaceByText;
    public string AccessibleName => $"{Title}, {Caption}. Age: {Age}. End of support: {Support}. Replace by: {ReplaceBy}";
}

/// <summary>
/// The capital plan of a site or a site group (Q94): each unit's age, end of support, failure trend and replace-by year, saved as a PDF for the
/// client. Staff type an end of support with its source, or another year with a reason; nothing is guessed.
/// </summary>
public sealed partial class CapitalPlanViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<CapitalPlan> _build;
    private readonly Action<string, string> _notify;
    private CapitalPlan? _plan;

    public CapitalPlanViewModel(DialogManager dialog, string name, Func<CapitalPlan> build, Action<string, string> notify)
    {
        (_dialog, Name, _build, _notify) = (dialog, name, build, notify);
        Read(null);
    }

    public string Name { get; }
    public ObservableCollection<CapitalPlanItem> Units { get; } = [];
    public bool HasUnits => Units.Count > 0;
    public bool HasNoUnits => Units.Count == 0;
    public bool CanEdit => ClientAccess.CanEdit(GlobalConfig.currentUser);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedTitle), nameof(RuleText), nameof(SupportText))] private CapitalPlanItem? _selected;
    [ObservableProperty] private DateTime? _endOfSupport;
    [ObservableProperty] private string _source = string.Empty;
    [ObservableProperty] private string _replaceByYear = string.Empty;
    [ObservableProperty] private string _reason = string.Empty;
    [ObservableProperty] private string? _validationMessage;

    public bool HasSelected => Selected is not null;
    public string SelectedTitle => Selected is { } s ? $"{s.Title} · {s.Caption}" : string.Empty;
    public string RuleText => Selected is { } s ? $"Replace by: {(s.Unit.ReplaceByYear is null ? "not known" : s.ReplaceBy)}. {s.Unit.ReplaceByRule}" : string.Empty;
    public string SupportText => Selected?.Unit.Support is { } e ? $"End of support {e.Text}. {e.Source}" : "End of support: not known. Type it here, or on the reference model for every unit of the model.";

    private void Read(int? select)
    {
        ValidationMessage = Attempt(() => _plan = _build(), "Could not read the units.");
        Units.Clear();
        if (_plan is { } plan)
        {
            var several = plan.Units.Select(u => u.SiteId).Distinct().Count() > 1;
            foreach (var unit in plan.Units) Units.Add(new CapitalPlanItem(unit, several));
        }

        Selected = Units.FirstOrDefault(u => u.Unit.UnitId == select) ?? Units.FirstOrDefault();
        OnPropertyChanged(nameof(HasUnits));
        OnPropertyChanged(nameof(HasNoUnits));
    }

    partial void OnSelectedChanged(CapitalPlanItem? value)
    {
        var plan = value is null ? null : ReplacementPlans.Get(value.Unit.UnitId);
        (EndOfSupport, Source, Reason) = (plan?.EndOfSupport, plan?.EndOfSupportSource ?? string.Empty, plan?.ReplaceByReason ?? string.Empty);
        ReplaceByYear = plan?.ReplaceByYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>Saves what is typed for the unit; empty fields take the typed value off, so the reference data and the rule count again.</summary>
    [RelayCommand]
    private void SaveUnit()
    {
        if (Selected is not { } item) return;
        ValidationMessage = Attempt(() =>
        {
            int? year = ReplaceByYear.NullIfBlank() is not { } typed ? null
                : int.TryParse(typed.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : throw new ArgumentException("Type the year with four digits, for example 2030.");
            ReplacementPlans.Save(new ReplacementPlan(item.Unit.UnitId, EndOfSupport, Source.NullIfBlank(), year, Reason.NullIfBlank()));
        }, "Could not save the plan.");
        if (ValidationMessage is null) Read(item.Unit.UnitId);
    }

    /// <summary>Test seam: where the PDF is saved.</summary>
    internal Func<string, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } = (name, produce) => ExportService.SaveAsync(null, "Save Capital Plan", name, ExportService.PdfFile, produce);

    [RelayCommand]
    private async Task SavePdfAsync()
    {
        if (_plan is not { } plan) return;
        string? saved = null;
        ValidationMessage = await AttemptAsync(async () => saved = await SaveFile(CapitalPlanPdf.FileName(plan), () => Task.Run(() => CapitalPlanPdf.Generate(plan, PracticeBrandManager.LoadLetterhead()))), "Could not save the PDF.");
        if (saved is null) return;
        _notify("Capital Plan", $"Saved {saved}");
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, string name, Func<IReadOnlyCollection<int>> sites, Action<string, string> notify)
    {
        UnitTabDialogs.Ensure<CapitalPlanView, CapitalPlanViewModel>(dialog);
        dialog.CreateDialog(new CapitalPlanViewModel(dialog, name, () => CapitalPlan.Build(name, sites(), DateTime.Today), notify)).Show();
    }
}
