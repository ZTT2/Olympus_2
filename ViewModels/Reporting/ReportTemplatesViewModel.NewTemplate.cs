using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>The New template side sheet of the Report Templates page (RPT-10).</summary>
public partial class ReportTemplatesViewModel
{
    /// <summary>The New template side sheet.</summary>
    public SideSheetState<NewTemplateEditorViewModel> Sheet { get; } = new();

    /// <summary>New template (Ctrl+N): opens the side sheet; after Create the list reloads and the new draft opens in the designer.</summary>
    [RelayCommand]
    private void NewTemplate()
    {
        if (Sheet.IsOpen) return;
        var editor = new NewTemplateEditorViewModel(NewTemplateEditorViewModel.SourcesOf(List.Groups), List.PickOpenPath) { Sheet = Sheet };
        Sheet.Open(editor, (closed, saved) =>
        {
            if (!saved || closed.CreatedVersionId is not { } id) return;
            List.Reload();
            List.Message = $"Template {closed.Name.Trim()} created.";
            if (List.DraftRowOf(id) is { } row) OpenVersion(row);
        });
    }
}
