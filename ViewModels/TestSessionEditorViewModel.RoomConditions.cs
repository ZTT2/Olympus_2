using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// Room conditions (TST.06): the room's temperature, pressure and humidity, entered once per test on the Test equipment tab, with the
/// ion chamber's temperature-pressure correction k_TP worked out from them and printed under the test equipment in the report.
/// </summary>
public partial class TestSessionEditorViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KtpText), nameof(RoomProblem), nameof(HasRoomProblem))] private string? _roomTemperatureText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KtpText), nameof(RoomProblem), nameof(HasRoomProblem))] private string? _roomPressureText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RoomProblem), nameof(HasRoomProblem))] private string? _roomHumidityText;

    private void InitRoomConditions(TestSession? session)
    {
        HookCorrections();   // TST.07: the corrected readings follow the instruments ticked
        if (session?.RoomConditions is not { } room) return;
        RoomTemperatureText = Format(room.TemperatureC);
        RoomPressureText = Format(room.PressureKPa);
        RoomHumidityText = Format(room.HumidityPercent);
        return;

        static string? Format(double? v) => v?.ToString("0.###", CultureInfo.CurrentCulture);
    }

    private static double? ParseRoom(string? text) => TestFormat.TryParse(text, out var v) ? v : null;

    /// <summary>The conditions as entered now (null when every box is empty).</summary>
    internal RoomConditions? RoomConditionsNow()
    {
        var room = new RoomConditions(ParseRoom(RoomTemperatureText), ParseRoom(RoomPressureText), ParseRoom(RoomHumidityText));
        return room.IsEmpty ? null : room;
    }

    /// <summary>"k_TP 1.012", or a hint when temperature or pressure is missing.</summary>
    public string KtpText => RoomConditionsNow()?.Ktp is not null
        ? RoomConditionsNow()!.KtpText
        : "Enter the temperature and pressure for k_TP";

    /// <summary>Values outside a plausible range (a pressure in mmHg, a slip of the decimal point), or empty.</summary>
    public string RoomProblem => RoomConditionsNow() is { } room ? string.Join(" · ", room.Problems()) : string.Empty;

    public bool HasRoomProblem => RoomProblem.Length > 0;

    /// <summary>True for a reading that holds the temperature-pressure correction (its id or label names k_TP, P_TP or kTP).</summary>
    internal static bool IsKtpInput(TestInputViewModel input)
    {
        static string Key(string? s) => new string((s ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var id = Key(input.Input.Id);
        var label = Key(input.Label);
        return id is "ktp" or "ptp" or "ctp" || label.Contains("ktp") || label.Contains("ptp") || label.Contains("temperaturepressurecorrection");
    }

    /// <summary>
    /// Fill k_TP: puts the worked-out k_TP into every empty reading that holds the temperature-pressure correction. Returns how many were
    /// filled (a toast says so).
    /// </summary>
    [RelayCommand]
    private void FillKtp() => FillKtpReadings();

    /// <summary>The work of <see cref="FillKtpCommand"/>: how many readings were filled.</summary>
    internal int FillKtpReadings()
    {
        if (!CanEdit || RoomConditionsNow()?.Ktp is not { } ktp) return 0;
        var text = ktp.ToString("0.0000", CultureInfo.CurrentCulture);
        var filled = 0;
        foreach (var reading in Tests.SelectMany(t => t.Inputs).Where(IsKtpInput).SelectMany(i => i.Readings).Where(r => r.IsEmpty))
        {
            reading.Value = text;
            filled++;
        }
        ValidationMessage = filled == 0 ? "No empty k_TP reading in this test." : $"k_TP {text} filled in {filled.Plural("reading")}.";
        return filled;
    }
}
