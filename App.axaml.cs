using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var collection = new ServiceCollection();
        collection.AddSingleton<MainViewModel>();
        collection.AddSingleton<HomeViewModel>();
        collection.AddTransient<LoginViewModel>();
        collection.AddTransient<EquipmentManagerViewModel>();
        collection.AddTransient<DashboardViewModel>();
        collection.AddSingleton<DialogManager>();
        collection.AddSingleton<ResourceViewModel>();
        collection.AddTransient<ShieldingViewModel>();
        collection.AddTransient<AdminViewModel>();
        collection.AddTransient<SettingsViewModel>();
        collection.AddTransient<ClientReportViewerViewModel>();

        collection.AddSingleton<Func<ApplicationPageNames, PageViewModel>>(x => names => names switch
        {
            ApplicationPageNames.Login => x.GetRequiredService<LoginViewModel>(),
            ApplicationPageNames.Home => x.GetRequiredService<HomeViewModel>(),
            ApplicationPageNames.Dashboard => x.GetRequiredService<DashboardViewModel>(),
            ApplicationPageNames.EquipmentManager => x.GetRequiredService<EquipmentManagerViewModel>(),
            ApplicationPageNames.Resource => x.GetRequiredService<ResourceViewModel>(),
            ApplicationPageNames.Shielding => x.GetRequiredService<ShieldingViewModel>(),
            ApplicationPageNames.Admin => x.GetRequiredService<AdminViewModel>(),
            ApplicationPageNames.Settings => x.GetRequiredService<SettingsViewModel>(),
            ApplicationPageNames.ClientReportViewer => x.GetRequiredService<ClientReportViewerViewModel>(),
           
            _ => throw new InvalidOperationException()
            
        });
        collection.AddSingleton<PageFactory>();

        
        var serviceProvider = collection.BuildServiceProvider();

        Console.WriteLine($"[Olympus] OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        Console.WriteLine($"[Olympus] Data folder: {GlobalConfig.appFolder}");
        Console.WriteLine($"[Olympus] Database: {GlobalConfig.currentDBPath}");

        try
        {
            // The data folder must exist before SQLite can create the database file
            // (it does not exist yet on a fresh macOS/Linux install).
            GlobalConfig.EnsureFolders();

            // Creates missing tables and upgrades older databases; safe to run every time, and also
            // repairs an empty/zero-byte file.
            DatabaseSchema.EnsureCreated();

            // Calendar task tables (CalendarTasks, CalendarTaskAttachments).
            CalendarTaskRepository.EnsureTables();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not initialise local storage: {e}");
        }

        try
        {
            // Writes the default test protocol files (TestProtocols/*.json) that are missing or outdated.
            Models.Testing.TestProtocolService.EnsureFiles();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not prepare the test protocols: {e.Message}");
        }

        // Saved colour theme (Settings › Appearance); the XAML default is dark.
        Services.ThemeService.Apply(Services.UiScaleService.Settings.Theme);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = serviceProvider.GetRequiredService<MainViewModel>(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}