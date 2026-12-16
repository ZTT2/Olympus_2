using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser.Views;

/// <summary>The Messages page. A conversation opens at its newest message.</summary>
public sealed partial class MessagesView : UserControl
{
    private MessagesViewModel? _page;

    public MessagesView()
    {
        AvaloniaXamlLoader.Load(this);
        ComposingText.Follow(this.FindControl<TextBox>("ReplyBox")!, word => (DataContext as MessagesViewModel)?.ComposingText = word);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _page?.PropertyChanged -= OnPageChanged;
        _page = DataContext as MessagesViewModel;
        _page?.PropertyChanged += OnPageChanged;
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MessagesViewModel.Messages)) return;
        // After the new messages have their place, so the end is the real end.
        Dispatcher.UIThread.Post(() => this.FindControl<ScrollViewer>("ThreadScroll")?.ScrollToEnd(), DispatcherPriority.Background);
    }
}
