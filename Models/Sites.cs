namespace Olympus_2.Models;

public class Sites
{
    public int? SiteID { get; set; }
    public string? Name { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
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
        ZIP = other.ZIP;
        PhotoPath = other.PhotoPath;
        CurrentTestStatus = other.CurrentTestStatus;
        Shortcode = other.Shortcode;
        FacilityName = other.FacilityName;
        Owner = other.Owner;
        Latitude = other.Latitude;
        Longitude = other.Longitude;
    }
}