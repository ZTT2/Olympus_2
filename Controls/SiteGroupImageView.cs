using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// The picture of a site group beside its name (D378), in a square of <see cref="Size"/>, its proportions kept. The content is what the place shows
/// for a group without a picture (the group symbol, initials, or nothing); it is there as if this control were not. A light plate behind the
/// picture keeps a dark logo without a background readable in a dark theme. Decoration: a screen reader reads the name only.
/// </summary>
public sealed class SiteGroupImageView : Panel
{
    public static readonly StyledProperty<string?> GroupKeyProperty = AvaloniaProperty.Register<SiteGroupImageView, string?>(nameof(GroupKey));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<SiteGroupImageView, double>(nameof(Size), 16);

    /// <summary>In a list: while any group has a picture, the place stays free in the lines without one, so the names stay in one column.</summary>
    public static readonly StyledProperty<bool> KeepsPlaceProperty = AvaloniaProperty.Register<SiteGroupImageView, bool>(nameof(KeepsPlace));

    /// <summary>A picture that is not kept yet (the dialog's preview); it shows in place of the group's own.</summary>
    public static readonly StyledProperty<Bitmap?> PreviewProperty = AvaloniaProperty.Register<SiteGroupImageView, Bitmap?>(nameof(Preview));

    private Border? _plate;
    private Image? _image;

    static SiteGroupImageView()
    {
        foreach (var property in new AvaloniaProperty[] { GroupKeyProperty, SizeProperty, KeepsPlaceProperty, PreviewProperty })
            property.Changed.AddClassHandler<SiteGroupImageView>((view, _) => view.Update());
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<SiteGroupImageView>(AccessibilityView.Raw);
    }

    public string? GroupKey { get => GetValue(GroupKeyProperty); set => SetValue(GroupKeyProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public bool KeepsPlace { get => GetValue(KeepsPlaceProperty); set => SetValue(KeepsPlaceProperty, value); }
    public Bitmap? Preview { get => GetValue(PreviewProperty); set => SetValue(PreviewProperty, value); }

    /// <summary>True while a picture shows.</summary>
    public bool HasPicture => _image?.Source is not null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SiteGroupImageCache.Changed += Update;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        SiteGroupImageCache.Changed -= Update;
        if (_image is not null) _image.Source = null;   // the cache may release it while this is away
        base.OnDetachedFromVisualTree(e);
    }

    private void Update()
    {
        if (VisualRoot is null) return;
        var picture = Preview ?? SiteGroupImageCache.Of(GroupKey);
        if (picture is not null && _plate is null) AddPlate();
        if (_image is not null && _plate is not null)
        {
            _image.Source = picture;
            _plate.IsVisible = picture is not null;
            if (picture is not null)
            {
                // The plate takes the picture's own shape, so a wide logo has no empty bands.
                var scale = Math.Min(Size / picture.PixelSize.Width, Size / picture.PixelSize.Height);
                _plate.Classes.Set("Large", Size >= 48);
                (_image.Width, _image.Height) = (picture.PixelSize.Width * scale, picture.PixelSize.Height * scale);
            }
        }

        foreach (var normal in Children.Where(c => !ReferenceEquals(c, _plate))) normal.IsVisible = picture is null;
        var takesPlace = picture is not null || (KeepsPlace && SiteGroupImageCache.HasAny);
        (MinWidth, MinHeight) = takesPlace ? (Size, picture is not null ? Size : 0) : (0, 0);
        IsVisible = takesPlace || Children.Any(c => !ReferenceEquals(c, _plate));
    }

    private void AddPlate()
    {
        _image = new Image { Stretch = Stretch.Uniform, [AutomationProperties.AccessibilityViewProperty] = AccessibilityView.Raw };
        RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.MediumQuality);   // with mipmaps: 256 pixels down to 16 stay clean
        _plate = new Border { Child = _image, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _plate.Classes.Add("SiteGroupPlate");
        Children.Add(_plate);
    }
}
