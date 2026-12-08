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
        Items = items.Select(i => new SignCheckRow(i, goToTest is null ? null : () =>
        {
            Close();
            goToTest(i.TestId);
        })).ToList();
    }

    public string Summary { get; }

    /// <summary>The lead of the dialog: how many tests to look at.</summary>
    public string Lead => $"{Items.Count.Plural("test")} may need a note before the record is locked. Go back to add one, or sign as it is.";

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

/// <summary>One line of the check before signing: the test, what is missing, and Go to test.</summary>
public sealed partial class SignCheckRow
{
    private readonly Action? _goTo;

    public SignCheckRow(SignCheckItem item, Action? goTo)
    {
        Item = item;
        _goTo = goTo;
    }

    public SignCheckItem Item { get; }
    public string TestName => Item.TestName;
    public string ProblemText => Item.ProblemText;
    public bool CanGoTo => _goTo is not null;

    [RelayCommand]
    private void GoTo() => _goTo?.Invoke();
}
