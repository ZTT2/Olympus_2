namespace Olympus_2.Models;

public class Sites
{
    public int? SiteID { get; set; }
    public string? Name { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }

    /// <summary>The site's country as a jurisdiction code (<c>US</c>); null means the United States (<see cref="Compliance.RegulationLibrary.DefaultCountry"/>). <see cref="State"/> is a region of it.</summary>
    public string? Country { get; set; }
    public string? ZIP { get; set; }
    public string? PhotoPath { get; set; }
    public string? CurrentTestStatus { get; set; }
    public string? Shortcode { get; set; }
    public string? FacilityName { get; set; }
    public string? Owner { get; set; }

    /// <summary>The site's latitude in degrees (WGS 84, north positive), for the Site Map; null when not set.</summary>
    public double? Latitude { get; set; }

    /// <summary>The site's longitude in degrees (WGS 84, east positive); null when not set.</summary>
    public double? Longitude { get; set; }

    /// <summary>True when the site has both coordinates (it can be shown on the Site Map).</summary>
    public bool HasLocation => Latitude is not null && Longitude is not null;

    /// <summary>The site this duplicate was merged into (Q72); null for a site of its own.</summary>
    public int? MergedIntoID { get; set; }

    public System.DateTime? MergedDate { get; set; }

    /// <summary>When the client was archived (Q75); null while it is in use.</summary>
    public System.DateTime? ArchivedDate { get; set; }

    public string? ArchivedBy { get; set; }
    public string? ArchivedReason { get; set; }

    /// <summary>The site group the site is in (<see cref="HealthSystems"/>, Q31); null for none.</summary>
    public int? HealthSystemID { get; set; }

    public bool IsArchived => ArchivedDate is not null;

    /// <summary>A new object with every property copied: an editor works on this and writes it back with <see cref="CopyFrom"/> only after the save succeeded.</summary>
    public Sites Clone()
    {
        var copy = new Sites();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Copies every property of <paramref name="other"/> into this site.</summary>
    public void CopyFrom(Sites other)
    {
        SiteID = other.SiteID;
        Name = other.Name;
        AddressLine1 = other.AddressLine1;
        AddressLine2 = other.AddressLine2;
        City = other.City;
        State = other.State;
        Country = other.Country;
        ZIP = other.ZIP;
        PhotoPath = other.PhotoPath;
        CurrentTestStatus = other.CurrentTestStatus;
        Shortcode = other.Shortcode;
        FacilityName = other.FacilityName;
        Owner = other.Owner;
        Latitude = other.Latitude;
        Longitude = other.Longitude;
        MergedIntoID = other.MergedIntoID;
        MergedDate = other.MergedDate;
        ArchivedDate = other.ArchivedDate;
        ArchivedBy = other.ArchivedBy;
        ArchivedReason = other.ArchivedReason;
        HealthSystemID = other.HealthSystemID;
    }
}