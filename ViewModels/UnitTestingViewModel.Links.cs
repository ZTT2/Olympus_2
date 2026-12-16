using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

// Share Report Link… on the Test Results tab (Q87): one signed report behind an expiring link, for a person without an account.
public partial class UnitTestingViewModel
{
    private ExpiringLinkDialogs? _links;

    internal ExpiringLinkDialogs Links => _links ??= new ExpiringLinkDialogs(_dialog, (m, ok) => _notify("Testing", m, ok));

    /// <summary>A signed, complete test: the same rule as the client portal.</summary>
    public bool CanShareReportLink => CanManage && SelectedSession is { Id: not null, IsComplete: true, IsSigned: true, IsImported: false };

    [RelayCommand]
    private Task ShareReportLink()
    {
        if (!CanShareReportLink || SelectedSession is not { Id: { } id } || _site is not { } site || _unit is not { } unit) return Task.CompletedTask;
        return Links.StartAsync(async () =>
        {
            var session = TestManager.GetSession(id) ?? throw new InvalidOperationException(TestGone);
            if (!session.IsSigned || !session.IsComplete) throw new InvalidOperationException("Only a signed, complete test can have a link.");
            var uid = ExpiringLinkDialogs.UidOf("TestSessions", id);
            var seq = ExpiringLinkDialogs.SyncedSeq(uid);   // the version the PDF is made from
            var pdf = await TestReportService.GeneratePdfAsync(site, unit, session, new RenderOptions(ClientCopy: true), CancellationToken.None);
            if (ExpiringLinkDialogs.SyncedSeq(uid) != seq) throw new InvalidOperationException(ExpiringLinkDialogs.WaitsForSync);
            return ExpiringLinkDialogs.ForReport(site, unit, session, uid, seq, pdf);
        });
    }
}
