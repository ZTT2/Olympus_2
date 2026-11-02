using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

public partial class LoginViewModel : PageViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoginParameters))]
    
    private string _usernameText;
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(LoginParameters))] 
    private string _passwordText;
    
    
    public string[] LoginParameters => new []{UsernameText, PasswordText};
    
   

    
}