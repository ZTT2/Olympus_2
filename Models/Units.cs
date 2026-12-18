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

    /// <summary>In service, Out of service or Retired (<see cref="UnitServiceStatus"/>); null reads as In service.</summary>
    public string? ServiceStatus { get; set; }

    /// <summary>
    /// The stored status when this copy was read. A save that did not change it leaves the status that is stored then (Q76): an editor can be
    /// open while the staff answer to a site's down mark comes with a sync.
    /// </summary>
    internal (bool Known, string? Value) StatusRead { get; set; }

    /// <summary>The date the unit was installed at its site (date part only); null when not known.</summary>
    public System.DateTime? InstallDate { get; set; }

    /// <summary>The date of the unit's acceptance test (date part only); null when not known.</summary>
    public System.DateTime? AcceptanceTestDate { get; set; }

    /// <summary>The unit's software version as the console shows it.</summary>
    public string? SoftwareVersion { get; set; }

    /// <summary>The image detector's serial number (Q13); null when not recorded.</summary>
    public string? DetectorSerial { get; set; }

    /// <summary>The X-ray tube's serial number (Q13); null when not recorded.</summary>
    public string? TubeSerial { get; set; }

    /// <summary>The jurisdiction code whose rules apply to this unit when they are not its site's (a mobile unit: <c>US-NM</c>); null means the site's.</summary>
    public string? RegulatedIn { get; set; }

    /// <summary>What this unit has or lacks, as ticked (<see cref="Testing.UnitFeatures"/>, "aec=no;dualFocus=yes"); null when never answered.</summary>
    public string? Features { get; set; }

    /// <summary>Where the room is on the site: building, floor or wing (the room itself is <see cref="Room"/>).</summary>
    public string? Location { get; set; }

    /// <summary>Who services the unit: company, engineer, phone.</summary>
    public string? ServiceContact { get; set; }

    /// <summary>The service contract number.</summary>
    public string? ServiceContract { get; set; }

    /// <summary>The last day of the unit's warranty (date part only); null when not known (EQM.13).</summary>
    public System.DateTime? WarrantyEndDate { get; set; }

    /// <summary>The last day of the unit's service contract (date part only); null when not known (EQM.13).</summary>
    public System.DateTime? ServiceContractEndDate { get; set; }

    /// <summary>The date the unit was retired (date part only); null unless it is retired (or was retired before dates were kept).</summary>
    public System.DateTime? RetiredDate { get; set; }

    /// <summary>Why the unit was retired, as typed in Retire Unit.</summary>
    public string? RetiredReason { get; set; }

    /// <summary>The unit that replaced this retired one (same site); null for none.</summary>
    public int? ReplacedByUnitID { get; set; }

    /// <summary>The unit this duplicate was merged into (Q72); null for a unit of its own.</summary>
    public int? MergedIntoID { get; set; }

    public System.DateTime? MergedDate { get; set; }

    /// <summary>True unless the unit is out of service or retired.</summary>
    public bool IsInService => UnitServiceStatus.IsInService(ServiceStatus);

    /// <summary>The unit is retired: never due, hidden from unit lists unless asked for, its history read-only.</summary>
    public bool IsRetired => UnitServiceStatus.IsRetired(ServiceStatus);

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
        ServiceStatus = other.ServiceStatus;
        StatusRead = other.StatusRead;
        InstallDate = other.InstallDate;
        AcceptanceTestDate = other.AcceptanceTestDate;
        SoftwareVersion = other.SoftwareVersion;
        DetectorSerial = other.DetectorSerial;
        TubeSerial = other.TubeSerial;
        RegulatedIn = other.RegulatedIn;
        Features = other.Features;
        Location = other.Location;
        ServiceContact = other.ServiceContact;
        ServiceContract = other.ServiceContract;
        RetiredDate = other.RetiredDate;
        RetiredReason = other.RetiredReason;
        ReplacedByUnitID = other.ReplacedByUnitID;
        WarrantyEndDate = other.WarrantyEndDate;
        ServiceContractEndDate = other.ServiceContractEndDate;
        MergedIntoID = other.MergedIntoID;
        MergedDate = other.MergedDate;
    }

    /// <summary>
    /// A new unit for Duplicate Unit: the same site, modality, make, model, reference model and test interval as
    /// <paramref name="source"/>, with no serial number, room, history, photo or anything else of its own.
    /// </summary>
    public static Units DuplicateOf(Units source) => new()
    {
        SiteID = source.SiteID,
        Modality = source.Modality,
        Make = source.Make,
        Model = source.Model,
        ReferenceModelID = source.ReferenceModelID,
        Features = source.Features,
        TestIntervalMonths = source.TestIntervalMonths
    };

    /// <summary>
    /// A new unit for Add Replacement Unit (EQM.11): the retired unit's site, modality, room, location, department, primary physicist,
    /// test interval and service contact, so the new unit takes over its place and schedule; make, model, serial number and history
    /// are its own.
    /// </summary>
    public static Units ReplacementOf(Units retired) => new()
    {
        SiteID = retired.SiteID,
        Modality = retired.Modality,
        Room = retired.Room,
        Location = retired.Location,
        Department = retired.Department,
        Owner = retired.Owner,
        TestIntervalMonths = retired.TestIntervalMonths,
        ServiceContact = retired.ServiceContact
    };

    /// <summary>The unit with its serial number, as a retired unit's lineage names it: "Make Model (S/N 123)".</summary>
    public static string LabelWithSerial(Units unit) =>
        MakeModelLabel(unit) + (string.IsNullOrWhiteSpace(unit.SerialNumber) ? "" : $" (S/N {unit.SerialNumber.Trim()})");

    /// <summary>Short unit label: "Make Model", falling back to the modality (file names, search, the test schedule).</summary>
    public static string MakeModelLabel(Units unit)
    {
        var name = string.Join(" ", new[] { unit.Make, unit.Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return string.IsNullOrWhiteSpace(name) ? unit.Modality ?? "Unit" : name;
    }
}