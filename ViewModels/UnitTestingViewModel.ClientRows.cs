using System;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Client Report Viewer's Test reports rows (CRV-07): for a client account the physicist's toolbar is replaced by report rows
/// (Test, Tested, Result, Received) with View report and Acknowledge at the row end and Export PDF in the row's menu, and a banner
/// over the list while a sent report is not acknowledged yet.
/// </summary>
public partial class UnitTestingViewModel
{
    /// <summary>A client account on its read-only tab: the report rows, not the physicist's toolbar.</summary>
    public bool IsClientView => IsReadOnly && ClientAccess.IsClient(GlobalConfig.currentUser);

    /// <summary>Raised after a client account acknowledged a report here (the page's summary changes).</summary>
    public event Action? ReportAcknowledged;

    /// <summary>The Received cell's words and tone: received (ok), not acknowledged yet (warn), or not sent yet (neutral).</summary>
    public static (string Text, string Tone) Received(TestSession session) => session.Delivery switch
    {
        { AcknowledgedDate: { } ack } => ($"Received {ack.ToString("d MMM", CultureInfo.CurrentCulture)}", StatusBadgeCell.Ok),
        not null => ("Not acknowledged yet", StatusBadgeCell.Warn),
        _ => ("Not sent yet", StatusBadgeCell.Neutral)
    };

    /// <summary>A signed, sent report the site has not acknowledged.</summary>
    public static bool AwaitsAcknowledgement(TestSession session) => session is { IsSigned: true, Delivery: { AcknowledgedDate: null } };

    /// <summary>The banner over the report rows: the oldest sent report not acknowledged yet; null hides it.</summary>
    public string? AcknowledgeNotice => IsClientView && Sessions.Where(AwaitsAcknowledgement).OrderBy(s => s.TestDate).FirstOrDefault() is { } s
        ? $"The {s.TestType} report of {s.TestDate:d} has not been acknowledged. Acknowledge it to tell your physicist it reached you."
        : null;

    private FlatTreeDataGridSource<TestSession> BuildClientSessionSource()
    {
        Sessions.CollectionChanged += (_, _) => OnPropertyChanged(nameof(AcknowledgeNotice));
        var source = new FlatTreeDataGridSource<TestSession>(Sessions)
            .WithTrimmedText("Test", s => s.TestType, TrimmedGridColumns.Share(2))
            .WithTrimmedText("Tested", s => s.TestDate.ToString("d", CultureInfo.CurrentCulture), GridLength.Auto);
        AddChipColumn(source, "Result", ResultChip, s => s.OverallResult);
        AddChipColumn(source, "Received", s => StatusBadgeCell.Create(Received(s).Text, Received(s).Tone), s => Received(s).Text);
        source.Columns.Add(new TemplateColumn<TestSession>(string.Empty,
            new FuncDataTemplate<TestSession>((item, _) => item is null ? new TextBlock() : RowActions(item)), null!, GridLength.Auto,
            new TemplateColumnOptions<TestSession> { CanUserResizeColumn = false, CanUserSortColumn = false }));
        return source;
    }

    /// <summary>The row end: View report, Acknowledge while it waits, and a menu with Export PDF.</summary>
    private Control RowActions(TestSession session)
    {
        var view = new Button { Classes = { "Ghost" }, Content = "View report", Command = ViewReportOfCommand, CommandParameter = session };
        ToolTip.SetTip(view, "View this report (Enter)");
        var more = new Button { Classes = { "Ghost", "IconButton" }, Content = new LucideIcon { Kind = LucideIconKind.Ellipsis } };
        ToolTip.SetTip(more, "More actions for this report");
        more.Flyout = new MenuFlyout
        {
            Items =
            {
                // RPT.19: the same report on screen, for a signed report.
                new MenuItem
                {
                    Header = "Interactive report", Icon = new LucideIcon { Kind = LucideIconKind.LayoutList },
                    Command = ViewInteractiveReportOfCommand, CommandParameter = session,
                    IsEnabled = CanOpenInteractiveReport(session, isClient: true)
                },
                new MenuItem
                {
                    Header = "Export PDF…", Icon = new LucideIcon { Kind = LucideIconKind.FileDown },
                    Command = ExportReportOfCommand, CommandParameter = (session, (Control)more)
                }
            }
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(view);
        if (AwaitsAcknowledgement(session))
            row.Children.Add(new Button { Classes = { "Secondary" }, Content = "Acknowledge", Command = AcknowledgeOfCommand, CommandParameter = session });
        row.Children.Add(more);
        return row;
    }

    /// <summary>Enter on a row: View report for a client account, the test itself for staff.</summary>
    [RelayCommand]
    private void OpenRow()
    {
        if (IsClientView) ViewReportCommand.Execute(null);
        else if (OpenTestCommand.CanExecute(null)) OpenTestCommand.Execute(null);
    }

    [RelayCommand]
    private void ViewReportOf(TestSession? session)
    {
        if (session is null) return;
        SelectedSession = session;
        ViewReportCommand.Execute(null);
    }

    [RelayCommand]
    private void ExportReportOf((TestSession Session, Control Anchor) target)
    {
        SelectedSession = target.Session;
        ExportReportCommand.Execute(target.Anchor);
    }

    [RelayCommand]
    private void AcknowledgeOf(TestSession? session)
    {
        if (session is null) return;
        SelectedSession = session;
        if (!CanClientAcknowledge) return;
        ClientAcknowledgeCommand.Execute(null);   // tells the page itself (ReportAcknowledged)
    }

    /// <summary>The banner's Acknowledge: the oldest report that waits.</summary>
    [RelayCommand]
    private void AcknowledgeOldest() =>
        AcknowledgeOf(Sessions.Where(AwaitsAcknowledgement).OrderBy(s => s.TestDate).FirstOrDefault());
}
