using System.Collections.Generic;
using System.ComponentModel;
using Olympus_2.Models.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>One choice in a suite test picker: a suite test's id and its name.</summary>
public sealed record TestChoice(string Id, string Name);

/// <summary>
/// What the block canvas, the properties pane and the palette need from the open draft of a test report template:
/// the layout, the selected block, a way to apply an edit, and the suite tests and sections a block may name.
/// Implemented by <c>TemplateDraftViewModel</c>; it holds no Avalonia type.
/// </summary>
public interface ILayoutHost : INotifyPropertyChanged
{
    /// <summary>The layout being edited. A new object after every applied edit, undo or redo.</summary>
    ReportLayout Layout { get; }

    /// <summary>The id of the selected block, or null when nothing is selected (the properties pane then shows the page and style settings).</summary>
    string? SelectedBlockId { get; set; }

    /// <summary>
    /// Applies the result of a <see cref="LayoutEditor"/> call to the draft (so undo and autosave see it) and returns true;
    /// returns false and changes nothing when <paramref name="edit"/> carries a problem.
    /// </summary>
    bool Apply(LayoutEdit edit);

    /// <summary>True when the draft can be edited (it is a draft template version and the user is an administrator).</summary>
    bool CanEdit { get; }

    /// <summary>The suite tests the template's scope can name (empty for scope Any).</summary>
    IReadOnlyList<TestChoice> TestChoices { get; }

    /// <summary>The suite sections the template's scope can name (empty for scope Any).</summary>
    IReadOnlyList<string> SectionChoices { get; }
}
