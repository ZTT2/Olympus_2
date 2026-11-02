using System;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;
using SkiaSharp;

namespace Olympus_2.ViewModels;

public partial class AddUnitViewModel(Sites site, DialogManager dialogManager) : PageViewModel
{
    [ObservableProperty] private string _modality = null;
    [ObservableProperty] private string _make = null;
    [ObservableProperty] private string _model = null;
    [ObservableProperty] private string _serialNumber = null;
    [ObservableProperty] private string _modelNumber = null;
    [ObservableProperty] private string _localID = null;
    [ObservableProperty] private string _department = null;
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(isPhoto))]
    private string _photoPath; 

    [ObservableProperty] private string _room = null;
    [ObservableProperty] private string _testStatus = null;
    [ObservableProperty] private string _notes = null;
    [ObservableProperty] private string _owner = null;
    
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(isPhoto))]
    private Bitmap _photo;
    
    public bool isPhoto => String.IsNullOrWhiteSpace(PhotoPath) ?  false : true;
    
    public Action? RequestClose { get; set; }

    [RelayCommand]
    public void AddUnit()
    {
        Units unit = new Units();
        unit.SiteID = site.SiteID;
        unit.Modality = Modality;
        unit.Make = Make;
        unit.Model = Model;
        unit.SerialNumber = SerialNumber;
        unit.ModelNumber = ModelNumber;
        unit.Department = Department;
        unit.PhotoPath = PhotoPath;
        unit.Room = Room;
        unit.CurrentStatus =  TestStatus;
        unit.Notes = Notes;
        unit.Owner = Owner;
        
        string fileName =
            $"{unit.SiteID}_{unit.SerialNumber}.png";
        string filepath = Path.Combine(GlobalConfig.assetPath_Sites, fileName);
        
        if (Photo != null)
        {
            unit.PhotoPath = filepath;
            Photo.Save(filepath,  new PngBitmapEncoderOptions
            {
                CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
            });

        }
        new EquipmentManager().AddUnit(unit);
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
            Title = "Select Unit Image",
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
    
