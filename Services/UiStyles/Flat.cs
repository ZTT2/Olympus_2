namespace Olympus_2.Services.UiStyles;

/// <summary>Flat: no shadows and no outlines; panels are told apart by their fill, fields by an underline. The cheapest style to draw.</summary>
public sealed class Flat : StyleRecipe
{
    public override string Name => "Flat";
    public override string Description => "No shadows or outlines, hairline dividers. The lightest to draw.";

    protected override void Define(StyleMaterials m, bool light)
    {
        m.Brush(Material.PanelEdge, Mix.None)
            .Brush(Material.InsetEdge, Mix.None)
            .Brush(Material.Divider, Mix.Of("BorderColor").A(0.55))
            .Brush(Material.ButtonFace, "SurfaceRaisedColor")
            .Brush(Material.ButtonEdge, Mix.None)
            .Brush(Material.InputWell, "SurfaceRaisedColor")
            .Brush(Material.InputEdge, Mix.None)
            // A field keeps a boundary: a 1 px underline in the input edge colour (inset, so it takes no room).
            .Shadow(Material.InputShadow, new Shade(0, -1, 0, 0, Mix.Of("InputBorderColor"), Inset: true))
            .Shadow(Material.PanelShadow)
            .Radiuses(panel: 8, xl: 8, lg: 6, md: 6, sm: 4);
    }
}
