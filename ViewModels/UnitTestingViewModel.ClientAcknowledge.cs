using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// Acknowledge on the Client Report Viewer's Test Results tab (#18, D305): a client account records that its site received a
/// signed, sent report. Staff use Mark Acknowledged instead; both set the same date.
/// </summary>
public partial class UnitTestingViewModel
{
    /// <summary>A client account (read-only tab) and a signed, sent report not acknowledged yet.</summary>
    public bool CanClientAcknowledge => IsReadOnly && ClientAccess.IsClient(GlobalConfig.currentUser)
                                        && SelectedSession is { IsSigned: true, Delivery: { AcknowledgedDate: null } };

    [RelayCommand]
    private void ClientAcknowledge()
    {
        if (!CanClientAcknowledge || SelectedSession is not { Id: { } id }) return;
        if (Try("Testing", () => ReportDeliveries.AcknowledgeAsClient(id, DateTime.Today), "Report acknowledged",
                "Could not acknowledge the report."))
            Refresh();
    }
}
