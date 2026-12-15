using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.PastResults;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>One choice over the preview: what a text of the source means.</summary>
public sealed partial class PastQuestionRow : ObservableObject
{
    private readonly Action<PastQuestionRow> _answered;

    internal PastQuestionRow(PastQuestion question, PastOption? selected, Action<PastQuestionRow> answered)
    {
        Question = question;
        _selected = selected;
        _answered = answered;
    }

    public PastQuestion Question { get; }

    public string Title => Question.Kind switch
    {
        PastQuestionKind.Unit => $"Which unit is \"{Question.Text}\"?",
        PastQuestionKind.Test => $"Which {Question.Where} test is \"{Question.Text}\"?",
        _ => $"What does the result \"{Question.Text}\" mean?"
    };

    public string RowsText => Question.Rows.Plural("row");

    public IReadOnlyList<PastOption> Options => Question.Options;

    /// <summary>The answer; null until one is chosen.</summary>
    [ObservableProperty] private PastOption? _selected;

    partial void OnSelectedChanged(PastOption? value)
    {
        if (value is not null) _answered(this);
    }
}

/// <summary>A choice of the preview's date order.</summary>
public sealed record PastDateOrderOption(PastDateOrder Order, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A choice of which rows the preview lists; null lists all.</summary>
public sealed record PastRowFilter(PastRowState? State, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Preview step of an import of past results, shared by Import Past Results (Q37) and Import Provider Report (Q38): the choices
/// the source leaves open, and each row as Ready, Needs a choice, Refused (with the reason) or Left out. Nothing is stored here. The
/// rows are checked off the UI thread; an answer checks them again.
/// </summary>
public sealed partial class PastResultPreviewViewModel : ViewModelBase
{
    /// <summary>The rows the list shows; the rest are counted.</summary>
    public const int MaxShown = 200;

    private readonly PastResultPlanner _planner;
    private readonly PastResultChoices _choices = new();
    private IReadOnlyList<PastResultLine> _lines = Array.Empty<PastResultLine>();
    private bool _again;
    private bool _applying;

    /// <param name="rowWord">What a row of the source is called: "Row" of a spreadsheet, "Line" of a report.</param>
    public PastResultPreviewViewModel(PastResultPlanner planner, string rowWord = "Row")
    {
        _planner = planner;
        RowWord = rowWord;
        _selectedFilter = Filters[0];
    }

    public string RowWord { get; }

    public PastResultPlan? Plan { get; private set; }

    public string Summary => Plan?.Summary ?? "Checking the rows…";

    /// <summary>What the Import button says: how many results it adds, and how many rows it does not ("Import 3 results, leave out 1").</summary>
    public string ImportText => Plan is not { Problem: null } plan ? "Import"
        : $"Import {plan.Ready.Plural("result")}" + (plan.Refused + plan.LeftOut is > 0 and var rest ? $", leave out {rest}" : string.Empty);

    /// <summary>What Import waits for (a row that needs a choice, or no row that is ready), or null.</summary>
    public string? WaitingText => IsBusy ? null : Plan?.Problem;

    public bool CanImport => !IsBusy && Plan is { Problem: null };

    /// <summary>The tests Import adds, one line per unit and day: "CT 1 · 2021-03-04 · 12 results".</summary>
    public string? TestsText => Plan is not { Sessions.Count: > 0 } plan ? null
        : string.Join("\n", plan.Sessions.Take(8).Select(s => $"{s.Unit.Label} · {s.Day.ToIsoDay()} · {s.TestType} · {s.Results.Count.Plural("result")}"))
          + (plan.Sessions.Count > 8 ? $"\nand {(plan.Sessions.Count - 8).Plural("more test")}" : string.Empty);

    public ObservableCollection<PastQuestionRow> Questions { get; } = new();

    public bool HasChoices => Questions.Count > 0 || AsksDateOrder;

    public bool HasOpenQuestions => Questions.Any(q => q.Selected is null);

    /// <summary>Dates such as 3/4/2021 can be two days: the person says which comes first.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasChoices))] private bool _asksDateOrder;

    public IReadOnlyList<PastDateOrderOption> DateOrders { get; } = new[]
    {
        new PastDateOrderOption(PastDateOrder.MonthFirst, "Month first: 3/4/2021 is 4 March"),
        new PastDateOrderOption(PastDateOrder.DayFirst, "Day first: 3/4/2021 is 3 April")
    };

    [ObservableProperty] private PastDateOrderOption? _selectedDateOrder;

    public IReadOnlyList<PastRowFilter> Filters { get; } = new[]
    {
        new PastRowFilter(null, "All rows"), new PastRowFilter(PastRowState.NeedsChoice, "Needs a choice"), new PastRowFilter(PastRowState.Refused, "Refused"),
        new PastRowFilter(PastRowState.Ready, "Ready"), new PastRowFilter(PastRowState.LeftOut, "Left out")
    };

    [ObservableProperty] private PastRowFilter _selectedFilter;

    [ObservableProperty] private IReadOnlyList<PastResultRow> _rows = Array.Empty<PastResultRow>();

    /// <summary>"and 640 more rows" under a long list.</summary>
    [ObservableProperty] private string? _moreText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanImport), nameof(WaitingText))] private bool _isBusy;

    [ObservableProperty] private string? _error;

    /// <summary>The check that runs now or ran last (tests await it).</summary>
    internal Task Checking { get; private set; } = Task.CompletedTask;

    /// <summary>Checks the lines of the source; the answers given before stay when the same question comes again.</summary>
    public Task Show(IReadOnlyList<PastResultLine> lines)
    {
        _lines = lines;
        return Check();
    }

    private Task Check()
    {
        // One check at a time: an answer given while one runs starts another after it, with every answer so far.
        if (IsBusy)
        {
            _again = true;
            return Checking;
        }

        return Checking = CheckNow();
    }

    private async Task CheckNow()
    {
        IsBusy = true;
        do
        {
            _again = false;
            var lines = _lines;
            var choices = new PastResultChoices { DateOrder = _choices.DateOrder };
            foreach (var (key, value) in _choices.Answers) choices.Answers[key] = value;
            PastResultPlan? plan = null;
            Error = await AttemptAsync(async () => plan = await Loader.Heavy(() => _planner.Plan(lines, choices)), "Could not read the units, suites and results to compare with.");
            if (plan is not null) Apply(plan);
        } while (_again);

        IsBusy = false;
    }

    private void Apply(PastResultPlan plan)
    {
        Plan = plan;
        _applying = true;
        AsksDateOrder = plan.AsksDateOrder;
        if (plan.DateOrder is { } order) SelectedDateOrder = DateOrders.First(o => o.Order == order);
        // The rows stay the same objects while the questions do, so an open list does not jump.
        if (!Questions.Select(q => (q.Question.Kind, q.Question.Key, q.Question.Rows, q.Options.Count)).SequenceEqual(plan.Questions.Select(q => (q.Kind, q.Key, q.Rows, q.Options.Count))))
        {
            Questions.Clear();
            foreach (var q in plan.Questions)
                Questions.Add(new PastQuestionRow(q, _choices.Answers.TryGetValue((q.Kind, q.Key), out var value) ? q.Options.FirstOrDefault(o => o.Value == value) : null, Answered));
        }

        _applying = false;
        ShowRows();
        OnPropertyChanged(nameof(Plan));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(ImportText));
        OnPropertyChanged(nameof(TestsText));
        OnPropertyChanged(nameof(HasChoices));
        OnPropertyChanged(nameof(HasOpenQuestions));
    }

    private void ShowRows()
    {
        static int Order(PastRowState state) => state switch { PastRowState.NeedsChoice => 0, PastRowState.Refused => 1, PastRowState.Ready => 2, _ => 3 };
        var rows = (Plan?.Rows ?? Array.Empty<PastResultRow>()).Where(r => SelectedFilter.State is not { } state || r.State == state).OrderBy(r => Order(r.State)).ToList();
        Rows = rows.Take(MaxShown).ToList();
        MoreText = rows.Count > MaxShown ? $"and {(rows.Count - MaxShown).Plural("more row")}" : null;
    }

    partial void OnSelectedFilterChanged(PastRowFilter value) => ShowRows();

    partial void OnSelectedDateOrderChanged(PastDateOrderOption? value)
    {
        if (_applying || value is null || value.Order == _choices.DateOrder) return;
        _choices.DateOrder = value.Order;
        _ = Check();
    }

    private void Answered(PastQuestionRow row)
    {
        if (_applying) return;
        _choices.Answers[(row.Question.Kind, row.Question.Key)] = row.Selected!.Value;
        _ = Check();
    }

    /// <summary>Leaves out the rows of every choice not answered yet.</summary>
    [RelayCommand]
    private Task LeaveOutTheRest()
    {
        foreach (var question in Questions.Where(q => q.Selected is null).ToList()) _choices.Answers[(question.Question.Kind, question.Question.Key)] = null;
        Questions.Clear();   // rebuilt with the answers
        return Check();
    }
}
