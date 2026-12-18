using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One rule being edited: modality (or every modality), interval in months (blank keeps the standard), required tests, reason.</summary>
public partial class SiteTestRuleRow : ObservableObject
{
    public SiteTestRuleRow(IReadOnlyList<string> modalities, SiteTestRule? rule, Action<SiteTestRuleRow> remove)
    {
        Modalities = modalities;
        _modality = rule?.Modality ?? SiteTestRules.EveryModality;
        _interval = rule?.IntervalMonths?.ToString(CultureInfo.CurrentCulture);
        _requiredTests = rule?.RequiredTests;
        _reason = rule?.Reason;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public IReadOnlyList<string> Modalities { get; }
    public IRelayCommand RemoveCommand { get; }

    [ObservableProperty] private string? _modality;
    [ObservableProperty] private string? _interval;
    [ObservableProperty] private string? _requiredTests;
    [ObservableProperty] private string? _reason;

    /// <summary>The rule as typed, or a problem with the interval text.</summary>
    public (SiteTestRule? Rule, string? Problem) Read(int siteId)
    {
        int? months = null;
        if (!string.IsNullOrWhiteSpace(Interval))
        {
            if (!int.TryParse(Interval.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var m) || m > TestSchedule.MaxCustomMonths)
                return (null, $"Enter the interval as a whole number of months from 0 (not scheduled) to {TestSchedule.MaxCustomMonths}, or leave it blank.");
            months = m;
        }

        var modality = string.IsNullOrWhiteSpace(Modality) || Modality == SiteTestRules.EveryModality ? null : Modality;
        return (new SiteTestRule(0, siteId, modality, months, RequiredTests, Reason), null);
    }
}

/// <summary>
/// Test Intervals and Rules… (SWS.07): a site's own test interval per modality (it replaces the standard interval there; a unit's
/// own interval still wins), the test types the site requires and why. The due dates everywhere follow it.
/// </summary>
public partial class SiteTestRulesEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;
    private readonly IReadOnlyList<string> _modalities;

    public SiteTestRulesEditorViewModel(DialogManager dialog, Sites site, IEnumerable<SiteTestRule> rules, IEnumerable<string?> siteModalities)
    {
        _dialog = dialog;
        _siteId = site.SiteID ?? 0;
        Lead = site.Name ?? "Site";
        _modalities = siteModalities.Select(m => Olympus_2.Data.Modalities.Normalize(m) ?? m).Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!)
            .Concat(Olympus_2.Data.Modalities.All).Distinct(StringComparer.OrdinalIgnoreCase).Prepend(SiteTestRules.EveryModality).ToList();
        foreach (var rule in rules) Rows.Add(new SiteTestRuleRow(_modalities, rule, Remove));
        _regionSites = SiteTestRules.SitesInSameRegion(site, EquipmentManager.GetSites());
        var region = Olympus_2.Models.Compliance.RegulationLibrary.FindCode(Olympus_2.Models.Compliance.UnitJurisdiction.CodeOf(site))?.Name;
        CopyToRegionText = $"Also give these rules to the {_regionSites.Count.Plural("other site")} in {region}";
        CopyToRegionHint = "A state rule for every site: a site's rule for the same modality is replaced, its other rules stay. " +
                           string.Join(", ", _regionSites.Take(5).Select(s => s.Name)) + (_regionSites.Count > 5 ? "…" : string.Empty);
    }

    private readonly List<Sites> _regionSites;

    /// <summary>The site has other live sites in its state or region, so the rules can be copied to them (a regional interval).</summary>
    public bool HasRegionSites => _regionSites.Count > 0;

    public string CopyToRegionText { get; }
    public string CopyToRegionHint { get; }

    [ObservableProperty] private bool _copyToRegion;

    public string Lead { get; }
    public ObservableCollection<SiteTestRuleRow> Rows { get; } = new();
    public bool HasNoRows => Rows.Count == 0;

    [ObservableProperty] private string? _validationMessage;

    private void Remove(SiteTestRuleRow row)
    {
        Rows.Remove(row);
        OnPropertyChanged(nameof(HasNoRows));
    }

    [RelayCommand]
    private void AddRule()
    {
        var used = Rows.Select(r => r.Modality).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var row = new SiteTestRuleRow(_modalities, null, Remove) { Modality = _modalities.FirstOrDefault(m => !used.Contains(m)) ?? SiteTestRules.EveryModality };
        Rows.Add(row);
        OnPropertyChanged(nameof(HasNoRows));
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        var rules = new List<SiteTestRule>();
        foreach (var row in Rows)
        {
            var (rule, problem) = row.Read(_siteId);
            if (problem is not null)
            {
                ValidationMessage = problem;
                return;
            }

            rules.Add(rule!);
        }

        if (SiteTestRules.Problem(rules) is { } invalid)
        {
            ValidationMessage = invalid;
            return;
        }

        if (Attempt(() =>
            {
                SiteTestRules.Save(_siteId, rules);
                if (CopyToRegion && rules.Count > 0) SiteTestRules.CopyToSites(_regionSites.Select(s => s.SiteID ?? 0).Where(id => id > 0), rules);
            }, "Could not save the test rules.") is { } failure)
        {
            ValidationMessage = failure;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
