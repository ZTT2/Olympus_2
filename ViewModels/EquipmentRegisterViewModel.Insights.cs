using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Analytics;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels.Analytics;

namespace Olympus_2.ViewModels;

/// <summary>
/// The register's Insights view (EQM.18, through the shared analytics workspace, block #18) and Compare Units (EQM.16).
/// </summary>
public sealed partial class EquipmentRegisterViewModel
{
    private IReadOnlyList<ServiceCall> _serviceCalls = [];
    private IReadOnlyList<FleetSession> _sessions = [];

    /// <summary>Gives the register the service calls and test sessions its insights count.</summary>
    public void UseFleetData(IReadOnlyList<ServiceCall> serviceCalls, IReadOnlyList<FleetSession> sessions)
    {
        _serviceCalls = serviceCalls;
        _sessions = sessions;
        UpdateInsights();
    }

    private AnalyticsWorkspaceViewModel? _insights;

    /// <summary>The fleet insights over the units the filters show (failure rate, service calls, tests per physicist, compliance, age).</summary>
    public AnalyticsWorkspaceViewModel Insights => _insights ??= new AnalyticsWorkspaceViewModel(
    [
        new AnalyticsPanel("failure", "Failure rate", () => FleetAnalytics.FailureRate(ShownUnits(), _sessions, DateTime.Today)),
        new AnalyticsPanel("service", "Time between service calls", () => FleetAnalytics.TimeBetweenServiceCalls(ShownUnits(), _serviceCalls, DateTime.Today)),
        new AnalyticsPanel("physicists", "Tests per physicist", () => FleetAnalytics.TestsPerPhysicist(ShownUnits(), _sessions, DateTime.Today)),
        new AnalyticsPanel("compliance", "Compliance by site", () => FleetAnalytics.ComplianceBySite(
            _shown.Where(r => r.Due is not null).Select(r => (r.Due!, r.SiteName)).ToList())),
        new AnalyticsPanel("age", "Age of the fleet", () => FleetAnalytics.FleetAge(ShownUnits(), DateTime.Today))
    ]);

    private IReadOnlyList<Units> ShownUnits() => _shown.Select(r => r.Unit).ToList();

    private void UpdateInsights()
    {
        if (IsInsightsView) Insights.Refresh();
    }

    // ------------------------------------------------------------------ Compare Units (EQM.16)

    public const int MaxCompared = 4;

    /// <summary>Compare is on with 2 to 4 units selected.</summary>
    public bool CanCompare => SelectedRows.Count is >= 2 and <= MaxCompared;

    public string CompareText => SelectedRows.Count > MaxCompared ? $"Compare (up to {MaxCompared})" : "Compare";

    [RelayCommand]
    private void Compare()
    {
        if (CanCompare) _host.CompareUnits(SelectedRows);
    }
}
