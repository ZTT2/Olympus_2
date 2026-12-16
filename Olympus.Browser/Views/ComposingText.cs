using System;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;

namespace Olympus.Browser.Views;

/// <summary>
/// The word a phone's keyboard is still composing: a text box shows it underlined but has it in <c>Text</c> only after a space or another
/// press, so a search or a Send button that reads <c>Text</c> alone would not see the last word.
/// </summary>
internal static class ComposingText
{
    /// <summary>Calls <paramref name="changed"/> with the word, or an empty text when there is none.</summary>
    public static void Follow(TextBox box, Action<string> changed) => box.TemplateApplied += (_, e) =>
    {
        if (e.NameScope.Find<TextPresenter>("PART_TextPresenter") is not { } presenter) return;
        presenter.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextPresenter.PreeditTextProperty) changed(presenter.PreeditText ?? "");
        };
    };
}
