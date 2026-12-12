using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Messages;

namespace Olympus_2.ViewModels.Messages;

/// <summary>Search inside Messages (MSG.09) and the Needs reply view sorted by urgency (MSG.06).</summary>
public sealed partial class MessagesViewModel
{
    /// <summary>Words to find in the subjects, site names and message texts (MSG.09).</summary>
    [ObservableProperty] private string _searchText = string.Empty;

    /// <summary>Only rows with a message on or after this day (MSG.09).</summary>
    [ObservableProperty] private DateTime? _searchFromDate;

    /// <summary>Only rows with a message on or before this day (MSG.09).</summary>
    [ObservableProperty] private DateTime? _searchToDate;

    /// <summary>Shows the date range under the search box.</summary>
    [ObservableProperty] private bool _showsSearchDates;

    private DateTime? SearchFrom => SearchFromDate?.Date;
    private DateTime? SearchTo => SearchToDate?.Date;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText) || SearchFromDate is not null || SearchToDate is not null;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSearchFromDateChanged(DateTime? value) => ApplyFilter();

    partial void OnSearchToDateChanged(DateTime? value) => ApplyFilter();

    [RelayCommand]
    private void ClearSearch()
    {
        SearchFromDate = null;
        SearchToDate = null;
        SearchText = string.Empty;
    }

    [RelayCommand]
    private void ToggleSearchDates() => ShowsSearchDates = !ShowsSearchDates;

    /// <summary>The Needs reply chip is for staff: a client account is the one waiting.</summary>
    public static bool ShowsNeedsReply => IsStaff;

    /// <summary>The rows in the Needs reply view's order, each with its answer timer and reasons (MSG.06).</summary>
    private List<ConversationRow> RankByUrgency(IReadOnlyList<ConversationRow> rows)
    {
        var byKey = rows.ToDictionary(r => r.Key);
        var units = _sources?.Units;
        var ranked = MessageTriage.Rank(rows.Select(r => r.Entry), id => units is not null && units.TryGetValue(id, out var unit) ? unit.Modality : null,
            AnswerDays, _now());
        foreach (var row in _allRows) row.Triage = null;
        var result = new List<ConversationRow>();
        foreach (var item in ranked)
        {
            var row = byKey[item.Entry.Key];
            row.Triage = item;
            result.Add(row);
        }
        return result;
    }
}
