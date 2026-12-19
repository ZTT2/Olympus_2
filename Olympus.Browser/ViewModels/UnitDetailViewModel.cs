using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Browser.Services;
using Olympus.Look;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>A label and its value.</summary>
public sealed record UnitFact(string Label, string Value);

/// <summary>One completed test of the unit.</summary>
public sealed record TestRow(string Date, string Name, string Protocol, UnitStatusWord Result)
{
    public bool HasProtocol => Protocol.Length > 0;
}

/// <summary>One unit: its details, its due state and its completed tests.</summary>
public sealed partial class UnitDetailViewModel(ClientSession session, string unitUid, Action<string, string>? openRoom = null) : PageViewModel
{
    /// <summary>Opens the experimental Room View of this unit (B3.35).</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void OpenRoom() => openRoom?.Invoke(unitUid, Name);

    public bool CanOpenRoom => openRoom is not null;

    public override BrowserPage BrowserPage => BrowserPage.Units;
    public override string Title => Name;
    public override string Lead => SiteName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Name { get; private set; } = ClientText.Get("Unit.Title");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Lead))]
    public partial string SiteName { get; private set; } = "";

    [ObservableProperty]
    public partial UnitStatusWord? Status { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<UnitFact> Facts { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTests), nameof(HasNoTests), nameof(TestsNote))]
    public partial IReadOnlyList<TestRow> Tests { get; private set; } = [];

    public bool HasTests => Tests.Count > 0;
    public bool HasNoTests => Tests.Count == 0;
    public string TestsNote => Tests.Count >= ClientUnitDetail.MaxTests ? ClientText.Format("Unit.LatestTests", ClientUnitDetail.MaxTests) : ClientText.Get("Unit.NewestFirst");

    protected override async Task<bool> ReadAsync(Func<bool> isCurrent)
    {
        var detail = await session.UnitAsync(unitUid);
        if (!isCurrent()) return false;
        var unit = detail.Unit;
        Name = unit.Label;
        SiteName = unit.SiteName;
        Status = UnitStatusWord.Of(unit.State, unit.NextDue, detail.Today);
        Facts =
        [
            new(ClientText.Get("Unit.Modality"), PageFormat.OrNone(unit.Modality)),
            new(ClientText.Get("Unit.Room"), PageFormat.OrNone(unit.Room)),
            new(ClientText.Get("Unit.Department"), PageFormat.OrNone(detail.Department)),
            new(ClientText.Get("Unit.SerialNumber"), PageFormat.OrNone(unit.SerialNumber)),
            new(ClientText.Get("Unit.ServiceStatus"), string.IsNullOrWhiteSpace(detail.ServiceStatus) ? ClientText.Get("Unit.InService") : detail.ServiceStatus),
            new(ClientText.Get("Unit.TestInterval"), detail.IntervalMonths is { } months
                ? ClientText.Count(months, "Count.Month", "Count.Months") : ClientText.Get("Status.NotScheduled")),
            new(ClientText.Get("Unit.LastTested"), PageFormat.Date(unit.LastTested)),
            new(ClientText.Get("Unit.NextDue"), PageFormat.Date(unit.NextDue))
        ];
        Tests = detail.Tests.Select(t => new TestRow(PageFormat.Date(t.TestDate), string.IsNullOrWhiteSpace(t.TestType) ? ClientText.Get("Unit.Test") : t.TestType,
            t.ProtocolName ?? "", new UnitStatusWord(string.IsNullOrWhiteSpace(t.OverallResult) ? ClientText.Get("Unit.NoResult") : t.OverallResult, "",
            IsBad: IsResult(t.OverallResult, "Fail"), IsOk: IsResult(t.OverallResult, "Pass")))).ToList();
        return true;
    }

    private static bool IsResult(string? result, string word) => result?.StartsWith(word, StringComparison.OrdinalIgnoreCase) == true;
}
