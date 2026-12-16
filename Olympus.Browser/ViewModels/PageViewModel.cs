using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;

namespace Olympus.Browser.ViewModels;

/// <summary>The sections of the navigation; a unit's page belongs to <see cref="Units"/>.</summary>
public enum BrowserPage
{
    Dashboard,
    Units,
    Messages
}

/// <summary>
/// A page of the signed-in app and its loading, empty and error states. The first load shows "Loading…"; a later one keeps the
/// page's content on screen. A load that fails says why: in place of the content when there is none, else above it.
/// </summary>
public abstract partial class PageViewModel : ObservableObject
{
    private int _load;

    public abstract BrowserPage BrowserPage { get; }

    public abstract string Title { get; }

    /// <summary>One line under the title: what the page is for.</summary>
    public abstract string Lead { get; }

    /// <summary>The desktop page whose colour and icon this page has (<c>PageHues</c> in Olympus.Look).</summary>
    public string Hue => HueOf(BrowserPage);

    public static string HueOf(BrowserPage page) => page switch
    {
        BrowserPage.Dashboard => "ClientDashboard",
        BrowserPage.Units => "ClientReportViewer",
        _ => "Messages"
    };

    /// <summary>The sentence shown when there is nothing to list.</summary>
    public virtual string EmptyText => "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLoading), nameof(ShowsRefreshing))]
    public partial bool IsLoading { get; private set; }

    /// <summary>The page has read its data at least once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLoading), nameof(ShowsRefreshing), nameof(ShowsContent), nameof(ShowsEmpty))]
    public partial bool IsLoaded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsContent), nameof(ShowsEmpty))]
    public partial bool IsEmpty { get; private set; }

    /// <summary>Why the last load failed; null when it did not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string? Problem { get; private set; }

    public bool ShowsLoading => IsLoading && !IsLoaded;
    public bool ShowsRefreshing => IsLoading && IsLoaded;
    public bool ShowsContent => IsLoaded && !IsEmpty;
    public bool ShowsEmpty => IsLoaded && IsEmpty;
    public bool HasProblem => Problem is not null;

    /// <summary>Reads the page's data; <paramref name="isCurrent"/> is false once a newer load has started. True: there is something to show.</summary>
    protected abstract Task<bool> ReadAsync(Func<bool> isCurrent);

    /// <summary>Reads the page's data again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task ReloadAsync()
    {
        var load = ++_load;
        IsLoading = true;
        Problem = null;
        try
        {
            var any = await ReadAsync(() => load == _load);
            if (load != _load) return;
            IsEmpty = !any;
            IsLoaded = true;
        }
        catch (SessionOverException)
        {
            // The shell has already gone back to the sign-in page.
        }
        catch (Exception e)
        {
            if (load == _load) Problem = SentenceFor(e);
        }
        finally
        {
            if (load == _load) IsLoading = false;
        }
    }

    /// <summary>Back inside the page (a phone's open conversation). True: handled, the shell stays on this page.</summary>
    public virtual bool GoBack() => false;

    /// <summary>The person reads a <see cref="ClientProblemException"/>'s own sentence; anything else is a fault in the page and goes to the browser console.</summary>
    protected static string SentenceFor(Exception e)
    {
        if (e is ClientProblemException) return e.Message;
        Console.Error.WriteLine(e);
        return PageText.Unexpected;
    }
}
