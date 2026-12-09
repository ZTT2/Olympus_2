using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// Record due checks (QC-04). Enter in a value box records that row (Ctrl+Enter is the sheet's Record all); the cursor then
/// goes to the next row's box that still takes a value.
/// </summary>
public partial class QcDueSheetFields : UserControl
{
    public QcDueSheetFields()
    {
        InitializeComponent();
    }

    private async void OnValueKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        if (sender is not TextBox { DataContext: QcCheckRow row } || DataContext is not QcDueSheetViewModel sheet) return;
        e.Handled = true;
        if (!await sheet.Page.RecordCheckAsync(row)) return;
        Dispatcher.UIThread.Post(() => FocusAfter(sheet, row), DispatcherPriority.Background);
    }

    /// <summary>The first box after <paramref name="row"/> (in list order) that is still shown.</summary>
    private void FocusAfter(QcDueSheetViewModel sheet, QcCheckRow row)
    {
        var index = sheet.Rows.ToList().IndexOf(row);
        var next = DueRows.GetVisualDescendants().OfType<TextBox>()
            .Where(b => b.Classes.Contains("QcDueValue") && b.IsEffectivelyVisible && b.DataContext is QcCheckRow r && sheet.Rows.ToList().IndexOf(r) > index)
            .OrderBy(b => sheet.Rows.ToList().IndexOf((QcCheckRow)b.DataContext!))
            .FirstOrDefault();
        next?.Focus();
        next?.BringIntoView();
    }
}
