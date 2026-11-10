using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites.Formulas;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The MathBlock control and MathRenderer: layout, headless rendering and PNG output.</summary>
public class MathBlockTests
{
    private sealed class FakeSymbols : IFormulaSymbols
    {
        private readonly Dictionary<string, string> _symbols = new();

        public FakeSymbols WithSymbol(string id, string typst)
        {
            _symbols[id] = typst;
            return this;
        }

        public string? SymbolFor(ReferencePath path) => _symbols.GetValueOrDefault(path.Id);

        public string? ValueTextFor(ReferencePath path) => null;
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 800, Height = 600, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static MathNode T(string source) => FormulaTypesetter.TypesetOrRaw(source);

    [AvaloniaFact]
    public void Measures_a_fraction_taller_than_a_row()
    {
        var fraction = MathRenderer.Measure(T("{a} / {b}"), 14);
        var row = MathRenderer.Measure(T("{a} + {b}"), 14);

        Assert.True(fraction.Height > row.Height, $"fraction {fraction.Height} vs row {row.Height}");
        Assert.True(row.Width > 0);
    }

    [AvaloniaFact]
    public void Renders_each_guide_example_without_throwing()
    {
        var panel = new StackPanel();
        var blocks = FormulaGuide.Examples.Select(e => new MathBlock { Formula = e }).ToList();
        foreach (var block in blocks) panel.Children.Add(block);

        var window = Show(new ScrollViewer { Content = panel });
        try
        {
            window.UpdateLayout();

            Assert.NotNull(window.CaptureRenderedFrame());
            foreach (var block in blocks)
            {
                Assert.True(block.DesiredSize.Width > 0, $"{block.Formula} measured empty");
                Assert.False(block.RenderedNode is MathText { Hue: MathHue.Error }, $"{block.Formula} fell back to raw text");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Invalid_formula_renders_raw_text()
    {
        var invalid = new MathBlock { Formula = "(1 +" };
        // A reference whose Symbol field is itself invalid Typst.
        var badSymbol = new MathBlock
        {
            Formula = "{kvp80} / 2",
            Symbols = new FakeSymbols().WithSymbol("kvp80", "\"unterminated")
        };
        var plain = new MathBlock { Formula = "1 + 2", UseColors = false };
        var window = Show(new StackPanel { Children = { invalid, badSymbol, plain } });
        try
        {
            window.UpdateLayout();

            Assert.NotNull(window.CaptureRenderedFrame());
            var raw = Assert.IsType<MathText>(invalid.RenderedNode);
            Assert.Equal("(1 +", raw.Text);
            Assert.Equal(MathHue.Error, raw.Hue);
            Assert.True(invalid.DesiredSize.Width > 0);
            Assert.True(badSymbol.DesiredSize.Width > 0);
            Assert.IsType<MathFraction>(badSymbol.RenderedNode);   // an invalid Symbol falls back to the reference itself, not raw text

            // Changing the formula re-typesets it.
            invalid.Formula = "1 / 2";
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<MathFraction>(invalid.RenderedNode);
            Assert.NotNull(window.CaptureRenderedFrame());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RenderPng_returns_png_bytes()
    {
        var png = MathRenderer.RenderPng(T("sqrt({x}^2 + 1) / 2"), 14);

        Assert.True(png.Length > 24);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png.Take(4).ToArray());
        // IHDR width, big-endian, at bytes 16–19.
        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        Assert.True(width > 10, $"width {width}");
    }

    /// <summary>
    /// Eyeball check: set OLYMPUS_MATH_PREVIEW to an output .png path and run this test to render
    /// every guide example (print palette, 3× scale) into one tall image. Skipped otherwise.
    /// </summary>
    [AvaloniaFact]
    public void Preview_png_for_eyeballing()
    {
        var path = Environment.GetEnvironmentVariable("OLYMPUS_MATH_PREVIEW");
        if (string.IsNullOrWhiteSpace(path)) Assert.Skip("Set OLYMPUS_MATH_PREVIEW to an output .png path to run this eyeball check.");

        const double fontSize = 18, scale = 3, gap = 8, labelSize = 9;
        var label = new Typeface(FontFamily.Default);
        var nodes = FormulaGuide.Examples.Select(e => (Source: e, Node: T(e))).ToList();
        var sizes = nodes.Select(n => MathRenderer.Measure(n.Node, fontSize)).ToList();
        var width = Math.Max(200, sizes.Max(s => s.Width)) + 2 * gap;
        var height = sizes.Sum(s => s.Height + labelSize * 1.6 + gap) + gap;

        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale)), new Vector(96, 96));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.FillRectangle(Brushes.White, new Rect(0, 0, width * scale, height * scale));
            using (ctx.PushTransform(Matrix.CreateScale(scale, scale)))
            {
                var y = gap;
                for (var i = 0; i < nodes.Count; i++)
                {
                    var text = new FormattedText(nodes[i].Source, System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, label, labelSize, Brushes.Gray);
                    ctx.DrawText(text, new Point(gap, y));
                    y += labelSize * 1.6;
                    MathRenderer.Draw(ctx, nodes[i].Node, new Point(gap, y), fontSize, MathPalette.Print);
                    ctx.DrawRectangle(null, new Pen(Brushes.LightGray, 0.5),
                        new Rect(gap, y, sizes[i].Width, sizes[i].Height));
                    y += sizes[i].Height + gap;
                }
            }
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        bitmap.Save(path, new PngBitmapEncoderOptions());
        Assert.True(File.Exists(path));
    }
}
