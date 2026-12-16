using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Money;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>The bell's agreements to renew (Q30): one notice per agreement, unread again when it has ended or its end changes.</summary>
internal static class AgreementRenewals
{
    public static IEnumerable<NotificationItem> Items(IEnumerable<ServiceAgreement> agreements, DateTime today) => agreements.Select(a =>
    {
        var ended = a.DaysLeft(today) < 0;
        return new NotificationItem(NotificationKind.AgreementRenewal, $"agreement:{a.Id}:{a.End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}:{(ended ? "ended" : "soon")}",
            a.ClientName, $"{a.Title} · {a.RenewalText(today)}", ended ? "Ended" : a.Renews ? "Renews soon" : "Ends soon", ended, a.End,
            new DashboardDestination(ApplicationPageNames.ServiceAgreements, AgreementId: a.Id));
    });
}
