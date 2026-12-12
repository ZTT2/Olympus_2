using Avalonia.Controls;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimPhysics;
using Olympus_2.Views.SimPhysics;

namespace Olympus_2.Views;

public partial class SimPhysicsView : UserControl
{
    public SimPhysicsView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Practise flashcards (SPH.11): the flashcards in a small window of their own, on top, for a few minutes between site visits. It shares
    /// the page's flashcard progress (the same account rows), so a card answered there is not asked again on the page.
    /// </summary>
    private void OnFlashcardWindow(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SimPhysicsViewModel) return;
        var window = new Window
        {
            Title = "Flashcards · Sim Physics",
            Width = 460,
            Height = 640,
            Topmost = true,
            Content = new FlashcardsTab { DataContext = new FlashcardsViewModel() }
        };
        if (TopLevel.GetTopLevel(this) is Window owner) window.Show(owner);
        else window.Show();
    }
}
