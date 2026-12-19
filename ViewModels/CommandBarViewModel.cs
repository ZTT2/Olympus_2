using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The commands an account ran last in the command bar: their IDs, newest first.</summary>
public sealed class CommandBarState
{
    public List<string> Recent { get; set; } = [];
}

/// <summary>Each account's <see cref="CommandBarState"/> on this computer: <c>command-bar.json</c> in the data folder (local, never synced).</summary>
public sealed class CommandBarStore(Func<string> path) : AccountStateStore<CommandBarState>(path, FileName)
{
    public const string FileName = "command-bar.json";

    public static CommandBarStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}

/// <summary>A row of the command bar: the command, the letters of its title that matched, and whether it was used recently.</summary>
public sealed record CommandBarRow(AppCommand Command, IReadOnlyList<int> Matched, bool IsRecent)
{
    public string Title => Command.Title;
    public string Category => IsRecent ? "Recently used" : Command.Category;

    /// <summary>The key that does the same, as bound now, formatted for the current platform; empty when there is none.</summary>
    public string KeyText => Command.Shortcut?.DisplayKeyText ?? string.Empty;

    public bool HasKey => KeyText.Length > 0;

    public LucideIconKind Icon => IsRecent ? LucideIconKind.Clock : Command.Category switch
    {
        AppCommands.PageCategory => LucideIconKind.PanelLeft,
        AppCommands.SettingsCategory => LucideIconKind.Settings,
        AppCommands.HelpCategory => LucideIconKind.BookOpen,
        AppCommands.AccountCategory => LucideIconKind.User,
        _ => LucideIconKind.Zap
    };
}

/// <summary>
/// The command palette (Ctrl+Shift+P, or &gt; in Search): type a few letters of what to do, choose with Up and Down, run with Enter. The list
/// is read each time the bar opens (<see cref="AppCommands.For"/>). With nothing typed, the commands used last come first, then all.
/// </summary>
public sealed partial class CommandBarViewModel : ObservableObject
{
    /// <summary>How many recently used commands lead the list.</summary>
    public const int RecentShown = 5;

    private const int RecentKept = 20;

    private readonly Func<IReadOnlyList<AppCommand>> _commands;
    private readonly Func<int?> _userId;
    private IReadOnlyList<AppCommand> _all = [];
    private List<string> _recent = [];

    public CommandBarViewModel(Func<IReadOnlyList<AppCommand>> commands, Func<int?> userId)
    {
        _commands = commands;
        _userId = userId;
    }

    /// <summary>Where the recently used commands are kept (tests use their own).</summary>
    internal CommandBarStore Store { get; set; } = CommandBarStore.Default;

    [ObservableProperty] private bool _isOpen;

    /// <summary>What is typed in the bar.</summary>
    [ObservableProperty] private string? _query;

    [ObservableProperty] private CommandBarRow? _selected;

    public BulkObservableCollection<CommandBarRow> Rows { get; } = new();

    /// <summary>The text typed matches no command.</summary>
    public bool HasNoMatch => Rows.Count == 0;

    partial void OnQueryChanged(string? value) => Refresh();

    /// <summary>Opens the bar, empty, with the commands the account can run now. Nothing to run: it stays closed.</summary>
    public void Open()
    {
        if (IsOpen) return;
        _all = _commands();
        if (_all.Count == 0) return;
        _recent = _userId() is { } id ? Store.Load(id).Recent : [];
        Query = string.Empty;
        Refresh();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    /// <summary>The shell left the window (sign-out): closed, and nothing of its commands, its words or the account's last use stays.</summary>
    public void Forget()
    {
        Close();
        _all = [];
        _recent = [];
        Query = string.Empty;
        Refresh();
    }

    /// <summary>Moves the highlighted row; past the last row comes the first (and back).</summary>
    public void Move(int step)
    {
        if (Rows.Count == 0) return;
        var index = Selected is null ? -1 : Rows.IndexOf(Selected);
        Selected = Rows[((index + step) % Rows.Count + Rows.Count) % Rows.Count];
    }

    /// <summary>Moves the highlighted row by a page, and stops at the ends.</summary>
    public void MovePage(int step)
    {
        if (Rows.Count == 0) return;
        Selected = Rows[Math.Clamp((Selected is null ? 0 : Rows.IndexOf(Selected)) + step, 0, Rows.Count - 1)];
    }

    /// <summary>Closes the bar, then runs <paramref name="row"/> (or the highlighted row). No row: the bar stays open.</summary>
    public void Run(CommandBarRow? row = null)
    {
        if ((row ?? Selected)?.Command is not { } command || !IsOpen) return;
        Close();
        // Kept before it runs: Sign out leaves no account to keep it for.
        Remember(command.Id);
        command.Execute();
    }

    /// <summary>Records a command run from another surface (such as the unified Search omnibox).</summary>
    internal void RecordRecent(string id)
    {
        if (_userId() is not { } user) return;
        var current = Store.Load(user).Recent;
        Store.Save(user, new CommandBarState { Recent = current.Where(r => r != id).Prepend(id).Take(RecentKept).ToList() });
    }

    internal IReadOnlyList<string> LoadRecent() => _userId() is { } id ? Store.Load(id).Recent : [];

    private void Remember(string id)
    {
        if (_userId() is not { } user) return;
        Store.Save(user, new CommandBarState { Recent = _recent.Where(r => r != id).Prepend(id).Take(RecentKept).ToList() });
    }

    private void Refresh()
    {
        Rows.ReplaceAll(Find(_all, Query, _recent));
        Selected = Rows.FirstOrDefault();
        OnPropertyChanged(nameof(HasNoMatch));
    }

    /// <summary>
    /// The rows for a text: the best match first; equal matches by last use, then the shorter title. Matches far weaker than the best
    /// are left out. Without a text: the recently used commands, then every other command in list order.
    /// </summary>
    internal static List<CommandBarRow> Find(IReadOnlyList<AppCommand> commands, string? query, IReadOnlyList<string> recent)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            var used = recent.Select(id => commands.FirstOrDefault(c => c.Id == id)).OfType<AppCommand>().Take(RecentShown).ToList();
            return used.Select(c => new CommandBarRow(c, [], true))
                .Concat(commands.Except(used).Select(c => new CommandBarRow(c, [], false))).ToList();
        }

        int LastUse(AppCommand command)
        {
            for (var i = 0; i < recent.Count; i++)
                if (recent[i] == command.Id) return i;
            return int.MaxValue;
        }

        var found = commands.Select(c => (Command: c, Match: FuzzyMatch.Match(query, c.Title, c.Aliases)))
            .Where(f => f.Match is not null).Select(f => (f.Command, Match: f.Match!)).ToList();
        if (found.Count == 0) return [];
        var best = found.Max(f => f.Match.Score);
        return found.Where(f => f.Match.Score * 5 >= best * 2)
            .OrderByDescending(f => f.Match.Score).ThenBy(f => LastUse(f.Command)).ThenBy(f => f.Command.Title.Length)
            .Select(f => new CommandBarRow(f.Command, f.Match.Positions, false)).ToList();
    }
}
