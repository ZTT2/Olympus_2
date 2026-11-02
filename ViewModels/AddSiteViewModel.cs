using System;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Olympus_2.Data;
using Olympus_2.Models;
using QuestPDF.Infrastructure;
using ShadUI;
using System.Drawing.Imaging;
using System.Drawing;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Platform.Storage;
using SkiaSharp;

namespace Olympus_2.ViewModels;

public partial class AddSiteViewModel(DialogManager dialogManager) : PageViewModel
{
    [ObservableProperty] private string _name = null;
    [ObservableProperty] private string _al1 = null;
    [ObservableProperty] private string _al2 = null;
    [ObservableProperty] private string _city = null;
    [ObservableProperty] private string _state = null;
    [ObservableProperty] private string _zip = null;

    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(isPhoto))]
    private string _photoPath; 
    
    
    [ObservableProperty] private string _testStatus = null;
    [ObservableProperty] private string _shortcode = null;
    [ObservableProperty] private string _facilityName = null;
    [ObservableProperty] private string _owner = null;



    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(isPhoto))]
    private Bitmap _photo;
    
    public bool isPhoto => String.IsNullOrWhiteSpace(PhotoPath) ?  false : true;
    
    public Action? RequestClose { get; set; }

    [RelayCommand]
    public void AddFacility()
    {
        Sites _site = new Sites();
        _site.Name = Name;
        _site.FacilityName = _facilityName;
        _site.AddressLine1 = _al1;
        _site.AddressLine2 = _al2;
        _site.City = _city;
        _site.State = _state;
        _site.ZIP = _zip;
        
        _site.Shortcode = _shortcode;
        _site.Owner = _owner;
        
        string fileName =
            $"{Name}_{State}.png";
        string filepath = Path.Combine(GlobalConfig.assetPath_Sites, fileName);
        
        if (Photo != null)
        {
            _site.PhotoPath = filepath;

        }
        new EquipmentManager().AddSite(_site);

        if (Photo != null)
        {
            Photo.Save(filepath,  new PngBitmapEncoderOptions
            {
                CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
            });
        }
        
        dialogManager.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    public void Cancel()
    {
        dialogManager.Close(this);
        
    }
    [RelayCommand]
    public async Task LoadImage(Window window)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Site Image",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
            AllowMultiple = false
        });
    
        if (files.Count > 0)
        {
            PhotoPath = files.First().Path.AbsolutePath;
            Photo = new Bitmap(files.First().Path.AbsolutePath);
        }
    }
}
    
