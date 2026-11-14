using System;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The Test Results tab's table: its columns, with Result and Signed as chips.</summary>
public partial class UnitTestingViewModel
{
    private FlatTreeDataGridSource<TestSession> BuildSessionSource()
    {
        var source = new FlatTreeDataGridSource<TestSession>(Sessions)
            .WithTextColumn("Date", s => s.TestDateDisplay, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Type", s => s.TestType, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Physicist", s => s.Physicist, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; });
        // Result and Signed are chips (Status is folded into Result as a Draft chip); Retest and Report stay narrow text columns.
        AddChipColumn(source, "Result", ResultChip, s => s.Status == TestSession.Draft ? TestSession.Draft : s.OverallResult);
        AddChipColumn(source, "Signed", SignedCell, s => s.IsSigned ? s.SignedBy : string.Empty);
        source
            .WithTextColumn("Retest", s => s.RetestOfSessionId == null ? "" : "Retest", o => { o.CanUserResize = false; o.IsReadOnly = true; })
            .WithTextColumn("Report", s => s.DeliveryDisplay, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; });
        return source;
    }

    /// <summary>
    /// The Result cell: a chip. A draft has no result yet, so it shows a neutral Draft chip (this replaces the old
    /// Status column); Pass and Fail get their chips, any other value (Incomplete, Recorded ...) a neutral one.
    /// </summary>
    public static Control ResultChip(TestSession session)
    {
        if (session.Status == TestSession.Draft) return StatusBadgeCell.Create(TestSession.Draft, StatusBadgeCell.Neutral);
        return StatusBadgeCell.Create(session.OverallResult, session.OverallResult switch
        {
            TestStatus.Pass => StatusBadgeCell.Pass,
            TestStatus.Fail => StatusBadgeCell.Fail,
            _ => StatusBadgeCell.Neutral
        });
    }

    /// <summary>The Signed cell: the signer's name (with the amendment version once amended), or a warning chip while unsigned.</summary>
    public static Control SignedCell(TestSession session)
    {
        if (!session.IsSigned) return StatusBadgeCell.Create("Not signed", StatusBadgeCell.Warning);
        return new TextBlock
        {
            Text = $"{session.SignedBy}{(session.Version > 1 ? $" (v{session.Version})" : "")}",
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
    }

    private static void AddChipColumn(FlatTreeDataGridSource<TestSession> source, string header,
        Func<TestSession, Control> cell, Func<TestSession, string?> sortText)
    {
        int Compare(TestSession? left, TestSession? right) =>
            string.Compare(left is null ? null : sortText(left), right is null ? null : sortText(right), StringComparison.CurrentCultureIgnoreCase);

        source.Columns.Add(new TemplateColumn<TestSession>(header,
            new FuncDataTemplate<TestSession>((item, _) => item is null ? new TextBlock() : cell(item)), null!, GridLength.Auto,
            new TemplateColumnOptions<TestSession>
            {
                CanUserResizeColumn = false,
                CanUserSortColumn = true,
                CompareAscending = Compare,
                CompareDescending = (left, right) => Compare(right, left)
            }));
    }
}
