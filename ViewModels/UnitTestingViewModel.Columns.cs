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
        if (IsClientView) return BuildClientSessionSource();   // CRV-07: report rows for a client account
        var source = new FlatTreeDataGridSource<TestSession>(Sessions)
            .WithTrimmedText("Date", s => s.TestDateDisplay, GridLength.Auto)
            // Type and Physicist share the width left over and trim, so the Result to Report columns stay in view.
            .WithTrimmedText("Type", s => s.TestType, TrimmedGridColumns.Share(2))
            .WithTrimmedText("Physicist", s => s.Physicist, TrimmedGridColumns.Share());
        // Result and Signed are chips (Status is folded into Result as a Draft chip); Retest and Report stay narrow text columns.
        AddChipColumn(source, "Result", ResultCell, s => s.Status == TestSession.Draft ? TestSession.Draft : s.OverallResult);
        AddChipColumn(source, "Signed", SignedCell, s => s.IsImported ? TestSession.Imported : s.IsSigned ? s.SignedBy : string.Empty);
        source
            .WithTextColumn("Retest", s => s.RetestOfSessionId == null ? "" : "Retest", o => { o.CanUserResize = false; o.IsReadOnly = true; })
            .WithTrimmedText("Review", s => s.ReviewDisplay, TrimmedGridColumns.Share())
            .WithTrimmedText("Report", s => s.DeliveryDisplay, TrimmedGridColumns.Share());
        return source;
    }

    /// <summary>
    /// The Result cell: a chip. A draft has no result yet, so it shows a neutral Draft chip (this replaces the old
    /// Status column); Pass and Fail get their chips, any other value (Incomplete, Recorded ...) a neutral one.
    /// </summary>
    public static Control ResultChip(TestSession session)
    {
        if (session.Status == TestSession.Draft) return StatusBadgeCell.Create(TestSession.Draft, StatusBadgeCell.Neutral);
        // An imported test has an overall result only when its source gave one (Q37).
        if (session.IsImported && string.IsNullOrWhiteSpace(session.OverallResult)) return StatusBadgeCell.Create("Not given", StatusBadgeCell.Neutral);
        return StatusBadgeCell.Create(session.OverallResult, session.OverallResult switch
        {
            TestStatus.Pass => StatusBadgeCell.Pass,
            TestStatus.Fail => StatusBadgeCell.Fail,
            _ => StatusBadgeCell.Neutral
        });
    }

    /// <summary>The Signed cell: the signer's name (with the amendment version once amended), a warning chip while unsigned, or who imported it (Q37).</summary>
    public static Control SignedCell(TestSession session)
    {
        if (session.ImportedText is { } imported)
        {
            var chip = StatusBadgeCell.Create(TestSession.Imported, StatusBadgeCell.Neutral);
            ToolTip.SetTip(chip, imported + ". Not done or signed in Olympus.");
            return chip;
        }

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
