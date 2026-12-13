using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.ViewModels;

/// <summary>One row of Settings › Change history (SET.20): when, what changed from what to what, and Undo when it can be put back.</summary>
public sealed partial class SettingsChangeRow(SettingsChange change, string sectionTitle, Action<SettingsChange>? undo)
{
    public SettingsChange Change { get; } = change;
    public string WhenText => Change.When.ToString("g", CultureInfo.CurrentCulture);
    public string SectionTitle { get; } = sectionTitle;
    public string What => Change.What;
    public string ChangeText => $"{Change.Before} → {Change.After}";
    public bool CanUndo => undo is not null;

    /// <summary>Puts the value before this change back (itself a new change in the history).</summary>
    [RelayCommand]
    private void Undo() => undo?.Invoke(Change);
}

/// <summary>
/// Settings › Change history (SET.20): every choice made on the page is recorded (local, per account, the newest 50) with what it
/// was before; Undo puts a change back long after its notice has gone. Settings that can be put back register a setter by key.
/// </summary>
public partial class SettingsViewModel
{
    public const string HistorySection = "history";

    /// <summary>Where the history is kept (tests use their own).</summary>
    internal SettingsHistoryStore HistoryStore { get; set; } = SettingsHistoryStore.Default;

    /// <summary>The recorded changes, newest first.</summary>
    public BulkObservableCollection<SettingsChangeRow> ChangeRows { get; } = new();

    public bool HasChanges => ChangeRows.Count > 0;

    /// <summary>The setters that put a stored value back, by key ("Mode", "kind:QcOutOfLimit:Toast", …).</summary>
    private readonly Dictionary<string, Action<string>> _historySetters = new(StringComparer.Ordinal);

    /// <summary>A setting that can be put back from the history: its key and how to set its stored value.</summary>
    private void RegisterHistorySetter(string key, Action<string> set) => _historySetters[key] = set;

    private void RegisterHistorySetters()
    {
        RegisterHistorySetter("Mode", v => SetMode(v));
        RegisterHistorySetter("Colours", v => SelectColours(v));
        RegisterHistorySetter("Style", v => SelectStyle(v));
        RegisterHistorySetter("Density", v => SetDensity(v));
        RegisterHistorySetter("Colour coding", v => SetColourCoding(v));
        RegisterHistorySetter("Start page", v => SetStartPage(v));
        RegisterHistorySetter("Daily summary", v => DailySummary = bool.Parse(v));
    }

    /// <summary>The setter of a key; notification channels are found by their key's parts.</summary>
    private Action<string>? SetterFor(string? key)
    {
        if (key is null) return null;
        if (_historySetters.TryGetValue(key, out var set)) return set;
        var parts = key.Split(':');
        if (parts is ["kind", var kindName, var channelName] && Enum.TryParse<NotificationKind>(kindName, out var kind)
                                                             && Enum.TryParse<NotificationChannel>(channelName, out var channel))
            return v =>
            {
                LoadSection(NotificationsSection);
                if (NotificationKindChoices.FirstOrDefault(c => c.Kind == kind) is not { } choice) return;
                var on = bool.Parse(v);
                switch (channel)
                {
                    case NotificationChannel.Bell: choice.InBell = on; break;
                    case NotificationChannel.Summary: choice.InSummary = on; break;
                    case NotificationChannel.Toast: choice.AsToast = on; break;
                    default: choice.OnTaskbar = on; break;
                }
            };
        return null;
    }

    /// <summary>
    /// Records a change in the history. <paramref name="key"/> and <paramref name="beforeValue"/> let Undo put it back; without
    /// them the row has no Undo.
    /// </summary>
    internal void RecordChange(string section, string what, string before, string after, string? key = null, string? beforeValue = null)
    {
        if (GlobalConfig.currentUser?.UserId is not { } id || before == after) return;
        var change = new SettingsChange
        {
            When = DateTime.Now, Section = section, What = what, Before = before, After = after, Key = key, BeforeValue = beforeValue
        };
        if (!HistoryStore.Add(id, change)) return;
        if (_loadedSections.Contains(HistorySection)) LoadHistory();
    }

    private void LoadHistory()
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return;
        var titles = _sections.ToDictionary(s => s.Key, s => s.Title, StringComparer.Ordinal);
        ChangeRows.ReplaceAll(HistoryStore.Load(id).Changes.Select(c => new SettingsChangeRow(c,
            titles.TryGetValue(c.Section, out var t) ? t : c.Section,
            c.BeforeValue is not null && SetterFor(c.Key) is not null ? UndoFromHistory : null)));
        OnPropertyChanged(nameof(HasChanges));
    }

    private void UndoFromHistory(SettingsChange change)
    {
        if (change.BeforeValue is not { } value || SetterFor(change.Key) is not { } set) return;
        Try("Settings", () => set(value), $"{change.What} is back to {change.Before}", "That change could not be undone.");
    }

    /// <summary>Clear History: forgets the recorded changes of this account on this computer (nothing else changes).</summary>
    [RelayCommand]
    private void ClearHistory()
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return;
        HistoryStore.Save(id, new SettingsHistoryState());
        LoadHistory();
    }
}
