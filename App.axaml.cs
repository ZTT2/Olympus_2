using System;
using System.IO;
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

        collection.AddSingleton<Func<ApplicationPageNames, PageViewModel>>(x => names => names switch
        {
            ApplicationPageNames.Login => x.GetRequiredService<LoginViewModel>(),
            ApplicationPageNames.Home => x.GetRequiredService<HomeViewModel>(),
            ApplicationPageNames.Dashboard => x.GetRequiredService<DashboardViewModel>(),
            ApplicationPageNames.EquipmentManager => x.GetRequiredService<EquipmentManagerViewModel>(),
            ApplicationPageNames.Resource => x.GetRequiredService<ResourceViewModel>(),
           
            _ => throw new InvalidOperationException()
            
        });
        collection.AddSingleton<PageFactory>();

        
        var serviceProvider = collection.BuildServiceProvider();

        Console.WriteLine(GlobalConfig.currentDBPath);
        if (!File.Exists(GlobalConfig.currentDBPath))
        {
            new EquipmentManager().createTables();
        }

        // Runs every launch so databases created before tasks existed gain the new tables.
        CalendarTaskRepository.EnsureTables();

        if (!Directory.Exists(GlobalConfig.assetPath_Personnel))
        {
            Directory.CreateDirectory(GlobalConfig.assetPath_Personnel);
        }

        if (!Directory.Exists(GlobalConfig.assetPath_Units))
        {
            Directory.CreateDirectory(GlobalConfig.assetPath_Units);
        }

        if (!Directory.Exists(GlobalConfig.assetPath_Sites))
        {
            Directory.CreateDirectory(GlobalConfig.assetPath_Sites);
        }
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