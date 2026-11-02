using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class MainViewModel : PageViewModel
{
    [ObservableProperty] private PageViewModel _currentPage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsersName))]
    private User _currentUser;


    [ObservableProperty] private DialogManager _dialog;

    private readonly PageFactory _pageFactory;

    [ObservableProperty] private ToastManager _toastManager;

    

    public MainViewModel(PageFactory pageFactory)
    {
        _pageFactory = pageFactory;
        _dialog = new DialogManager();
        _toastManager = new ToastManager();
        GoToLogin();
    }


    public string UsersName => String.IsNullOrWhiteSpace(CurrentUser.Title) ? string.Concat(CurrentUser.FirstName, " ", CurrentUser.LastName):
        string.Concat(CurrentUser.FirstName, " ", CurrentUser.LastName, ", ", CurrentUser.Title);

    [RelayCommand]
    private void GoToLogin()
    {
        CurrentPage = _pageFactory.GetPageViewModel(ApplicationPageNames.Login);
    }


    [RelayCommand]
    private void GoToHome()
    {
        CurrentPage = _pageFactory.GetPageViewModel(ApplicationPageNames.Home);
    }
    
    [RelayCommand]
    private void ExitApplicationDialog()
    {
        _dialog.CreateDialog(
            "Exiting Application", "Are you sure you want to exit the application?").WithPrimaryButton(
            "Exit Application", () => Environment.Exit(0),
            DialogButtonStyle.Destructive).WithCancelButton("Cancel").Show();
    }

    [RelayCommand]
    private void Login(object? Parameters)
    {
        var parameters = Parameters == null ? new[] { "", "" } : Parameters as string[];
        
        var username = parameters[0];
        var password = parameters[1];
        
        if (username == "" || username == null)
        {
            ToastManager.CreateToast("Login failed")
                .WithContent("Username cannot be blank")
                .WithDelay(1.5)
                .OnBottomRight()
                .Show();
        }

        else if (password == "" || password == null)
        {
            ToastManager.CreateToast("Login failed")
                .WithContent("Password cannot be blank")
                .WithDelay(1.5)
                .OnBottomRight()
                .Show();
        }
        else
        {
            if (UserAuthentication.TryLogin(username, password, GlobalConfig.appState))
            {
                CurrentUser = GlobalConfig.currentUser;
                GoToHome();
            }
        }
        
    }
}