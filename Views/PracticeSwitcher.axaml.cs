using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The open practice with its Switch Practice menu (Q86); finds the main window's view model itself.</summary>
public partial class PracticeSwitcher : UserControl
{
    public PracticeSwitcher()
    {
        InitializeComponent();
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        menu.Opening += (_, _) => menu.ItemsSource = Items(DataContext as MainViewModel);
        SwitchButton.Flyout = menu;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        DataContext = this.FindAncestorOfType<Window>()?.DataContext as MainViewModel;
    }

    /// <summary>One item for each other practice on this computer.</summary>
    internal static MenuItem[] Items(MainViewModel? main) =>
        main is null ? [] : main.OtherPractices.Select(p => new MenuItem
        {
            Header = new TextBlock { Text = p.Name },   // not a string: "_" would make an access key of the next letter
            Icon = new LucideIcon { Kind = LucideIconKind.Building },
            Command = main.SwitchPracticeCommand,
            CommandParameter = p,
        }).ToArray();
}
