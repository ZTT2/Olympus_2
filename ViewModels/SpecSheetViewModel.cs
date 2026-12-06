using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// A read-only sheet of titled sections in a large dialog over the dimmed page: the expanded Unit details (the unit's own facts and
/// its reference model's values). Its actions close the sheet first, then run (Edit Unit… opens its own dialog).
/// </summary>
public sealed partial class SpecSheetViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public SpecSheetViewModel(DialogManager dialog, string title, string hint, IReadOnlyList<WorkspaceSpecSection> sections,
        IReadOnlyList<(string Label, Action Run)>? actions = null)
    {
        _dialog = dialog;
        Title = title;
        Hint = hint;
        Sections = sections;
        Actions = (actions ?? Array.Empty<(string, Action)>())
            .Select(a => WorkspaceAction.Of(a.Label, () =>
            {
                Close();
                a.Run();
            }))
            .ToList();
    }

    public string Title { get; }
    public string Hint { get; }
    public IReadOnlyList<WorkspaceSpecSection> Sections { get; }
    public IReadOnlyList<WorkspaceAction> Actions { get; }
    public bool HasActions => Actions.Count > 0;

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
