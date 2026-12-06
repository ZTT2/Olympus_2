using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using ReportStyle = Olympus_2.Services.Reporting.Blocks.ReportStyle;
using RenderOptions = Olympus_2.Services.Reporting.RenderOptions;
using Olympus_2.ViewModels;
using PictureRegion = Olympus_2.Services.Reporting.ReportRenderer.PictureRegion;

namespace Olympus_2.Controls;

/// <summary>The block canvas's ghost drop on the paper (D289): the dragged block's real picture, shown faintly where it would land.</summary>
public partial class BlockCanvas
{
    /// <summary>
    /// While a block or palette entry is dragged over the paper, its real picture is shown faintly where it would land, at the width
    /// of the list under the pointer.
    /// </summary>
    private void ShowGhost(DropFound found, BlockDragItem item)
    {
        if (!_paper || _drawContext is not { } context || Host is not { } host || !BoundsIn(found.List.Container, out var area))
        {
            HideGhost();
            return;
        }

        var key = item.BlockId ?? item.PaletteEntry ?? "";
        if (!string.Equals(_ghostFor, key, StringComparison.Ordinal))
        {
            _ghostFor = key;
            _ghostBlock = null;
            if (item.BlockId is { } id)
                _ghostBlock = ReportContextBuilder.AllBlocks(host.Layout).FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal));
            else if (item.PaletteEntry is { } entry)
            {
                var edit = BlockPresets.Insert(host.Layout, entry, found.Target);
                if (edit.Ok && edit.BlockId is { } added)
                    _ghostBlock = ReportContextBuilder.AllBlocks(edit.Layout).FirstOrDefault(b => string.Equals(b.Id, added, StringComparison.Ordinal));
            }
        }
        if (_ghostBlock is not { } block || block.Type == "pageBreak")
        {
            HideGhost();
            return;
        }

        var scale = Math.Max(area.Width / Math.Max(found.List.Container.Bounds.Width, 1), 0.01);
        var widthPoints = Math.Round(found.List.Container.Bounds.Width / _k);
        var region = found.Target.Region switch
        {
            BlockTarget.Header => PictureRegion.Header,
            BlockTarget.Footer => PictureRegion.Footer,
            _ => PictureRegion.Body,
        };
        if (Picture(block, context, region, widthPoints) is not { Image: { } image } picture)
        {
            HideGhost();
            return;
        }

        if (_ghostFrame is null)
        {
            _ghostFrame = new Border { ClipToBounds = true, Opacity = GhostOpacity, IsHitTestVisible = false, Child = _ghost };
            _ghostFrame.Classes.Add(GhostClass);
            _overlay.Children.Add(_ghostFrame);
        }
        _ghost.Source = image;
        _ghost.Width = area.Width;
        _ghost.Height = picture.HeightPoints * _k * scale;
        _ghostFrame.Width = area.Width;
        _ghostFrame.Height = Math.Min(_ghost.Height, GhostMaxHeight);
        Canvas.SetLeft(_ghostFrame, Canvas.GetLeft(_dropLine));
        Canvas.SetTop(_ghostFrame, Canvas.GetTop(_dropLine) + _dropLine.Height + 2);
        _ghostFrame.IsVisible = true;
    }

    private void HideGhost()
    {
        if (_ghostFrame is not null) _ghostFrame.IsVisible = false;
    }

    private void EndGhost()
    {
        HideGhost();
        _ghostFor = null;
        _ghostBlock = null;
    }

    private void OnScrollerBoundsChanged()
    {
        if (_paper && View == CanvasView.Spread && Math.Abs(_scroller.Bounds.Width - _lastSpreadWidth) > 24) OnPictureReady();
    }
}
