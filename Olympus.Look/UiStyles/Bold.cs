namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Bold: every panel and control has a hard edge in the text colour and a hard offset shadow (the accent under
///     panels, the text colour under buttons). Loud on purpose; the opposite of the calm default.
/// </summary>
public sealed class Bold : StyleRecipe
{
    public override string Name => "Bold";
    public override string Description => "Hard edges and hard offset shadows in the accent. Loud on purpose.";

    public override string Sheet => "avares://Olympus.Look/Styles/StyleSheets/Bold.axaml";

    protected override void Define(StyleMaterials m, bool light)
    {
        var ink = Mix.Of("ForegroundColor");
        var accent = Mix.Of("AccentColor");
        var heavy = new Shade(0, 0, 0, 1, ink);

        m.Brush(Material.PanelEdge, ink)
            .Brush(Material.InsetEdge, ink)
            .Brush(Material.Divider, ink.A(0.5))
            .Brush(Material.HeaderSurface, accent.A(0.22))
            .Brush(Material.GroupRow, ink.A(0.12))
            .Brush(Material.RowHover, ink.A(0.10))
            .Brush(Material.MenuHover, accent.A(0.30))
            .Brush(Material.RowSelected, accent.A(0.30))
            .Brush(Material.SidebarCurrent, accent.A(0.30))
            .Brush(Material.ButtonFace, "CardBackgroundColor")
            .Brush(Material.ButtonEdge, ink)
            .Brush(Material.InputWell, "CardBackgroundColor")
            .Brush(Material.InputEdge, ink)
            .Shadow(Material.SurfaceShadow, heavy, new Shade(6, 6, 0, 0, accent))
            .Shadow(Material.PanelShadow, heavy, new Shade(6, 6, 0, 0, accent))
            .Shadow(Material.ControlShadow, new Shade(3, 3, 0, 0, ink))
            .Shadow(Material.InputShadow, new Shade(0, 0, 0, 1, ink, Inset: true))
            .Shadow(Material.DialogShadow, heavy, new Shade(8, 8, 0, 0, accent))
            .Radiuses(panel: 4, xl: 4, lg: 4, md: 4, sm: 3);
    }
}
