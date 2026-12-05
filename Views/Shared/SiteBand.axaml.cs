using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Views;

/// <summary>
/// The compact band at the top of a page with one site open: a back button to the site list, the site photo, a
/// switcher slot, a label/value block (Address, Contact, Facility, Phone), slots for the page's summary and actions,
/// and a Site details button (shortcode, site test status, primary physicist and the page's <see cref="Details"/>).
/// It binds only to its own properties, so several pages can use it; content put in the slots keeps the page's
/// DataContext.
/// </summary>
public partial class SiteBand : UserControl
{
    public static readonly StyledProperty<IImage?> PhotoProperty =
        AvaloniaProperty.Register<SiteBand, IImage?>(nameof(Photo));

    public static readonly StyledProperty<string?> AddressProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(Address));

    /// <summary>The site's primary contact (name, and how many others).</summary>
    public static readonly StyledProperty<string?> ContactProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(Contact));

    /// <summary>The contact's tooltip (role, email).</summary>
    public static readonly StyledProperty<string?> ContactTipProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(ContactTip));

    /// <summary>The primary contact's phone.</summary>
    public static readonly StyledProperty<string?> PhoneProperty =
        AvaloniaProperty.Register<SiteBand, string?>(nameof(Phone));

    /// <summary>The page's own details, shown in the Site details flyout under the site's facts.</summary>
    public static readonly StyledProperty<object?> DetailsProperty =
        AvaloniaProperty.Register<SiteBand, object?>(nameof(Details));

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
        // The Site details flyout opens in a popup, where $parent cannot reach this band: its facts bind to the band
        // itself, and the page's Details content keeps the page's DataContext.
        DetailsPanel.DataContext = this;
        DetailsHost.DataContext = DataContext;
    }

    /// <summary>
    /// Below this band width (logical px) the label/value block moves to a second row across the band: beside the photo, the
    /// switcher and the page's action buttons it had no room left on a small screen at the minimum UI scale.
    /// </summary>
    internal const double StackBelowWidth = 1700;

    private bool? _stacked;

    /// <summary>True for a band width that puts the label/value block on its own row.</summary>
    internal static bool IsStackedWidth(double width) => width > 0 && width < StackBelowWidth;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var stacked = IsStackedWidth(e.NewSize.Width);
        if (_stacked == stacked) return;
        _stacked = stacked;
        BandLayout.RowDefinitions = RowDefinitions.Parse(stacked ? "Auto,Auto" : "Auto");
        Grid.SetRow(FactsGrid, stacked ? 1 : 0);
        Grid.SetColumn(FactsGrid, stacked ? 0 : 3);
        Grid.SetColumnSpan(FactsGrid, stacked ? 7 : 1);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (DetailsHost is null) return;   // before InitializeComponent
        if (change.Property == DataContextProperty)
        {
            DetailsHost.DataContext = DataContext;
        }
        else if (change.Property == DetailsProperty)
        {
            DetailsHost.Content = Details;
            DetailsHost.IsVisible = Details is not null;
        }
    }

    public IImage? Photo { get => GetValue(PhotoProperty); set => SetValue(PhotoProperty, value); }
    public string? Address { get => GetValue(AddressProperty); set => SetValue(AddressProperty, value); }
    public string? Contact { get => GetValue(ContactProperty); set => SetValue(ContactProperty, value); }
    public string? ContactTip { get => GetValue(ContactTipProperty); set => SetValue(ContactTipProperty, value); }
    public string? Phone { get => GetValue(PhoneProperty); set => SetValue(PhoneProperty, value); }
    public object? Details { get => GetValue(DetailsProperty); set => SetValue(DetailsProperty, value); }
    public string? ParentFacility { get => GetValue(ParentFacilityProperty); set => SetValue(ParentFacilityProperty, value); }
    public string? Shortcode { get => GetValue(ShortcodeProperty); set => SetValue(ShortcodeProperty, value); }
    public string? TestStatus { get => GetValue(TestStatusProperty); set => SetValue(TestStatusProperty, value); }
    public string? PrimaryPhysicist { get => GetValue(PrimaryPhysicistProperty); set => SetValue(PrimaryPhysicistProperty, value); }
    public ICommand? BackCommand { get => GetValue(BackCommandProperty); set => SetValue(BackCommandProperty, value); }
    public object? Switcher { get => GetValue(SwitcherProperty); set => SetValue(SwitcherProperty, value); }
    public object? Summary { get => GetValue(SummaryProperty); set => SetValue(SummaryProperty, value); }
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }
}
