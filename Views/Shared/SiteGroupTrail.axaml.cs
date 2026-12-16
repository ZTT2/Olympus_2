using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The path to the site group that a list of sites shows; a click goes up to that level.</summary>
public partial class SiteGroupTrail : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<SiteGroupCrumb>?> CrumbsProperty =
        AvaloniaProperty.Register<SiteGroupTrail, IReadOnlyList<SiteGroupCrumb>?>(nameof(Crumbs));

    public SiteGroupTrail() => InitializeComponent();

    public IReadOnlyList<SiteGroupCrumb>? Crumbs { get => GetValue(CrumbsProperty); set => SetValue(CrumbsProperty, value); }
}
