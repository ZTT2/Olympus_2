using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Services;
using Olympus_2.Views.Planning;
using ShadUI;

namespace Olympus_2.ViewModels.Planning;

/// <summary>A map app of the Directions dialog: opened by a click, or chosen for the phone's code.</summary>
public sealed record DirectionChoice(DirectionLink Link, IRelayCommand OpenCommand)
{
    public string App => Link.App;
    public override string ToString() => App;
}

/// <summary>
/// Directions… (Q66): the way to a site in Google Maps, Apple Maps or Waze, and a code that opens the same directions on a phone.
/// Nothing opens and nothing is sent until a button is clicked; the code holds the same link. A phone paired with the testing dialog
/// shows the links on its page too.
/// </summary>
public sealed partial class DirectionsViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;

    /// <summary>For tests: opens a link instead of the browser.</summary>
    internal System.Func<string, Task<bool>> Open { get; set; } = url => LauncherService.OpenUrlAsync(ImageSeriesPicker.MainTopLevel(), url);

    public DirectionsViewModel(DialogManager? dialog, Sites site)
    {
        _dialog = dialog;
        Title = $"Directions to {site.Name.TextOr("the site")}";
        Links = DirectionLinks.For(site).Select(l => new DirectionChoice(l, new AsyncRelayCommand(() => OpenLink(l)))).ToList();
        Place = HasLinks ? DirectionLinks.PlaceText(site) : "This site has no address and no map location. Add one in Edit Site.";
        _phoneApp = Links.FirstOrDefault();
        ShowCode();
    }

    public string Title { get; }
    public string Place { get; }
    public IReadOnlyList<DirectionChoice> Links { get; }
    public bool HasLinks => Links.Count > 0;

    /// <summary>The map app the phone's code opens.</summary>
    [ObservableProperty] private DirectionChoice? _phoneApp;

    [ObservableProperty] private Bitmap? _code;
    [ObservableProperty] private string? _errorMessage;

    partial void OnPhoneAppChanged(DirectionChoice? value) => ShowCode();

    private void ShowCode()
    {
        if (PhoneApp is not { } app) return;
        using var stream = new MemoryStream(QrCodes.Png(app.Link.Url));
        Code = new Bitmap(stream);
    }

    private async Task OpenLink(DirectionLink link)
    {
        ErrorMessage = await Open(link.Url) ? null : $"{link.App} could not be opened. Scan the code with a phone instead.";
        if (ErrorMessage is null) _dialog?.Close(this);
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this);

    /// <summary>Opens the dialog for a site on the page's dialog manager; nothing opens when the site is gone.</summary>
    public static void Show(DialogManager dialog, Sites? site)
    {
        if (site is null) return;
        UnitTabDialogs.Ensure<DirectionsView, DirectionsViewModel>(dialog);
        dialog.CreateDialog(new DirectionsViewModel(dialog, site)).Dismissible().Show();
    }
}
