using Avalonia;
using Avalonia.Controls;
using VSMN.App.ViewModels;

namespace VSMN.App.Controls;

/// <summary>ItemsPanel for the virtual stage: arranges each generated item
/// container at the coordinates carried by its VirtualChannelViewModel. This
/// keeps positioning independent of XAML attached-property binding.</summary>
public sealed class VirtualStagePanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(VirtualChannelViewModel.StageWidth, VirtualChannelViewModel.StageHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            if (child is Control control && control.DataContext is VirtualChannelViewModel channel)
            {
                var width = double.IsFinite(control.DesiredSize.Width) && control.DesiredSize.Width > 0
                    ? control.DesiredSize.Width : VirtualChannelViewModel.NodeWidth;
                var height = double.IsFinite(control.DesiredSize.Height) && control.DesiredSize.Height > 0
                    ? control.DesiredSize.Height : VirtualChannelViewModel.NodeHeight;
                control.Arrange(new Rect(channel.StageLeft, channel.StageTop, width, height));
            }
            else
            {
                child.Arrange(new Rect(0, 0, 0, 0));
            }
        }
        return new Size(VirtualChannelViewModel.StageWidth, VirtualChannelViewModel.StageHeight);
    }
}
