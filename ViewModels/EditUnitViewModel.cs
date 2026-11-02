using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;
using SkiaSharp;

namespace Olympus_2.ViewModels;

public partial class EditUnitViewModel : PageViewModel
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
   
   [ObservableProperty] private Units _unit = new Units();
   private DialogManager _dialog;
    
   public Action? RequestClose { get; set; }

   public EditUnitViewModel(Units _unit, DialogManager dialog)
   {
      _dialog = dialog;
      Unit = _unit;
      Modality  = _unit.Modality;
      Make  = _unit.Make;
      Model = _unit.Model;
      SerialNumber  = _unit.SerialNumber;
      ModelNumber  = _unit.ModelNumber;
      LocalID  = _unit.LocalID;
      Department  = _unit.Department;
      PhotoPath  = _unit.PhotoPath;
      Room    = _unit.Room;
      TestStatus = _unit.CurrentStatus;
      Notes   = _unit.Notes;
      Owner  = _unit.Owner;
   }
   [RelayCommand]
   public void EditUnit()
   {
      Unit.Modality = Modality;
      Unit.Make = Make;
      Unit.Model = Model;
      Unit.SerialNumber = SerialNumber;
      Unit.ModelNumber = ModelNumber;
      Unit.Department = Department;
      Unit.PhotoPath = PhotoPath;
      Unit.LocalID = LocalID;
      Unit.Room = Room;
      Unit.CurrentStatus =  TestStatus;
      Unit.Notes = Notes;
      Unit.Owner = Owner;
      string fileName =
         $"{Unit.SiteID}_{Unit.SerialNumber}.png";
      string filepath = Path.Combine(GlobalConfig.assetPath_Sites, fileName);
        
      if (Photo != null)
      {
         Unit.PhotoPath = filepath;
         Photo.Save(filepath,  new PngBitmapEncoderOptions
         {
            CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
         });

      }
      new EquipmentManager().EditUnit(Unit);
      _dialog.Close(this, new CloseDialogOptions { Success = true });
   }

   [RelayCommand]
   public void Cancel()
   {
      _dialog.Close(this);
        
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
    
