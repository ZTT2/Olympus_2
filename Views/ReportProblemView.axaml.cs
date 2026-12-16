using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>Report a Problem… (Q23).</summary>
public partial class ReportProblemView : UserControl
{
    public ReportProblemView() => InitializeComponent();

    private void OnPictureTapped(object? sender, TappedEventArgs e) => (DataContext as ReportProblemViewModel)?.TogglePictureSizeCommand.Execute(null);
}
