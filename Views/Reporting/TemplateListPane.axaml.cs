using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Report Templates page's grouped template list (RPT-02): Enter or a double click on a version row opens it in the designer,
/// Delete on a draft row deletes the draft (after confirmation).
/// </summary>
public partial class TemplateListPane : UserControl
{
    public TemplateListPane()
    {
        InitializeComponent();
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: TemplateVersionRow row } && DataContext is ReportTemplatesViewModel page)
        {
            page.OpenVersionCommand.Execute(row);
            e.Handled = true;
        }
    }

    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not Control { DataContext: TemplateVersionRow row } || DataContext is not ReportTemplatesViewModel page) return;
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            page.OpenVersionCommand.Execute(row);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None && row.State == Models.Testing.Suites.SuiteStates.Draft)
        {
            page.DeleteDraftRowCommand.Execute(row);
            e.Handled = true;
        }
    }
}
