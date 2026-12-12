using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus.Browser.Spike;

public sealed record UnitCard(string Name, string Modality, string Room, string Status, string NextDue);

public sealed partial class MainViewModel : ObservableObject
{
    public ObservableCollection<UnitCard> Units { get; } =
    [
        new("CT Scanner 1", "CT", "Radiology 2", "In date", "Annual QA 14 Mar 2027"),
        new("DR Room A", "DX", "ED X-ray", "Due soon", "Annual QA 02 Jan 2027"),
        new("Mammo 1", "MG", "Breast Unit", "Overdue", "Annual QA 28 Nov 2026"),
        new("MRI 3T", "MR", "Imaging Centre", "In date", "Annual QA 19 Jun 2027"),
    ];

    public ObservableCollection<string> Messages { get; } =
    [
        "Physicist: Mammo 1 report is ready for your review.",
        "Client: Please book the DR Room A survey for January.",
    ];

    [ObservableProperty]
    public partial string Draft { get; set; } = "";

    [RelayCommand]
    private void Send()
    {
        if (string.IsNullOrWhiteSpace(Draft))
        {
            return;
        }

        Messages.Add($"You: {Draft.Trim()}");
        Draft = "";
    }
}
