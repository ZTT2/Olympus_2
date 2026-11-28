using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Pins the required-field check of the site and unit editors: the footer message lists the missing fields in form
/// order, each missing field gets "Required: &lt;label&gt;" under it and the filled ones get nothing, and the footer message
/// is raised before the field messages (WP-65 moved the check into <c>RequiredFields</c>).
/// </summary>
public class RequiredFieldsTests
{
    private static List<string> Raised(INotifyPropertyChanged vm, Action act)
    {
        var names = new List<string>();
        PropertyChangedEventHandler handler = (_, e) => names.Add(e.PropertyName ?? "");
        vm.PropertyChanged += handler;
        try { act(); }
        finally { vm.PropertyChanged -= handler; }
        return names;
    }

    [AvaloniaFact]
    public void The_site_editor_names_each_missing_field_in_the_footer_and_under_the_field()
    {
        using var db = TestDatabase.Create();
        var editor = new SiteEditorViewModel(new DialogManager(), null) { Name = "North Clinic", City = "Juneau" };

        var raised = Raised(editor, () => editor.SaveCommand.Execute(null));

        Assert.Equal("Required: Parent Facility, Address Line 1, State, ZIP, Shortcode", editor.ValidationMessage);
        Assert.Equal("Required: Parent Facility", editor.FacilityNameError);
        Assert.Null(editor.NameError);
        Assert.Equal("Required: Address Line 1", editor.Al1Error);
        Assert.Null(editor.CityError);
        Assert.Equal("Required: State", editor.StateError);
        Assert.Equal("Required: ZIP", editor.ZipError);
        Assert.Equal("Required: Shortcode", editor.ShortcodeError);
        Assert.Equal(new[]
        {
            "ValidationMessage", "HasValidationMessage", "FacilityNameError", "Al1Error", "StateError", "ZipError", "ShortcodeError"
        }, raised);

        // Filling two of them: the old field messages are cleared first, then the shorter footer and the rest come back.
        editor.FacilityName = "North Health";
        editor.Shortcode = "NC";
        raised = Raised(editor, () => editor.SaveCommand.Execute(null));
        Assert.Equal("Required: Address Line 1, State, ZIP", editor.ValidationMessage);
        Assert.Null(editor.FacilityNameError);
        Assert.Null(editor.ShortcodeError);
        Assert.Equal(new[]
        {
            "ZipError", "StateError", "Al1Error", "ValidationMessage", "HasValidationMessage", "Al1Error", "StateError", "ZipError"
        }, raised);
        Assert.Empty(EquipmentManager.GetSites());
    }

    [AvaloniaFact]
    public void The_unit_editor_names_each_missing_field_in_the_footer_and_under_the_field()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var editor = new UnitEditorViewModel(new DialogManager(), site, null, Array.Empty<ReferenceModel>()) { SerialNumber = "SN-9" };

        var raised = Raised(editor, () => editor.SaveCommand.Execute(null));

        Assert.Equal("Required: Modality, Manufacturer, Model", editor.ValidationMessage);
        Assert.Equal("Required: Modality", editor.ModalityError);
        Assert.Equal("Required: Manufacturer", editor.MakeError);
        Assert.Equal("Required: Model", editor.ModelError);
        Assert.Null(editor.SerialNumberError);
        Assert.Equal(new[] { "ValidationMessage", "HasValidationMessage", "ModalityError", "MakeError", "ModelError" }, raised);

        editor.SerialNumber = " ";
        editor.SaveCommand.Execute(null);
        Assert.Equal("Required: Modality, Manufacturer, Model, Serial Number", editor.ValidationMessage);
        Assert.Equal("Required: Serial Number", editor.SerialNumberError);
        Assert.Single(EquipmentManager.GetUnits());
    }
}
