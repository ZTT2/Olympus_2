using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Views;

/// <summary>
/// The compact band at the top of a page with one site open: a back button to the site list, the site photo, a
/// switcher slot, the address and key facts, then slots for the page's summary and actions. It binds only to its own
/// properties, so the Equipment Manager and the Client Report Viewer can both use it; content put in the slots keeps
/// the page's DataContext.
/// </summary>
public partial class SiteBand : UserControl
{
    public static readonly StyledProperty<IImage?> PhotoProperty =
        AvaloniaProperty.Register<SiteBand, IImage?>(nameof(Photo));

    public static readonly StyledProperty<string?> AddressProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(Address));

    public static readonly StyledProperty<string?> ParentFacilityProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(ParentFacility));

    public static readonly StyledProperty<string?> ShortcodeProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(Shortcode));

    public static readonly StyledProperty<string?> TestStatusProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(TestStatus));

    public static readonly StyledProperty<string?> PrimaryPhysicistProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(PrimaryPhysicist));

    /// <summary>Goes back to the site list; the back button is hidden when this is null.</summary>
    public static readonly StyledProperty<ICommand?> BackCommandProperty =
        AvaloniaProperty.Register<SiteBand, ICommand?>(nameof(BackCommand));

    /// <summary>The control that shows the site's name and changes site (a combo box of sites).</summary>
    public static readonly StyledProperty<object?> SwitcherProperty =
        AvaloniaProperty.Register<SiteBand, object?>(nameof(Switcher));

    /// <summary>The page's summary of the site (unit counts, point of contact).</summary>
    public static readonly StyledProperty<object?> SummaryProperty =
        AvaloniaProperty.Register<SiteBand, object?>(nameof(Summary));

    /// <summary>The page's actions on the site.</summary>
    public static readonly StyledProperty<object?> ActionsProperty =
        AvaloniaProperty.Register<SiteBand, object?>(nameof(Actions));

    public SiteBand()
    {
        InitializeComponent();
    }

    public IImage? Photo { get => GetValue(PhotoProperty); set => SetValue(PhotoProperty, value); }
    public string? Address { get => GetValue(AddressProperty); set => SetValue(AddressProperty, value); }
    public string? ParentFacility { get => GetValue(ParentFacilityProperty); set => SetValue(ParentFacilityProperty, value); }
    public string? Shortcode { get => GetValue(ShortcodeProperty); set => SetValue(ShortcodeProperty, value); }
    public string? TestStatus { get => GetValue(TestStatusProperty); set => SetValue(TestStatusProperty, value); }
    public string? PrimaryPhysicist { get => GetValue(PrimaryPhysicistProperty); set => SetValue(PrimaryPhysicistProperty, value); }
    public ICommand? BackCommand { get => GetValue(BackCommandProperty); set => SetValue(BackCommandProperty, value); }
    public object? Switcher { get => GetValue(SwitcherProperty); set => SetValue(SwitcherProperty, value); }
    public object? Summary { get => GetValue(SummaryProperty); set => SetValue(SummaryProperty, value); }
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }
}
