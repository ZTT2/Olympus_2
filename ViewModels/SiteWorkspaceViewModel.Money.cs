using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.ViewModels.Money;

namespace Olympus_2.ViewModels;

/// <summary>A site's agreements, visit expenses and capital plan (QoL D3) in the Site Workspace: the Overview's card and the ⋯ menu.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The Overview's Agreement card; null when no agreement counts for the site. A site's own agreement comes before its group's.</summary>
    private OverviewCard? AgreementCard(WorkspaceRecordData r)
    {
        var shown = r.Agreements.Where(a => a.DaysLeft(r.Today) >= -RenewalEndedDays).OrderByDescending(a => a.SiteId is not null).ThenByDescending(a => a.GroupLevel).ThenBy(a => a.End).ToList();
        if (shown.Count == 0) return null;
        return ListCard("Agreement", shown.Count.Plural("agreement"),
            shown.Take(3).Select(a => new OverviewItem(a.Title, (a.SiteId is null ? $"{a.ClientName} · " : "") + a.RenewalText(r.Today), AgreementItem.BadgeOf(a, r.Today), OpenAgreement(a.Id))).ToList(),
            "", OpenAgreement(shown[0].Id));
    }

    /// <summary>An agreement that ended stays on the card for as long as the bell shows it.</summary>
    private const int RenewalEndedDays = 30;

    private RelayCommand OpenAgreement(int id) => new(() => OpenElsewhere?.Invoke(new DashboardDestination(ApplicationPageNames.ServiceAgreements, AgreementId: id)));

    /// <summary>The ⋯ menu's actions for staff.</summary>
    private IEnumerable<WorkspaceAction> SiteMoneyActions(WorkspaceRecordData r)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser) || r.Site.SiteID is not { } site) yield break;
        var name = r.Site.Name ?? "Site";
        yield return WorkspaceAction.Of("Visit Expenses…", () => VisitExpensesViewModel.Open(Dialog, site, name, DateTime.Today));
        yield return WorkspaceAction.Of("Agreement of a Visit…", () => VisitAgreementViewModel.Open(Dialog, site, name, r.Sessions.Max(s => (DateTime?)s.Session.TestDate) ?? DateTime.Today));
        yield return WorkspaceAction.Of("Capital Plan…", () => CapitalPlanViewModel.Open(Dialog, name, () => [site], (title, message) => NotifyUser(title, message)));
    }
}
