using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// Regulatory limits (authority limits): limits a regulator or another body sets beside the practice's own, each with who sets it, where it applies and its
// citation. The testing dialog gives each a verdict (Meets, Marginal, Does not meet); a regulatory one not met fails the result.
public sealed partial class TestEditorViewModel
{
    private ObservableCollection<AuthorityLimitRow> _authorityRows = new();
    private List<SuiteAuthorityLimit>? _authorityRowsFor;

    /// <summary>The test's authority limits as rows; the same rows while the list is unchanged, so typing keeps its place.</summary>
    public ObservableCollection<AuthorityLimitRow> AuthorityLimitRows
    {
        get
        {
            var limits = Test.AuthorityLimits;
            if (!ReferenceEquals(limits, _authorityRowsFor) || _authorityRows.Count != (limits?.Count ?? 0))
            {
                _authorityRowsFor = limits;
                _authorityRows = new ObservableCollection<AuthorityLimitRow>((limits ?? new List<SuiteAuthorityLimit>()).Select(l => new AuthorityLimitRow(l, AuthorityEdited, RemoveAuthorityLimit)));
            }

            return _authorityRows;
        }
    }

    public bool HasAuthorityLimits => Test.AuthorityLimits is { Count: > 0 };

    /// <summary>Regulatory limits are for numeric tests: a checklist has none and an Informational test has no limits at all.</summary>
    public bool CanHaveAuthorityLimits => !Test.IsChecklist && !Test.IsInformational;

    /// <summary>Add Regulatory Limit: a new row for the state of most of the practice's sites is left to the author; it starts with no jurisdiction.</summary>
    [RelayCommand]
    private void AddAuthorityLimit()
    {
        if (!CanHaveAuthorityLimits) return;
        (Test.AuthorityLimits ??= new List<SuiteAuthorityLimit>()).Add(new SuiteAuthorityLimit { Authority = "State", Limits = new SuiteLimits() });
        LastEditedField = nameof(AddAuthorityLimit);
        Edited();
    }

    private void RemoveAuthorityLimit(AuthorityLimitRow row)
    {
        if (Test.AuthorityLimits is null || !Test.AuthorityLimits.Remove(row.Limit)) return;
        if (Test.AuthorityLimits.Count == 0) Test.AuthorityLimits = null;
        LastEditedField = nameof(RemoveAuthorityLimit);
        Edited();
    }

    private void AuthorityEdited()
    {
        LastEditedField = nameof(AuthorityLimitRows);
        Edited();
    }
}

/// <summary>A jurisdiction as the regulatory limit's picker lists it: "Everywhere", "United States", "Texas".</summary>
public sealed record LimitJurisdiction(string? Code, string Title)
{
    public const string Everywhere = "Everywhere (no jurisdiction)";

    /// <summary>Everywhere, then each country followed by its regions.</summary>
    public static IReadOnlyList<LimitJurisdiction> All { get; } = Build();

    private static List<LimitJurisdiction> Build()
    {
        var list = new List<LimitJurisdiction> { new(null, Everywhere) };
        foreach (var country in RegulationLibrary.Countries)
        {
            list.Add(new LimitJurisdiction(country.Code, country.CountryTitle));
            list.AddRange(RegulationLibrary.RegionsOf(country.Code).Select(r => new LimitJurisdiction(r.Code, r.Name)));
        }

        return list;
    }

    public override string ToString() => Title;
}

/// <summary>One regulatory limit being edited: who sets it, where, its limits and citation, and whether it is the law or advice.</summary>
public sealed partial class AuthorityLimitRow : ObservableObject
{
    private readonly Action _edited;

    public AuthorityLimitRow(SuiteAuthorityLimit limit, Action edited, Action<AuthorityLimitRow> remove)
    {
        Limit = limit;
        _edited = edited;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public SuiteAuthorityLimit Limit { get; }
    public IRelayCommand RemoveCommand { get; }
    public IReadOnlyList<LimitJurisdiction> Jurisdictions => LimitJurisdiction.All;

    public string Authority { get => Limit.Authority; set => Set(Limit.Authority, value ?? string.Empty, v => Limit.Authority = v); }

    public LimitJurisdiction? Jurisdiction
    {
        get => Jurisdictions.FirstOrDefault(j => string.Equals(j.Code, Limit.Jurisdiction, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is null || string.Equals(value.Code, Limit.Jurisdiction, StringComparison.OrdinalIgnoreCase)) return;
            var named = Limit.Authority.Length == 0 || Limit.Authority == "State" || Jurisdictions.Any(j => j.Title == Limit.Authority);
            Limit.Jurisdiction = value.Code;
            if (named && value.Code is not null) Limit.Authority = value.Title;   // "Texas" until the author names it otherwise
            OnPropertyChanged(nameof(Authority));
            Changed();
        }
    }

    public string Min { get => Limit.Limits.Min ?? string.Empty; set => Set(Limit.Limits.Min ?? string.Empty, value ?? string.Empty, v => Limit.Limits.Min = Blank(v)); }
    public string Max { get => Limit.Limits.Max ?? string.Empty; set => Set(Limit.Limits.Max ?? string.Empty, value ?? string.Empty, v => Limit.Limits.Max = Blank(v)); }
    public string Citation { get => Limit.Citation ?? string.Empty; set => Set(Limit.Citation ?? string.Empty, value ?? string.Empty, v => Limit.Citation = Blank(v)); }

    /// <summary>Advisory: shown with a verdict and asks for the physicist's call, but does not fail the result.</summary>
    public bool Advisory { get => !Limit.Regulatory; set => Set(!Limit.Regulatory, value, v => Limit.Regulatory = !v); }

    private void Set<T>(T current, T value, Action<T> apply)
    {
        if (Equals(current, value)) return;
        apply(value);
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(string.Empty);
        _edited();
    }

    private static string? Blank(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
