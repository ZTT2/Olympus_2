using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites.Formulas;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Edit Formula dialog: edits one formula in a working copy and shows its problems as the text changes. The text is
/// handed back through the apply callback only when Apply is clicked; Cancel leaves the formula unchanged.
/// </summary>
public sealed partial class FormulaDialogViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string> _apply;

    /// <summary>
    /// Opens the dialog on a working copy of <paramref name="text"/>. A null <paramref name="context"/> checks the formula's
    /// syntax only; with a context the formula is also checked against its test, inputs and suite.
    /// </summary>
    public FormulaDialogViewModel(DialogManager dialog, string title, string text, ValidationContext? context, Action<string> apply)
    {
        _dialog = dialog;
        Title = title;
        Context = context;
        _apply = apply;
        _text = text ?? string.Empty;
        Errors = FormulaEditorModel.ErrorsOf(_text, Context);
    }

    /// <summary>The dialog title.</summary>
    public string Title { get; }

    /// <summary>The working copy of the formula; Apply hands it back, Cancel discards it.</summary>
    [ObservableProperty] private string _text = string.Empty;

    /// <summary>What the formula is checked against; null checks the formula's syntax only.</summary>
    public ValidationContext? Context { get; }

    /// <summary>The problems of the working copy; recomputed on every change of <see cref="Text"/>.</summary>
    public IReadOnlyList<FormulaError> Errors { get; private set; }

    /// <summary>The formula-language guide as Markdown, for the reference panel.</summary>
    public string GuideMarkdown => FormulaGuide.Markdown;

    /// <summary>The code examples from the formula-language guide.</summary>
    public IReadOnlyList<string> Examples => FormulaGuide.Examples;

    /// <summary>The formula-language guide as sections (titles and lines without markers), for the reference panel.</summary>
    public IReadOnlyList<GuideSection> GuideSections { get; } = FormulaGuideSections.Parse(FormulaGuide.Markdown);

    partial void OnTextChanged(string value)
    {
        Errors = FormulaEditorModel.ErrorsOf(value, Context);
        OnPropertyChanged(nameof(Errors));
    }

    /// <summary>Hands the working copy to the caller and closes the dialog with success.</summary>
    [RelayCommand]
    private void Apply()
    {
        _apply(Text);
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Closes the dialog without changing the formula.</summary>
    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
