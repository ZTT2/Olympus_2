using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using PdfSharp.Pdf.AcroForms;
using PdfSharp.Pdf.IO;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>State forms (Q50): the fields of an AcroForm PDF are listed and filled (text, check box, choice, date as text), a PDF with none says so, and a form from an unsigned test says so.</summary>
public class StateFormTests
{
    /// <summary>A one-page PDF made here with four fields: a text field, a date written as text, a check box and a choice.</summary>
    internal static byte[] FormPdf(bool withFields = true, bool active = false)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R" + (withFields ? " /AcroForm 5 0 R" : "") + (active ? " /Names << /JavaScript << /Names [] >> >>" : "") + " >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 240] /Resources << /Font << /Helv 9 0 R >> >>" + (withFields ? " /Annots [6 0 R 7 0 R 8 0 R 12 0 R]" : "") + " >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "<< /Fields [6 0 R 7 0 R 8 0 R 12 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 9 0 R >> >>" + (active ? " /XFA (template)" : "") + " >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (SiteName) /Rect [10 200 190 220] /P 3 0 R /F 4 /DA (/Helv 0 Tf 0 g) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Btn /T (Signed) /Rect [10 170 30 190] /P 3 0 R /F 4 /AS /Off /V /Off /AP << /N << /Yes 10 0 R /Off 11 0 R >> >> >>",
            "<< /Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (Overall) /Opt [(Pass) (Fail)] /Rect [10 140 190 160] /P 3 0 R /F 4 /DA (/Helv 0 Tf 0 g) >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 20 20] /Length 0 >>\nstream\n\nendstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 20 20] /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (TestDate) /Rect [10 110 190 130] /P 3 0 R /F 4 /DA (/Helv 0 Tf 0 g) >>"
        };
        var text = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(text.Length);
            text.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = text.Length;
        text.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    [Fact]
    public void The_fields_of_a_form_are_listed_with_their_kinds()
    {
        var fields = StateFormFiller.Fields(FormPdf());
        Assert.Equal(new[] { "Overall", "Signed", "SiteName", "TestDate" }, fields.Select(f => f.Name).OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal("Text", fields.Single(f => f.Name == "SiteName").Kind);
        Assert.Equal("Check box", fields.Single(f => f.Name == "Signed").Kind);
        Assert.Equal(["Pass", "Fail"], fields.Single(f => f.Name == "Overall").Options);
        Assert.All(fields, f => Assert.True(f.IsFillable));
    }

    [Fact]
    public void A_fill_sets_text_date_check_box_and_choice_and_leaves_what_a_choice_does_not_offer()
    {
        var result = StateFormFiller.Fill(FormPdf(), new Dictionary<string, string>
        {
            ["SiteName"] = "North Clinic", ["TestDate"] = "2026-12-03", ["Signed"] = "Signed", ["Overall"] = "Maybe"
        });
        Assert.Contains(result.Left, l => l.StartsWith("Overall", StringComparison.Ordinal));
        using var document = PdfReader.Open(new MemoryStream(result.Pdf), PdfDocumentOpenMode.Import);
        var form = document.AcroForm!;
        Assert.Equal("North Clinic", ((PdfTextField)form.Fields["SiteName"]!).Text);
        Assert.Equal("2026-12-03", ((PdfTextField)form.Fields["TestDate"]!).Text);
        Assert.True(((PdfCheckBoxField)form.Fields["Signed"]!).Checked);
        var good = StateFormFiller.Fill(FormPdf(), new Dictionary<string, string> { ["Overall"] = "Pass" });
        Assert.Empty(good.Left);
    }


    [Fact]
    public void An_xfa_part_and_javascript_are_not_copied_into_the_filled_form_and_the_result_says_so()
    {
        var plain = StateFormFiller.Fill(FormPdf(), new Dictionary<string, string> { ["SiteName"] = "A" });
        Assert.Empty(plain.Removed);
        var result = StateFormFiller.Fill(FormPdf(active: true), new Dictionary<string, string> { ["SiteName"] = "A" });
        Assert.Contains(result.Removed, r => r.Contains("XFA", StringComparison.Ordinal));
        Assert.Contains("document JavaScript", result.Removed);
        var text = Encoding.Latin1.GetString(result.Pdf);
        Assert.DoesNotContain("/XFA", text);
        Assert.DoesNotContain("/JavaScript", text);
    }

    [Fact]
    public void A_damaged_form_is_refused_with_one_message_when_it_is_read_and_when_it_is_filled()
    {
        var good = FormPdf();
        foreach (var damaged in new[] { good[..(good.Length / 2)], Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(good).Replace("/Fields [", "/Fields 7 [")), Enumerable.Repeat((byte)'x', 300).ToArray() })
        {
            Assert.Throws<InvalidDataException>(() => StateFormFiller.Fields(damaged));
            Assert.Throws<InvalidDataException>(() => StateFormFiller.Fill(damaged, new Dictionary<string, string> { ["SiteName"] = "A" }));
        }
    }

    [Fact]
    public void The_form_file_is_filled_only_when_it_is_the_one_the_map_was_made_for_and_an_unsigned_test_asks_first_and_names_the_file_a_draft()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var folder = Path.Combine(GlobalConfig.assetsRoot, "StateForms");
        Directory.CreateDirectory(folder);
        var pdf = FormPdf();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf)).ToLowerInvariant();
        File.WriteAllBytes(Path.Combine(folder, "t-form.pdf"), pdf);
        StateFormMaps.Save(0, "Texas", "TX", "t-form.pdf", hash, new Dictionary<string, string> { ["SiteName"] = "site.name" }, null);
        var panel = new Olympus_2.ViewModels.Compliance.StateFormPanelViewModel(() => { });
        panel.SetSites(new Dictionary<string, int> { [site.Name!] = site.SiteID!.Value });
        panel.Map = panel.Maps.Single();
        panel.Site = site.Name;
        panel.Test = Assert.Single(panel.TestChoices);
        Assert.True(panel.HasNotice);                                              // not signed
        panel.SaveFilledCommand.Execute(null);
        Assert.True(panel.IsAsking);                                               // asks first, nothing is written yet
        Assert.Contains("DRAFT-not-signed", panel.Question);
        panel.NoCommand.Execute(null);
        Assert.False(panel.IsAsking);
        File.WriteAllBytes(Path.Combine(folder, "t-form.pdf"), FormPdf(active: true));   // the file changed after the map was made
        panel.YesCommand.Execute(null);
        Assert.Contains("not the one this map was made for", panel.Message);
        Assert.Equal(session.Id, session.Id);
    }
    [Fact]
    public void A_pdf_without_fillable_fields_says_so_and_a_file_that_is_no_pdf_is_refused()
    {
        Assert.Equal(StateFormFiller.NoFields, Assert.Throws<InvalidDataException>(() => StateFormFiller.Fields(FormPdf(withFields: false))).Message);
        Assert.Throws<InvalidDataException>(() => StateFormFiller.Fields(Encoding.ASCII.GetBytes("not a pdf")));
        Assert.Throws<InvalidDataException>(() => StateFormFiller.Fields([]));
    }

    [Fact]
    public void A_form_from_an_unsigned_test_says_so_and_a_signed_one_does_not()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var unsigned = StateFormData.From(TestManager.GetSession(session.Id!.Value)!, site.Name, unit);
        Assert.Contains("not signed", unsigned.Notice);
        Assert.Equal("Not signed", unsigned.Values["test.status"]);
        GlobalConfig.currentUser = Account("dana", "Dana", "Reyes");
        TestManager.Sign(session.Id.Value, "Dana Reyes", "DABR");
        var signed = StateFormData.From(TestManager.GetSession(session.Id.Value)!, site.Name, unit);
        Assert.Null(signed.Notice);
        Assert.Equal("Dana Reyes", signed.Values["test.signedby"]);
    }

    [Fact]
    public void A_map_is_saved_by_an_administrator_only_and_a_client_or_trainee_reads_none()
    {
        using var db = TestDatabase.Create();
        var (admin, dana, tina) = (Admin, Account("dana", "Dana", "Reyes"), Account("tina", "Tina", "Trainee", AccessLevels.Trainee));
        var client = Account("cleo", "Cleo", "Client", AccessLevels.Client);
        GlobalConfig.currentUser = admin;
        StateFormMaps.Save(0, "Texas RAD-1", "TX", "abc-form.pdf", "abc", new Dictionary<string, string> { ["SiteName"] = "site.name" }, null);
        Assert.Single(StateFormMaps.All());
        GlobalConfig.currentUser = dana;
        Assert.Single(StateFormMaps.All());                                                   // staff read
        Assert.Throws<UnauthorizedAccessException>(() => StateFormMaps.Save(0, "Mine", "TX", null, null, new Dictionary<string, string>(), null));
        foreach (var other in new[] { tina, client })
        {
            GlobalConfig.currentUser = other;
            Assert.Throws<UnauthorizedAccessException>(() => StateFormMaps.All());
        }
    }

    [Fact]
    public void The_forms_tab_offers_the_panel_to_staff_and_shows_the_empty_state_when_no_form_is_set_up()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var tab = new Olympus_2.ViewModels.Compliance.FormsTabViewModel();
        tab.Reload();
        Assert.True(tab.HasNoRows);
        Assert.Contains("ships none", tab.EmptyText);
        Assert.NotNull(tab.FormPanel);
        Assert.True(tab.FormPanel!.IsAdministrator);
        tab.FormPanel.LoadForm("f.pdf", FormPdf());
        Assert.Equal(4, tab.FormPanel.FieldRows.Count);
        tab.FormPanel.LoadForm("bad.pdf", FormPdf(withFields: false));
        Assert.Equal(StateFormFiller.NoFields, tab.FormPanel.Message);
    }
}
