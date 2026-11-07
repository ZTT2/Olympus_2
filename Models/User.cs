using System.Linq;
using Microsoft.VisualBasic;

namespace Olympus_2.Models;

public class User
{
    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string? EMail { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? ZIP { get; set; }
    public string? OfficeNumber { get; set; }
    public string? AvatarPath { get; set; }
    public string? Title { get; set; }
    public string? Role { get; set; }
    
    public int? AccessLevel { get; set; }
    public DateAndTime LastLogin { get; set; }

    /// <summary>The seeded "Admin" account is the only one created with AccessLevel 0.</summary>
    public const int AdminAccessLevel = 0;

    public bool IsAdmin => AccessLevel == AdminAccessLevel;

    public string DisplayName
    {
        get
        {
            var name = string.Join(" ", new[] { FirstName, LastName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
            return name.Length > 0 ? name : Username ?? string.Empty;
        }
    }
}