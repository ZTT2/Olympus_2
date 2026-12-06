using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Details tab of a unit: photo, make and model, the unit's facts in a wrapping grid (so they never clip at the
/// larger text sizes) and its notes. It binds only to <see cref="Details"/> and <see cref="Photo"/>, so the Equipment
/// Manager and the Client Report Viewer can both use it.
/// </summary>
public partial class UnitDetailsCard : UserControl
{
    public static readonly StyledProperty<SelectedUnitDetails?> DetailsProperty =
        AvaloniaProperty.Register<UnitDetailsCard, SelectedUnitDetails?>(nameof(Details));

    public static readonly StyledProperty<IImage?> PhotoProperty =
        AvaloniaProperty.Register<UnitDetailsCard, IImage?>(nameof(Photo));

    /// <summary>Shows the make, model and modality above the facts (default); false under a header that names the unit.</summary>
    public static readonly StyledProperty<bool> ShowTitleProperty =
        AvaloniaProperty.Register<UnitDetailsCard, bool>(nameof(ShowTitle), defaultValue: true);

    /// <summary>The Expand button's command (the details in a large dialog); no button without one.</summary>
    public static readonly StyledProperty<System.Windows.Input.ICommand?> ExpandCommandProperty =
        AvaloniaProperty.Register<UnitDetailsCard, System.Windows.Input.ICommand?>(nameof(ExpandCommand));

    public System.Windows.Input.ICommand? ExpandCommand { get => GetValue(ExpandCommandProperty); set => SetValue(ExpandCommandProperty, value); }

    public UnitDetailsCard()
    {
        InitializeComponent();
    }

    /// <summary>What to show about the unit; null shows dashes.</summary>
    public SelectedUnitDetails? Details { get => GetValue(DetailsProperty); set => SetValue(DetailsProperty, value); }

    /// <summary>The unit photo; null shows a placeholder icon.</summary>
    public IImage? Photo { get => GetValue(PhotoProperty); set => SetValue(PhotoProperty, value); }

    /// <summary>Whether the make, model and modality are shown above the facts.</summary>
    public bool ShowTitle { get => GetValue(ShowTitleProperty); set => SetValue(ShowTitleProperty, value); }
}
