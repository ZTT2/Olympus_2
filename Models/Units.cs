using System.Linq;

namespace Olympus_2.Models;

public class Units
{
    public int? id { get; set; }
    public int? SiteID { get; set; }
    public string? Modality { get; set; }
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public string? ModelNumber { get; set; }
    public string? LocalID { get; set; }
    public string? Department { get; set; }
    public string? PhotoPath { get; set; }
    public System.DateTime? LastTested { get; set; }
    public string? CurrentStatus { get; set; }
    public string? Notes { get; set; }
    public string? Owner { get; set; }
    public string? Room { get; set; }

    /// <summary>The reference model (Resources page) this unit is an instance of; null for older unlinked units.</summary>
    public int? ReferenceModelID { get; set; }

    /// <summary>
    /// This unit's own test interval in months, overriding its modality's standard interval (Admin › Test
    /// Intervals). Null = use the standard interval; 0 = not scheduled.
    /// </summary>
    public int? TestIntervalMonths { get; set; }

    /// <summary>The date the unit was made (date part only); null when not known. Formulas read it as {unit.manufactureDate}.</summary>
    public System.DateTime? ManufactureDate { get; set; }

    /// <summary>A new object with every property copied: an editor works on this and writes it back with <see cref="CopyFrom"/> only after the save succeeded.</summary>
    public Units Clone()
    {
        var copy = new Units();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Copies every property of <paramref name="other"/> into this unit.</summary>
    public void CopyFrom(Units other)
    {
        id = other.id;
        SiteID = other.SiteID;
        Modality = other.Modality;
        Make = other.Make;
        Model = other.Model;
        SerialNumber = other.SerialNumber;
        ModelNumber = other.ModelNumber;
        LocalID = other.LocalID;
        Department = other.Department;
        PhotoPath = other.PhotoPath;
        LastTested = other.LastTested;
        CurrentStatus = other.CurrentStatus;
        Notes = other.Notes;
        Owner = other.Owner;
        Room = other.Room;
        ReferenceModelID = other.ReferenceModelID;
        TestIntervalMonths = other.TestIntervalMonths;
        ManufactureDate = other.ManufactureDate;
    }

    /// <summary>Short unit label: "Make Model", falling back to the modality (file names, search, the test schedule).</summary>
    public static string MakeModelLabel(Units unit)
    {
        var name = string.Join(" ", new[] { unit.Make, unit.Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return string.IsNullOrWhiteSpace(name) ? unit.Modality ?? "Unit" : name;
    }
}