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
    public string? SubfacilityName { get; set; }
    public string? FacilityName { get; set; }
    public string? Owner { get; set; }
    public string? Room { get; set; }

    /// <summary>The reference model (Resources page) this unit is an instance of; null for older unlinked units.</summary>
    public int? ReferenceModelID { get; set; }

    /// <summary>
    /// This unit's own test interval in months, overriding its modality's standard interval (Admin › Test
    /// Intervals). Null = use the standard interval; 0 = not scheduled.
    /// </summary>
    public int? TestIntervalMonths { get; set; }
}