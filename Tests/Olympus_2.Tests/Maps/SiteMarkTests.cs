using System.Diagnostics;
using Olympus_2.Models;
using Olympus_2.Services.Maps;

namespace Olympus_2.Tests.Maps;

/// <summary>Count marks: which sites share one, how they come apart, and where the sites at one place are spread to.</summary>
public class SiteMarkTests
{
    private static SiteMapPin Pin(int id, double latitude, double longitude, PinTone tone = PinTone.Success) =>
        new(id, $"Site {id}", latitude, longitude, tone, $"Site {id}", [], false);

    private static List<SiteMapPin> Many(int count)
    {
        var random = new Random(7);
        return Enumerable.Range(1, count).Select(i => Pin(i, 25 + random.NextDouble() * 24, -124 + random.NextDouble() * 55)).ToList();
    }

    [Fact]
    public void Sites_that_would_overlap_share_one_mark_with_their_number_and_the_worst_tone()
    {
        var index = new SiteMarkIndex([Pin(1, 47.60, -122.33), Pin(2, 47.61, -122.30, PinTone.Error), Pin(3, 47.62, -122.35, PinTone.Warning), Pin(4, 61.2, -149.9)]);

        var marks = index.At(4);
        Assert.Equal(2, marks.Count);
        var seattle = marks.Single(m => m.IsCount);
        Assert.Equal(3, seattle.Count);
        Assert.Equal(PinTone.Error, seattle.Tone);
        Assert.Equal(4, index.At(16).Count);
        Assert.All(index.At(16), m => Assert.False(m.IsCount));
    }

    [Fact]
    public void At_every_zoom_each_site_is_in_one_mark_and_no_two_marks_overlap()
    {
        var index = new SiteMarkIndex(Many(300));
        for (double zoom = WebMercator.MinZoom; zoom <= WebMercator.MaxZoom; zoom += 0.5)
        {
            var marks = index.At(zoom);
            Assert.Equal(Enumerable.Range(1, 300), marks.SelectMany(m => m.Pins).Select(p => p.SiteId).Order());
            var scale = Math.Pow(2, zoom);
            for (var i = 0; i < marks.Count; i++)
            for (var j = i + 1; j < marks.Count; j++)
            {
                var (dx, dy) = ((marks[i].World.X - marks[j].World.X) * scale, (marks[i].World.Y - marks[j].World.Y) * scale);
                Assert.True(dx * dx + dy * dy >= SiteMarkIndex.Reach * SiteMarkIndex.Reach * 0.999);
            }
        }
    }

    [Fact]
    public void Zooming_in_only_splits_marks_and_nothing_changes_between_two_steps_or_with_the_order_of_the_sites()
    {
        var pins = Many(200);
        var index = new SiteMarkIndex(pins);
        for (double zoom = WebMercator.MinZoom; zoom < WebMercator.MaxZoom; zoom += 0.5)
        {
            var outer = index.At(zoom);
            Assert.Same(outer, index.At(zoom + 0.49));
            var of = outer.SelectMany((m, i) => m.Pins.Select(p => (p.SiteId, Mark: i))).ToDictionary(x => x.SiteId, x => x.Mark);
            Assert.All(index.At(zoom + 0.5), m => Assert.Single(m.Pins.Select(p => of[p.SiteId]).Distinct()));
        }

        pins.Reverse();
        Assert.Equal(Text(index.At(5)), Text(new SiteMarkIndex(pins).At(5)));
        return;

        static string Text(IEnumerable<SiteMark> marks) => string.Join(";", marks.Select(m => string.Join(",", m.Pins.Select(p => p.SiteId))).Order());
    }

    [Fact]
    public void The_split_zoom_is_the_first_one_where_the_sites_come_apart()
    {
        var index = new SiteMarkIndex([Pin(1, 47.60, -122.33), Pin(2, 47.61, -122.30)]);
        var mark = Assert.Single(index.At(5));
        var split = index.SplitZoom(mark)!.Value;
        Assert.Single(index.At(split - 0.5));
        Assert.Equal(2, index.At(split).Count);
        Assert.False(index.IsSamePlace(mark));
    }

    [Fact]
    public void Sites_at_the_same_place_never_come_apart_and_are_spread_out_clear_of_each_other()
    {
        var index = new SiteMarkIndex([Pin(1, 47.6, -122.33), Pin(2, 47.6, -122.33), Pin(3, 47.60001, -122.33)]);
        Assert.True(index.IsSamePlace(Assert.Single(index.At(10))));
        Assert.False(index.IsSamePlace(new SiteMarkIndex([Pin(9, 1, 1)]).At(4)[0]));   // one pin is no count mark

        foreach (var count in new[] { 2, 3, 8, 9, 40 })
        {
            var offsets = SiteMarkIndex.SpreadOffsets(count);
            Assert.Equal(count, offsets.Count);
            Assert.All(offsets, o => Assert.True(Math.Sqrt(o.X * o.X + o.Y * o.Y) > 30));
            for (var i = 0; i < count; i++)
            for (var j = i + 1; j < count; j++)
                Assert.True(Math.Pow(offsets[i].X - offsets[j].X, 2) + Math.Pow(offsets[i].Y - offsets[j].Y, 2) >= 20 * 20);
        }
    }

    [Fact]
    public void Two_thousand_sites_are_grouped_in_less_than_a_second()
    {
        _ = new SiteMarkIndex(Many(144));
        var pins = Many(2000);
        var clock = Stopwatch.StartNew();
        var index = new SiteMarkIndex(pins);
        clock.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"2,000 sites: {clock.ElapsedMilliseconds} ms");
        Assert.True(clock.ElapsedMilliseconds < 1000, $"{clock.ElapsedMilliseconds} ms");
        Assert.Equal(2000, index.At(3).Sum(m => m.Count));
    }
}
