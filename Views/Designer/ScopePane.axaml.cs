using Avalonia.Controls;
using Avalonia.Data.Converters;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>Override layers of the draft editor: layer picker, resolved tests list tinted by origin, the comparison with the base test and the test form with base values.</summary>
public partial class ScopePane : UserControl
{
    /// <summary>True for the origin of a test set by a make layer (tints its row).</summary>
    public static readonly FuncValueConverter<string?, bool> IsMakeOrigin = new(o => o == ResolvedOrigin.Make);

    /// <summary>True for the origin of a test set by a model layer (tints its row).</summary>
    public static readonly FuncValueConverter<string?, bool> IsModelOrigin = new(o => o == ResolvedOrigin.Model);

    /// <summary>The display name of an origin: "Base", "Make layer" or "Model layer".</summary>
    public static readonly FuncValueConverter<string?, string> OriginText = new(o => ScopeViewModel.OriginLabel(o));

    /// <summary>The StatusPill tone of an origin: Warn for a model layer, Info for a make layer, Neutral for base.</summary>
    public static readonly FuncValueConverter<string?, string> OriginTone = new(o => o switch
    {
        ResolvedOrigin.Model => "Warn",
        ResolvedOrigin.Make => "Info",
        _ => "Neutral"
    });

    /// <summary>The model of a layer for a list row: the model, or "All models" for a make layer.</summary>
    public static readonly FuncValueConverter<string?, string> ModelText = new(m => string.IsNullOrWhiteSpace(m) ? "All models" : m);

    /// <summary>The kind badge of a layer: "Make layer" without a model, "Model layer" with one.</summary>
    public static readonly FuncValueConverter<string?, string> LayerKindText = new(m => string.IsNullOrWhiteSpace(m) ? "Make layer" : "Model layer");

    /// <summary>Creates the pane.</summary>
    public ScopePane()
    {
        InitializeComponent();
    }
}
