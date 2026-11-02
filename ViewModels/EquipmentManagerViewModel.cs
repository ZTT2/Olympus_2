using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel : PageViewModel
{
    [ObservableProperty] private int _cTCount;

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private DialogManager _dialogFacilityAdd;
    [ObservableProperty] private bool _facilitySelected;
    [ObservableProperty] private int _fluoroCArmCount;
    [ObservableProperty] private int _fluoroCathLabCount;
    [ObservableProperty] private int _fluoroMiniCArmCount;
    [ObservableProperty] private int _fluoroRoomCount;
    [ObservableProperty] private bool _isFiltering;
    [ObservableProperty] private bool _isUnitFiltering;
    [ObservableProperty] private int _mRICount;
    [ObservableProperty] private int _mammoMonitorCount;
    [ObservableProperty] private int _mammoRoomCount;
    [ObservableProperty] private int _mammoStereotacticCount;
    [ObservableProperty] private int _nMGammaCameraCount;
    [ObservableProperty] private int _nMPETCount;
    [ObservableProperty] private string _parentFacility;
    
    [ObservableProperty] private string _selectedUnitCurrentTestStatus;
    [ObservableProperty] private string _selectedUnitDepartment;
    [ObservableProperty] private string _selectedUnitLastTestDate;
    [ObservableProperty] private string _selectedUnitLocalID;
    [ObservableProperty] private string _selectedUnitMake;

    [ObservableProperty] private string _selectedUnitModality;
    [ObservableProperty] private string _selectedUnitModel;
    [ObservableProperty] private string _selectedUnitModelNumber;
    [ObservableProperty] private string _selectedUnitNotes;
    [ObservableProperty] private string _selectedUnitRoomNumber;
    [ObservableProperty] private string _selectedUnitSerialNumber;
    [ObservableProperty] 
    [NotifyPropertyChangedFor(nameof(UnitPhoto))]
    [NotifyPropertyChangedFor(nameof(UnitImageExists))]
    private string _selectedUnitPhotopath;
    [ObservableProperty] private string _shortcode;
    [ObservableProperty] private string _siteAddress;
    private string _siteFilterString = string.Empty;
    [ObservableProperty] private string _siteName = "Site";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteImageExists))]
    private Bitmap _sitePhoto;


    [ObservableProperty] private FlatTreeDataGridSource<Sites> _source;

    [ObservableProperty] private FlatTreeDataGridSource<Units> _sourceUnit;
    [ObservableProperty] private string _testStatus;
    [ObservableProperty] private ToastManager _toast;
    [ObservableProperty] private int _totalUnitCount;
    [ObservableProperty] private int _ultrasoundCount;
    private string _unitFilterString = string.Empty;

    
    public Bitmap UnitPhoto => string.IsNullOrWhiteSpace(SelectedUnitPhotopath) ? null : new Bitmap(SelectedUnitPhotopath);

    [ObservableProperty] private bool _unitSelected;
    [ObservableProperty] private int _xRayPortableCount;

    [ObservableProperty] private int _xRayRoomCount;

    public EquipmentManagerViewModel()
    {
        LoadSource();
        Dialog = new DialogManager();
        Dialog.Register<AddSiteView, AddSiteViewModel>();
        Dialog.Register<EditSiteView, EditSiteViewModel>();
        Dialog.Register<AddUnitView, AddUnitViewModel>();
        Dialog.Register<EditUnitView, EditUnitViewModel>();
        Toast = new ToastManager();
       
    }
    /* Fields*/

    /* Site Subinfo */
    public ObservableCollection<Sites> SiteList { get; set; } = new(new EquipmentManager().GetSites());


    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value;
            if (string.IsNullOrWhiteSpace(value))
            {
                Source.Filter(null);
                IsFiltering = false;
            }
            else
            {
                Source.Filter(x =>
                    x.Name.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                    x.Shortcode.Contains(value, StringComparison.OrdinalIgnoreCase));
                IsFiltering = true;
            }

            Source.RefreshFilter();
        }
    }


    /* Unit Subinfo */
    public ObservableCollection<Units> UnitList { get; set; } = new(new EquipmentManager().GetUnits());

    public string UnitFilterString
    {
        get => _unitFilterString;
        set
        {
            _unitFilterString = value;
            if (string.IsNullOrWhiteSpace(value))
            {
                if (Source.RowSelection?.SelectedItem == null)
                    SourceUnit.Filter(x => x.SubfacilityName == "000010101010");
                else
                    SourceUnit.Filter(x => x.SubfacilityName.Contains(Source.RowSelection?.SelectedItem?.Name,
                        StringComparison.OrdinalIgnoreCase));
                IsFiltering = false;
            }
            else
            {
                SourceUnit.Filter(x =>
                    (x.Modality.Contains(value, StringComparison.OrdinalIgnoreCase) &&
                     x.SubfacilityName == Source.RowSelection?.SelectedItem?.Name) ||
                    (x.Make.Contains(value, StringComparison.OrdinalIgnoreCase) &&
                     x.SubfacilityName == Source.RowSelection?.SelectedItem?.Name) ||
                    (x.Model.Contains(value, StringComparison.OrdinalIgnoreCase) &&
                     x.SubfacilityName == Source.RowSelection?.SelectedItem?.Name) ||
                    (x.SerialNumber.Contains(value, StringComparison.OrdinalIgnoreCase) &&
                     x.SubfacilityName == Source.RowSelection?.SelectedItem?.Name));
                IsUnitFiltering = true;
            }

            SourceUnit.RefreshFilter();
        }
    }


    /*Methods*/

    public bool SiteImageExists => SitePhoto == null ? false : true;
    public bool UnitImageExists => UnitPhoto == null ? false : true;

    [RelayCommand]
    private void ClearFilter()
    {
        SiteFilterString = "";
    }


    [RelayCommand]
    private void AddNewSite()
    {
        AddSiteViewModel addSiteVm = new(Dialog);
        Dialog.CreateDialog(addSiteVm)
            .Dismissible()
            .WithSuccessCallback(vm =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site Added Successfully!")
                    .DismissOnClick()
                    .Show())
            .WithCancelCallback(() =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site Addition Canceled")
                    .DismissOnClick()
                    .Show())
            .Show();
    }

    [RelayCommand]
    private void EditSelectedSite()
    {
        EditSiteViewModel editSiteVm = new(Source.RowSelection.SelectedItem, Dialog);
        Dialog.CreateDialog(editSiteVm)
            .Dismissible()
            .WithSuccessCallback(vm =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site Edited Successfully!")
                    .DismissOnClick()
                    .Show())
            .WithCancelCallback(() =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site Edit Canceled")
                    .DismissOnClick()
                    .Show())
            .Show();
    }

    [RelayCommand]
    private void DeleteSelectedSite()
    {
        Dialog.CreateDialog("Delete the selected site?", "WARNING: This action cannot be undone")
            .WithPrimaryButton("Delete", () =>
                {
                    new EquipmentManager().DeleteSite(Source.RowSelection?.SelectedItem?.SiteID);

                    Toast.CreateToast("Delete Account")
                        .WithContent("Site deleted successfully")
                        .DismissOnClick()
                        .ShowSuccess();


                    SiteList.Remove(SiteList
                        .Where(i => i.SiteID == Source.RowSelection.SelectedItem.SiteID).Single());

                    Dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
                Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    

    [RelayCommand]
    public void LoadSource()
    {
        SiteList = new ObservableCollection<Sites>(new EquipmentManager().GetSites());
        Source = new FlatTreeDataGridSource<Sites>(SiteList)
            .WithTextColumn("State", s => s.State, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Facility", s => s.FacilityName, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Site", s => s.Name, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Shortcode", s => s.Shortcode, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });
        UnitList =  new ObservableCollection<Units>(new EquipmentManager().GetUnits());
        SourceUnit = new FlatTreeDataGridSource<Units>(UnitList)
            .WithTextColumn("Modality", u => u.Modality, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Make", u => u.Make, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            })
            .WithTextColumn("Modality", u => u.Model, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            }).WithTextColumn("Serial Number", u => u.SerialNumber, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
            });
        Source.RowSelection?.Clear();
        SourceUnit.RowSelection?.Clear();
        if (Source.RowSelection.SelectedItem == null)
        {
            SourceUnit.Filter(x => x.SiteID == 1010101010);
        }

        Source.RowSelection!.SelectionChanged += (s, e) =>
        {
            FacilitySelected = Source.RowSelection?.SelectedItem == null ? false : true;
            Shortcode = Source.RowSelection?.SelectedItem?.Shortcode;
            TestStatus = Source.RowSelection?.SelectedItem?.CurrentTestStatus;
            SiteName = Source.RowSelection?.SelectedItem?.Name;
            ParentFacility = Source.RowSelection?.SelectedItem?.FacilityName;
            SiteAddress = string.IsNullOrWhiteSpace(Source.RowSelection?.SelectedItem?.AddressLine2)
                ? $"{Source.RowSelection?.SelectedItem?.AddressLine1}\n{Source.RowSelection?.SelectedItem?.City}, {Source.RowSelection?.SelectedItem?.State} {Source.RowSelection?.SelectedItem?.ZIP}"
                : $"{Source.RowSelection?.SelectedItem?.AddressLine1}\n{Source.RowSelection?.SelectedItem?.AddressLine2}\n{Source.RowSelection?.SelectedItem?.City}, {Source.RowSelection?.SelectedItem?.State} {Source.RowSelection?.SelectedItem?.ZIP}";
            SitePhoto = Source.RowSelection?.SelectedItem?.PhotoPath == null
                ? null
                : new Bitmap(Source.RowSelection?.SelectedItem?.PhotoPath);
            Source.Items = SiteList;
            SourceUnit.Filter(x =>
                x.SiteID == Source.RowSelection?.SelectedItem?.SiteID);
            TotalUnitCount = UnitList.Count(x => x.SubfacilityName == SiteName);
            XRayRoomCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "X-Ray (Room)");
            XRayPortableCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "X-Ray (Portable)");
            FluoroCArmCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Fluoroscopy (C-Arm)");
            FluoroMiniCArmCount =
                UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Fluoroscopy (Mini C-Arm)");
            FluoroCathLabCount =
                UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Fluoroscopy (Cath Lab)");
            FluoroRoomCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Fluoroscopy (Room)");
            CTCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "CT");
            MRICount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "MRI");
            UltrasoundCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Ultrasound");
            MammoRoomCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Mammography");
            MammoStereotacticCount = UnitList.Count(x =>
                x.SubfacilityName == SiteName && x.Modality == "Mammography (Stereotactic)");
            MammoMonitorCount =
                UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Mammography Monitor");
            NMGammaCameraCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "Gamma Camera");
            NMPETCount = UnitList.Count(x => x.SubfacilityName == SiteName && x.Modality == "PET");
        };

        SourceUnit.RowSelection!.SelectionChanged += (s, e) =>
        {
            UnitSelected = SourceUnit.RowSelection?.SelectedItem == null ? false : true;
            SelectedUnitModality = SourceUnit.RowSelection?.SelectedItem?.Modality;
            SelectedUnitModel = SourceUnit.RowSelection?.SelectedItem?.Model;
            SelectedUnitMake = SourceUnit.RowSelection?.SelectedItem?.Make;
            SelectedUnitSerialNumber = SourceUnit.RowSelection?.SelectedItem?.SerialNumber;
            SelectedUnitModelNumber = SourceUnit.RowSelection?.SelectedItem?.ModelNumber;
            SelectedUnitLocalID = SourceUnit.RowSelection?.SelectedItem?.LocalID;
            SelectedUnitDepartment = SourceUnit.RowSelection?.SelectedItem?.Department;
            SelectedUnitLastTestDate = SourceUnit.RowSelection?.SelectedItem?.LastTested.ToString();
            SelectedUnitCurrentTestStatus = SourceUnit.RowSelection?.SelectedItem?.CurrentStatus;
            SelectedUnitNotes = SourceUnit.RowSelection?.SelectedItem?.Notes;
            SelectedUnitRoomNumber = SourceUnit.RowSelection?.SelectedItem?.Room;
            SelectedUnitPhotopath = SourceUnit.RowSelection?.SelectedItem?.PhotoPath;

            
        };
    }
    
    [RelayCommand]
    private void AddNewUnit()
    {
        AddUnitViewModel _addUnitVM = new(Source.RowSelection.SelectedItem,Dialog);
        Dialog.CreateDialog(_addUnitVM)
            .Dismissible()
            .WithSuccessCallback(vm =>
                Toast.CreateToast("Unit Manager")
                    .WithContent("Unit Added Successfully!")
                    .DismissOnClick()
                    .Show())
            .WithCancelCallback(() =>
                Toast.CreateToast("Unit Manager")
                    .WithContent("Unit Addition Canceled")
                    .DismissOnClick()
                    .Show())
            .Show();
    }

    [RelayCommand]
    private void EditSelectedUnit()
    {
        EditUnitViewModel _editUnitVM = new(SourceUnit.RowSelection.SelectedItem, Dialog);
        Dialog.CreateDialog(_editUnitVM)
            .Dismissible()
            .WithSuccessCallback(vm =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site Edited Successfully!")
                    .DismissOnClick()
                    .Show())
            .WithCancelCallback(() =>
                Toast.CreateToast("Site Manager")
                    .WithContent("Site Edit Canceled")
                    .DismissOnClick()
                    .Show())
            .Show();
    }
    [RelayCommand]
    private void DeleteSelectedUnit()
    {
        Dialog.CreateDialog("Delete the selected unit?", "WARNING: This action cannot be undone")
            .WithPrimaryButton("Delete", () =>
                {
                    new EquipmentManager().DeleteSite(SourceUnit.RowSelection?.SelectedItem?.id);

                    Toast.CreateToast("Unit Manager")
                        .WithContent("Unit deleted successfully")
                        .DismissOnClick()
                        .ShowSuccess();


                    UnitList.Remove(UnitList
                        .Where(i => i.id == SourceUnit.RowSelection.SelectedItem.id).Single());

                    Dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () =>
                Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}