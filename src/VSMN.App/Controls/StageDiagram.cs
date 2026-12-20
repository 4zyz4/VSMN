using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using VSMN.App.ViewModels;

namespace VSMN.App.Controls;

/// <summary>Draws the room outline, listener rings and the spoke from the
/// listener to every virtual channel node. Nodes themselves are XAML controls
/// layered on top by the ItemsControl so they can act as drop targets.</summary>
public sealed class StageDiagram : Control
{
    public static readonly StyledProperty<IEnumerable?> ChannelsProperty =
        AvaloniaProperty.Register<StageDiagram, IEnumerable?>(nameof(Channels));

    private static readonly IBrush LineBrush = new SolidColorBrush(Color.FromRgb(42, 49, 54));
    private static readonly IBrush GridBrush = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255));
    private static readonly IBrush FrameBrush = new SolidColorBrush(Color.FromRgb(58, 66, 72));
    private static readonly IBrush RingBrush = new SolidColorBrush(Color.FromArgb(60, 110, 120, 128));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.FromRgb(244, 237, 23));
    private static readonly IPen GridPen = new Pen(GridBrush, 1);
    private static readonly IPen RoomPen = new Pen(LineBrush, 1);
    private static readonly IPen FramePen = new Pen(FrameBrush, 2);
    private static readonly IPen RingPen = new Pen(RingBrush, 1, new DashStyle([3, 6], 0));
    private static readonly IPen AxisPen = new Pen(new SolidColorBrush(Color.FromArgb(36, 110, 120, 128)), 1);
    private static readonly IPen IdleLinkPen = new Pen(LineBrush, 1, new DashStyle([4, 5], 0));
    private static readonly IPen LiveLinkPen = new Pen(AccentBrush, 1.6);

    public IEnumerable? Channels
    {
        get => GetValue(ChannelsProperty);
        set => SetValue(ChannelsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChannelsProperty)
        {
            Unsubscribe(change.GetOldValue<IEnumerable?>());
            Subscribe(change.GetNewValue<IEnumerable?>());
            InvalidateVisual();
        }
    }

    private void Subscribe(IEnumerable? collection)
    {
        if (collection is INotifyCollectionChanged notify)
            notify.CollectionChanged += OnCollectionChanged;
        if (collection == null) return;
        foreach (var item in collection)
            if (item is INotifyPropertyChanged propertyChanged)
                propertyChanged.PropertyChanged += OnItemPropertyChanged;
    }

    private void Unsubscribe(IEnumerable? collection)
    {
        if (collection is INotifyCollectionChanged notify)
            notify.CollectionChanged -= OnCollectionChanged;
        if (collection == null) return;
        foreach (var item in collection)
            if (item is INotifyPropertyChanged propertyChanged)
                propertyChanged.PropertyChanged -= OnItemPropertyChanged;
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
        {
            foreach (var item in e.OldItems)
                if (item is INotifyPropertyChanged propertyChanged)
                    propertyChanged.PropertyChanged -= OnItemPropertyChanged;
        }
        if (e.NewItems != null)
        {
            foreach (var item in e.NewItems)
                if (item is INotifyPropertyChanged propertyChanged)
                    propertyChanged.PropertyChanged += OnItemPropertyChanged;
        }
        InvalidateVisual();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VirtualChannelViewModel.HasRoute) or nameof(VirtualChannelViewModel.StageCenterX)
            or nameof(VirtualChannelViewModel.StageCenterY))
            InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var w = VirtualChannelViewModel.StageWidth;
        var h = VirtualChannelViewModel.StageHeight;
        var room = new Rect(14, 14, w - 28, h - 28);

        // Faint planning grid inside the room.
        for (double x = room.Left + 46; x < room.Right; x += 46)
            context.DrawLine(GridPen, new Point(x, room.Top), new Point(x, room.Bottom));
        for (double y = room.Top + 46; y < room.Bottom; y += 46)
            context.DrawLine(GridPen, new Point(room.Left, y), new Point(room.Right, y));

        context.DrawRectangle(null, RoomPen, room);

        // Corner brackets.
        const double tick = 18;
        context.DrawLine(FramePen, new Point(room.Left, room.Top + tick), new Point(room.Left, room.Top));
        context.DrawLine(FramePen, new Point(room.Left, room.Top), new Point(room.Left + tick, room.Top));
        context.DrawLine(FramePen, new Point(room.Right - tick, room.Top), new Point(room.Right, room.Top));
        context.DrawLine(FramePen, new Point(room.Right, room.Top), new Point(room.Right, room.Top + tick));
        context.DrawLine(FramePen, new Point(room.Left, room.Bottom - tick), new Point(room.Left, room.Bottom));
        context.DrawLine(FramePen, new Point(room.Left, room.Bottom), new Point(room.Left + tick, room.Bottom));
        context.DrawLine(FramePen, new Point(room.Right - tick, room.Bottom), new Point(room.Right, room.Bottom));
        context.DrawLine(FramePen, new Point(room.Right, room.Bottom), new Point(room.Right, room.Bottom - tick));

        // Listener axis + dashed rings.
        var lx = VirtualChannelViewModel.ListenerX;
        var ly = VirtualChannelViewModel.ListenerY;
        context.DrawLine(AxisPen, new Point(room.Left, ly), new Point(room.Right, ly));
        context.DrawLine(AxisPen, new Point(lx, room.Top), new Point(lx, room.Bottom));
        context.DrawEllipse(null, RingPen, new Point(lx, ly), 46, 46);
        context.DrawEllipse(null, RingPen, new Point(lx, ly), 86, 86);

        if (Channels == null) return;
        foreach (var item in Channels)
        {
            if (item is not VirtualChannelViewModel channel) continue;
            var target = new Point(channel.StageCenterX, channel.StageCenterY);
            if (channel.HasRoute)
            {
                context.DrawLine(LiveLinkPen, new Point(lx, ly), target);
                // Small waypoint diamond to make an active route readable at a glance.
                var mx = lx + (target.X - lx) * 0.42;
                var my = ly + (target.Y - ly) * 0.42;
                var diamond = new StreamGeometry();
                using (var geo = diamond.Open())
                {
                    geo.BeginFigure(new Point(mx, my - 4), true);
                    geo.LineTo(new Point(mx + 4, my));
                    geo.LineTo(new Point(mx, my + 4));
                    geo.LineTo(new Point(mx - 4, my));
                    geo.EndFigure(true);
                }
                context.DrawGeometry(AccentBrush, null, diamond);
            }
            else
            {
                context.DrawLine(IdleLinkPen, new Point(lx, ly), target);
            }
        }
    }
}
