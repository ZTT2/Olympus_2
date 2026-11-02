using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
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

public partial class EditSiteViewModel : PageViewModel
{
   [ObservableProperty] private string? _name;
   [ObservableProperty] private string? _al1;
   [ObservableProperty] private string? _al2;
   [ObservableProperty] private string? _city;
   [ObservableProperty] private string? _state;
   [ObservableProperty] private string? _zip;
   
   [ObservableProperty] 
   [NotifyPropertyChangedFor(nameof(isPhoto))]
   private string _photoPath; 
   [ObservableProperty] private string? _testStatus;
   [ObservableProperty] private string? _shortcode;
   [ObservableProperty] private string? _facilityName;
   [ObservableProperty] private string? _owner;
   
   [ObservableProperty]
   [NotifyPropertyChangedFor(nameof(isPhoto))]
   private Bitmap _photo;
    
   public bool isPhoto => String.IsNullOrWhiteSpace(PhotoPath) ?  false : true;
   
   [ObservableProperty] private Sites _site = new Sites();
   private DialogManager _dialog;
   public EditSiteViewModel(Sites _site, DialogManager dialog)
   {
      Site = _site;
      Name = Site.Name;
      Al1 = Site.AddressLine1;
      Al2 = Site.AddressLine2;
      City = Site.City;
      State = Site.State;
      Zip = Site.ZIP;
      PhotoPath = Site.PhotoPath;
      TestStatus = Site.CurrentTestStatus;
      Shortcode = Site.Shortcode;
      FacilityName = Site.FacilityName;
      Owner = Site.Owner;
      _dialog = dialog;
   }

   [RelayCommand]
   public void EditFacility()
   {
      Site.Name = Name;
      Site.AddressLine1 = Al1;
      Site.AddressLine2 = Al2;
      Site.City = City;
      Site.State = State;
      Site.ZIP = Zip;
      Site.CurrentTestStatus = TestStatus;
      Site.Shortcode = Shortcode;
      Site.FacilityName = FacilityName;
      Site.Owner = Owner;

      string fileName =
         $"{Name}_{State}.png";
      string filepath = Path.Combine(GlobalConfig.assetPath_Sites, fileName);
      if (Photo != null)
      {
         _site.PhotoPath = filepath;

      }
      
      new EquipmentManager().EditSite(Site);

      if (Photo != null)
      {
         Photo.Save(filepath,  new PngBitmapEncoderOptions
         {
            CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
         });
      }
      
      _dialog.Close(this,new CloseDialogOptions { Success = true });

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
    
