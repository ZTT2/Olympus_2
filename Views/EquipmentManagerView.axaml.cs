using System;
using System.Linq;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class EquipmentManagerView : UserControl
{
    public EquipmentManagerView()
    {
        InitializeComponent();
        

    }

    [RelayCommand]
    public void RefreshView()
    {
        SiteDataGrid.UpdateLayout();
    }
    
}