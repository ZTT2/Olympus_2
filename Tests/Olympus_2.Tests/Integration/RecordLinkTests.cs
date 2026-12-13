using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>QR labels: record links, the label sheet, and a scanned label in the search box opening the unit or instrument.</summary>
public class RecordLinkTests
{
    private static string UidOf(string table, int id) =>
        Db.Query($"SELECT Uid FROM {table} WHERE ID = $id", r => r.GetString(0), ("$id", id)).Single();

    private static TestInstrument AddInstrument(string name, bool retired = false)
    {
        var instrument = new TestInstrument { Name = name, Category = "Ion chamber", Make = "RTI", Model = "Piranha", SerialNumber = "PIR-7", IsRetired = retired };
        InstrumentManager.Save(instrument);
        return instrument;
    }

    private static User Physicist => new() { UserId = 9001, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };

    [Theory]
    [InlineData("olympus://unit/0a1b2c", RecordLinkKind.Unit, "0a1b2c")]
    [InlineData("  OLYMPUS://Instrument/0A1B2C/ ", RecordLinkKind.Instrument, "0a1b2c")]
    public void A_record_link_is_read_whatever_its_case(string text, RecordLinkKind kind, string uid)
    {
        var link = RecordLinks.Parse(text);
        Assert.Equal(new RecordLink(kind, uid), link);
        Assert.Equal($"olympus://{(kind == RecordLinkKind.Unit ? "unit" : "instrument")}/{uid}", link!.Text);
    }

    [Theory]
    [InlineData("SN-1")]
    [InlineData("olympus://room/abc")]   // a site link is a record link since Copy Link (SHL.06)
    [InlineData("olympus://unit/")]
    [InlineData("olympus://unit/ab cd")]
    [InlineData("https://unit/abc")]
    [InlineData(null)]
    public void Other_text_is_not_a_record_link(string? text) => Assert.Null(RecordLinks.Parse(text));

    [Fact]
    public void Labels_carry_the_sync_uid_and_the_sheet_is_a_pdf()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Label Hospital", "LBL-1");
        var instrument = AddInstrument("Piranha 657");

        var unitLabel = Assert.Single(RecordLinks.UnitLabels(new[] { unit }));
        Assert.Equal($"olympus://unit/{UidOf("Units", unit.id!.Value)}", unitLabel.Link);
        Assert.Contains("Label Hospital", unitLabel.Place);
        Assert.Equal("LBL-1", unitLabel.SerialNumber);
        var instrumentLabel = Assert.Single(RecordLinks.InstrumentLabels(new[] { instrument }));
        Assert.Equal($"olympus://instrument/{UidOf("TestInstruments", instrument.Id!.Value)}", instrumentLabel.Link);
        Assert.Equal("Piranha 657", instrumentLabel.Title);

        var pdf = LabelSheetService.GeneratePdf(new[] { unitLabel, instrumentLabel, unitLabel, instrumentLabel });
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Throws<InvalidOperationException>(() => LabelSheetService.GeneratePdf(Array.Empty<RecordLabel>()));
        Assert.EndsWith(".pdf", LabelSheetService.FileName("Label Hospital"));
        _ = site;
    }

    [Fact]
    public void A_scanned_unit_label_finds_the_unit_only_for_accounts_that_see_its_site()
    {
        using var db = TestDatabase.Create();
        var (mine, _) = db.AddSiteAndUnit("Client Hospital", "MINE-1");
        var (_, theirs) = db.AddSiteAndUnit("Other Hospital", "THEIRS-1");
        var link = RecordLinks.Parse($"olympus://unit/{UidOf("Units", theirs.id!.Value).ToUpperInvariant()}")!;

        var hit = RecordLinks.Resolve(link, Physicist);
        Assert.NotNull(hit);
        Assert.Equal(SearchHit.Unit, hit.Kind);
        Assert.Equal(theirs.id, hit.UnitId);
        Assert.Equal(theirs.SiteID, hit.SiteId);

        var clientId = UserManager.AddUser(new User { Username = "client1", FirstName = "C", LastName = "L", AccessLevel = AccessLevels.Client },
            "Client-pass-123!");
        ClientAccess.SetSites(clientId, new[] { mine.SiteID!.Value });
        Assert.Null(RecordLinks.Resolve(link, UserManager.GetUser(clientId)));
        Assert.Null(RecordLinks.Resolve(new RecordLink(RecordLinkKind.Unit, "ffffffff"), Physicist));
    }

    [Fact]
    public void A_scanned_instrument_label_opens_it_in_test_equipment_for_physicists_only()
    {
        using var db = TestDatabase.Create();
        var instrument = AddInstrument("Piranha 657");
        var link = new RecordLink(RecordLinkKind.Instrument, UidOf("TestInstruments", instrument.Id!.Value));

        var hit = RecordLinks.Resolve(link, Physicist);
        Assert.NotNull(hit);
        Assert.Equal(new SearchAction(SearchActionKind.OpenInstrument, InstrumentId: instrument.Id), hit.Action);
        Assert.Null(RecordLinks.Resolve(link, new User { UserId = 9002, Username = "client", AccessLevel = AccessLevels.Client }));
    }

    [AvaloniaFact]
    public void A_label_scanned_into_the_search_box_lists_only_its_record()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Searchable Site", "SN-1");
        GlobalConfig.currentUser = Physicist;
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.SearchText = RecordLinks.Format(RecordLinkKind.Unit, UidOf("Units", unit.id!.Value));
            // The unit first (Enter, the scanner's last key, opens it), then Record today's QC for it (QC.18).
            Assert.Equal(2, home.SearchResults.Count);
            var hit = home.SearchResults[0];
            Assert.Equal((SearchHit.Unit, unit.id), (hit.Kind, hit.UnitId));
            Assert.Same(hit, home.SelectedHit);
            Assert.Equal(SearchActionKind.RecordQc, home.SearchResults[1].Action?.Kind);

            home.SearchText = "olympus://unit/0000";
            Assert.Empty(home.SearchResults);
            Assert.True(home.HasNoSearchResults);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Revealing_an_instrument_selects_it_and_shows_retired_ones()
    {
        using var db = TestDatabase.Create();
        AddInstrument("Piranha 657");
        var old = AddInstrument("Old chamber", retired: true);
        var page = new TestEquipmentViewModel();
        page.Filters.SearchText = "Piranha";

        page.Reveal(old.Id!.Value);
        Assert.True(page.Filters.IsOn(TestEquipmentViewModel.RetiredKey));   // the Retired chip shows the retired instrument
        Assert.Equal(string.Empty, page.Filters.SearchText);
        Assert.Equal(old.Id, page.Selected?.Id);
        Assert.Equal("Old chamber", Assert.Single(page.ListedInstruments).Name);
    }
}
