using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The check before signing: the tests of a completed test session that a reviewer would ask about (<see cref="SignCheck"/>),
/// shown before Sign Test. Go back closes it; Sign anyway goes on to Sign Test; Go to test opens the testing dialog on that test.
/// </summary>
public sealed partial class SignCheckViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action _signAnyway;

    /// <param name="dialog">The page's dialog manager, which shows this dialog.</param>
    /// <param name="summary">The test session, as Sign Test names it ("Annual survey of 2026-03-01 · Pass").</param>
    /// <param name="items">What the check found; one line each.</param>
    /// <param name="signAnyway">Opens Sign Test (after this dialog has closed).</param>
    /// <param name="goToTest">Opens the testing dialog on a test, by id (after this dialog has closed); null hides Go to test.</param>
    public SignCheckViewModel(DialogManager dialog, string summary, IReadOnlyList<SignCheckItem> items, Action signAnyway,
        Action<string>? goToTest = null)
    {
        _dialog = dialog;
        _signAnyway = signAnyway;
        Summary = summary;
        Items = items.Select(i => new SignCheckRow(i, goToTest is null || i.IsSessionLine ? null : () =>
        {
            Close();
            goToTest(i.TestId);
        })).ToList();
    }

    /// <summary>
    /// The check before Sign all: the lines of several test sessions, under one heading per test session (its unit and test).
    /// Sign anyway signs them all; Go back signs none. There is no Go to test (the plan opens a test from its own list).
    /// </summary>
    /// <param name="dialog">The dialog manager that shows this dialog.</param>
    /// <param name="summary">What is about to be signed ("3 tests completed at General Hospital today").</param>
    /// <param name="groups">What the check found, by test session; a session with nothing found is left out.</param>
    /// <param name="signAnyway">Signs them all (after this dialog has closed).</param>
    public SignCheckViewModel(DialogManager dialog, string summary, IReadOnlyList<SignCheckGroup> groups, Action signAnyway)
    {
        _dialog = dialog;
        _signAnyway = signAnyway;
        Summary = summary;
        _sessions = groups.Count(g => g.Items.Any(i => !i.IsSessionLine));
        Items = groups.SelectMany(g => g.Items.Select((i, n) => new SignCheckRow(i, null, n == 0 ? g.Heading : null))).ToList();
    }

    /// <summary>The number of test sessions in a Sign all check; null for one test session.</summary>
    private readonly int? _sessions;

    public string Summary { get; }

    /// <summary>The lead of the dialog: how many tests to look at.</summary>
    public string Lead
    {
        get
        {
            var photos = Items.Any(i => i.Item.IsPhotos);
            var tests = Items.Count(i => !i.Item.IsSessionLine);
            if (tests == 0)
                return _sessions is null
                    ? "This test has photos that are not sent yet. Go back to send them first, or sign as it is."
                    : "There are photos that are not sent yet. Go back to send them first, or sign them all as they are.";
            var lead = _sessions is { } sessions
                ? $"{tests.Plural("test")} in {sessions.Plural("test session")} may need a note before the records are locked. Go back to add one, or sign them all as they are."
                : $"{tests.Plural("test")} may need a note before the record is locked. Go back to add one, or sign as it is.";
            return photos ? lead + " Some photos are not sent yet." : lead;
        }
    }

    public IReadOnlyList<SignCheckRow> Items { get; }

    /// <summary>The answer the user gave: true for Sign anyway, false for Go back or Go to test; null while open.</summary>
    public bool? Result { get; private set; }

    [RelayCommand]
    private void GoBack()
    {
        Result = false;
        _dialog.Close(this);
    }

    [RelayCommand]
    private void SignAnyway()
    {
        Result = true;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
        _signAnyway();
    }

    private void Close()
    {
        Result = false;
        _dialog.Close(this);
    }
}

/// <summary>The lines the check before signing found in one test session of a Sign all, under a heading (unit and test).</summary>
public sealed record SignCheckGroup(string Heading, IReadOnlyList<SignCheckItem> Items);

/// <summary>One line of the check before signing: the test, what is missing, and Go to test.</summary>
public sealed partial class SignCheckRow
{
    private readonly Action? _goTo;

    /// <param name="item">The test and what is missing.</param>
    /// <param name="goTo">Opens the test; null hides Go to test.</param>
    /// <param name="heading">In a Sign all, the test session's heading on its first line; otherwise null.</param>
    public SignCheckRow(SignCheckItem item, Action? goTo, string? heading = null)
    {
        Item = item;
        _goTo = goTo;
        Heading = heading;
    }

    public SignCheckItem Item { get; }

    /// <summary>The unit and test above the first line of a test session in a Sign all; null on other lines.</summary>
    public string? Heading { get; }
    public bool HasHeading => Heading is not null;
    public string TestName => Item.TestName;
    public string ProblemText => Item.ProblemText;
    public bool CanGoTo => _goTo is not null;

    [RelayCommand]
    private void GoTo() => _goTo?.Invoke();
}
