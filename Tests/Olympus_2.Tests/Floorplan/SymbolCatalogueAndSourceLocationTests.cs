using Olympus_2.Models;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Floorplan;

/// <summary>The CT, fluoroscopy and nuclear medicine symbols, the Symbols menu and "Use as source location".</summary>
public class SymbolCatalogueAndSourceLocationTests
{
    [Fact]
    public void Every_symbol_has_a_real_lucide_icon_and_a_valid_source_kind()
    {
        foreach (var s in FloorplanSymbols.All)
        {
            Assert.True(Enum.TryParse<Lucide.Avalonia.LucideIconKind>(s.Icon, out _), $"{s.Name}: no Lucide icon '{s.Icon}'");
            Assert.True(s.Width > 0 && s.Height > 0, s.Name);
            if (s.SourceKind is not null)
                Assert.Contains(s.SourceKind, FloorplanSourceKinds.All);
        }

        foreach (var kind in new[]
                 {
                     FloorplanSymbols.Door, FloorplanSymbols.Window, FloorplanSymbols.WallBucky, FloorplanSymbols.XrayTable,
                     FloorplanSymbols.XrayTube, FloorplanSymbols.Monitor, FloorplanSymbols.Desk, FloorplanSymbols.Cabinet,
                     FloorplanSymbols.Keyboard, FloorplanSymbols.Chair, FloorplanSymbols.Person, FloorplanSymbols.Text,
                     FloorplanSymbols.Image
                 })
        {
            var s = FloorplanSymbols.Get(kind);
            Assert.NotNull(s);
            Assert.InRange(s!.Width, 0.1, 3);
            Assert.InRange(s.Height, 0.1, 3);
        }

        Assert.Null(FloorplanSymbols.Get("Spaceship"));
        Assert.Equal(FloorplanSymbols.All.Count, FloorplanSymbols.All.Select(s => s.Kind).Distinct().Count());
    }

    [Theory]
    [InlineData("CtGantry", "CT", 2.1, 0.95)]
    [InlineData("MobileCArm", "Fluoroscopy", 1.9, 0.85)]
    [InlineData("CeilingShield", "Fluoroscopy", 0.6, 0.08)]
    [InlineData("SpectCamera", "Nuclear medicine", 2.2, 1.6)]
    [InlineData("SourceSafe", "Nuclear medicine", 0.6, 0.5)]
    [InlineData("XrayTable", "X-ray", 2.2, 0.8)]
    public void New_symbols_have_the_planned_group_and_size(string kind, string group, double w, double h)
    {
        var s = FloorplanSymbols.Get(kind)!;
        Assert.Equal(group, s.Group);
        Assert.Equal(w, s.Width);
        Assert.Equal(h, s.Height);
    }

    [Fact]
    public void The_symbols_menu_lists_every_symbol_except_text_and_image_by_group()
    {
        var groups = ShieldingDesignEditorViewModel.SymbolGroups;
        var kinds = groups.SelectMany(g => g.Items).Select(i => i.Kind).ToList();
        Assert.Equal(FloorplanSymbols.All.Count - 2, kinds.Count);
        Assert.DoesNotContain(FloorplanSymbols.Text, kinds);
        Assert.DoesNotContain(FloorplanSymbols.Image, kinds);
        Assert.Equal(new[] { "ARCHITECTURE", "X-RAY", "CT", "FLUOROSCOPY", "NUCLEAR MEDICINE", "FURNITURE & IT", "PEOPLE" },
            groups.Select(g => g.Title));
    }

    [Theory]
    [InlineData("CtGantry", FloorplanSourceKinds.CtIsocentre)]
    [InlineData("SpectCamera", FloorplanSourceKinds.NmSourceLocation)]
    [InlineData("PetCtGantry", FloorplanSourceKinds.NmSourceLocation)]
    [InlineData("UptakeChair", FloorplanSourceKinds.NmSourceLocation)]
    [InlineData("ImagingTable", FloorplanSourceKinds.NmSourceLocation)]
    [InlineData("DoseCalibrator", FloorplanSourceKinds.NmSourceLocation)]
    [InlineData("XrayTube", FloorplanSourceKinds.XrayTube)]
    public void Equipment_can_be_a_source_location(string kind, string sourceKind)
    {
        var m = new FloorplanModel();
        var item = new FloorplanItem { Kind = kind, X = 3, Y = 2 };
        m.Items.Add(item);
        var s = m.LinkSource(item)!;
        Assert.Equal(sourceKind, s.Kind);
        Assert.Equal(item.Id, s.LinkedItemId);
        Assert.Equal(3, s.X);
        Assert.Equal(2, s.Y);
        Assert.Equal(FloorplanSymbols.Get(kind)!.Name, s.Label);
        Assert.Same(s, m.LinkSource(item));            // linking twice keeps one source
        Assert.Single(m.Sources);
    }

    [Fact]
    public void Furniture_is_not_a_source_location()
    {
        var m = new FloorplanModel();
        var desk = new FloorplanItem { Kind = FloorplanSymbols.Desk };
        m.Items.Add(desk);
        Assert.Null(m.LinkSource(desk));
        Assert.Empty(m.Sources);
    }

    [Fact]
    public void A_linked_source_follows_its_symbol_and_goes_when_it_is_deleted()
    {
        var m = new FloorplanModel();
        var camera = new FloorplanItem { Kind = FloorplanSymbols.SpectCamera, X = 1, Y = 1, Label = "Camera 1" };
        m.Items.Add(camera);
        var s = m.LinkSource(camera)!;
        Assert.Equal("Camera 1", s.Label);
        var free = new FloorplanSource { X = 9, Y = 9 };
        m.Sources.Add(free);

        Assert.False(m.SyncLinkedSources());
        camera.X = 4;
        camera.Y = 5;
        camera.Rotation = 90;                          // the centre stays put
        Assert.True(m.SyncLinkedSources());
        Assert.Equal(4, s.X);
        Assert.Equal(5, s.Y);

        m.Items.Remove(camera);
        Assert.True(m.SyncLinkedSources());
        Assert.Same(free, Assert.Single(m.Sources));
        Assert.Equal(9, free.X);
    }
}
