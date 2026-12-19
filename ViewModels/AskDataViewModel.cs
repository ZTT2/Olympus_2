using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Ask;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// *Ask your data…* (B5.29): a question box over the whitelisted, read-only views of <see cref="AskData"/>. The question becomes one query
/// (the rules, or the Claude API with a key, marked AI-made), the query is always shown, and the result is a table of at most
/// <see cref="AskData.MaxResultRows"/> rows. The person may also edit the query and run it again; the same checks and the read-only
/// copy apply.
/// </summary>
public sealed partial class AskDataViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly Func<int?> _accessLevel;
    private readonly Func<string> _connectionString;
    private readonly Func<string, CancellationToken, Task<AskQuery?>> _read;

    public AskDataViewModel(DialogManager? dialog, Func<int?>? accessLevel = null, Func<string>? connectionString = null,
        Func<string, CancellationToken, Task<AskQuery?>>? read = null)
    {
        _dialog = dialog;
        _accessLevel = accessLevel ?? (() => GlobalConfig.currentUser?.AccessLevel);
        _connectionString = connectionString ?? (() => GlobalConfig.ConnectionString);
        _read = read ?? ((q, c) => AskDataReader.ReadAsync(q, c));
    }

    public string Title => "Ask your data";

    public string Lead => "Ask in plain words, for example: how many CT units at North Clinic, open follow-ups by site, failed tests in 2026 by physicist.";

    public string ViewsText => "Reads only: " + string.Join(", ", System.Linq.Enumerable.Select(AskData.Views, v => v.Name)) + ". Never accounts, prices or settings.";

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AskCommand))] private string _question = string.Empty;

    /// <summary>The query that was run, always shown; the person may edit it and press Run Query.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RunQueryCommand))] private string _sql = string.Empty;

    /// <summary>"Written by the rules" / "Written by the Claude API (AI-made): check it before you rely on it".</summary>
    [ObservableProperty] private string? _origin;

    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _resultNote;
    [ObservableProperty] private bool _isWorking;

    /// <summary>A result table is showing.</summary>
    [ObservableProperty] private bool _hasResult;

    public ObservableCollection<string> Columns { get; } = [];
    public ObservableCollection<IReadOnlyList<string>> Rows { get; } = [];

    private bool CanAsk => !IsWorking && !string.IsNullOrWhiteSpace(Question);

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private async Task Ask()
    {
        if (!AskData.MayAsk(_accessLevel())) { Message = "Only staff accounts can ask questions of the data."; return; }
        Message = null;
        IsWorking = true;
        try
        {
            var query = await _read(Question, CancellationToken.None);
            if (query is null || query.Sql.Length == 0)
            {
                Message = "I could not turn that into a query. Try words like units, sites, tests, follow-ups or service calls, with a modality, a site (at …), a year (in 2026) or a grouping (by site).";
                return;
            }

            Sql = query.Sql;
            Origin = query.WrittenByAi
                ? "Written by the Claude API (AI-made). Only your question's words were sent, never your data. Read the query before you rely on the answer."
                : "Written by Olympus's rules" + (query.Note is null ? "." : "; " + query.Note + ".");
            await RunAsync();
        }
        finally
        {
            IsWorking = false;
        }
    }

    private bool CanRun => !IsWorking && !string.IsNullOrWhiteSpace(Sql);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunQuery()
    {
        IsWorking = true;
        try
        {
            Origin = "The query was edited by you.";
            await RunAsync();
        }
        finally
        {
            IsWorking = false;
        }
    }

    private async Task RunAsync()
    {
        var (connection, level, sql) = (_connectionString(), _accessLevel(), Sql);
        try
        {
            var table = await Task.Run(() => AskData.Run(connection, level, sql));
            Columns.Clear();
            Rows.Clear();
            foreach (var c in table.Columns) Columns.Add(c);
            foreach (var r in table.Rows) Rows.Add(r);
            ResultNote = table.Truncated ? $"Showing the first {AskData.MaxResultRows} rows." : $"{table.Rows.Count} {(table.Rows.Count == 1 ? "row" : "rows")}.";
            Message = null;
            HasResult = true;
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Message = e.Message;
        }
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this);

    public static void Open(DialogManager dialog)
    {
        UnitTabDialogs.Ensure<Views.AskDataView, AskDataViewModel>(dialog);
        dialog.CreateDialog(new AskDataViewModel(dialog)).Dismissible().Show();
    }
}
