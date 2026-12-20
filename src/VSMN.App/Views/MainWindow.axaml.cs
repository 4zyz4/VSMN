using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using VSMN.App.ViewModels;
using VSMN.Core.Models;

namespace VSMN.App.Views;

public partial class MainWindow : Window
{
    private Border? _dropHighlight;
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <summary>Lets the next close request go through (tray "退出" or app shutdown).</summary>
    public void PrepareForExit() => _allowClose = true;

    /// <summary>Brings the window back from the notification area and focuses it.</summary>
    public void ShowFromTray()
    {
        if (_allowClose) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        // Windows can refuse SetForegroundWindow for a process that was not
        // started by the user gesture (tray click / second launch). Toggling
        // Topmost briefly brings the restored window to the front reliably.
        Topmost = true;
        Topmost = false;
        Activate();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _allowClose) return;

        // Windows shutdown/logoff and application shutdown must be able to
        // close the window; only an ordinary close (X button, Alt+F4) hides
        // the window to the notification area and keeps VSMN running.
        if (e.CloseReason != WindowCloseReason.WindowClosing) return;

        e.Cancel = true;
        Hide();
        (DataContext as MainViewModel)?.NotifyHiddenToTray();
    }

    // Avalonia 12 starts an OLE drag from the original PointerPressedEventArgs;
    // the platform waits for the movement threshold before showing the ghost.
    private async void OnChannelCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not ChannelCardViewModel card) return;
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
        // The volume slider lives inside the draggable card; dragging its thumb
        // or clicking its track must not start a channel drag.
        if (IsInsideSlider(e.Source)) return;

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(card.DragPayload));
        try
        {
            await DragDrop.DoDragDropAsync(e, transfer, DragDropEffects.Link);
        }
        catch
        {
            // A drag interrupted by window deactivation or a device change is harmless.
        }
        finally
        {
            ClearHighlight();
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var text = e.DataTransfer.TryGetText();
        if (!ChannelDragPayload.TryDecode(text, out _))
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var target = FindDropTarget(e.Source);
        if (!ReferenceEquals(target, _dropHighlight))
        {
            ClearHighlight();
            if (target != null)
            {
                _dropHighlight = target;
                target.Classes.Add("drop");
            }
        }

        e.DragEffects = target != null ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        // Moving between children of the same node also raises DragLeave;
        // the next DragOver restores the highlight immediately.
        ClearHighlight();
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var target = FindDropTarget(e.Source);
        var text = e.DataTransfer.TryGetText();
        ClearHighlight();

        if (target?.DataContext is VirtualChannelViewModel channel &&
            ChannelDragPayload.TryDecode(text, out var payload) && payload != null &&
            DataContext is MainViewModel viewModel)
        {
            viewModel.AssignRoute(channel.Index, payload);
        }
        e.Handled = true;
    }

    private void ClearHighlight()
    {
        if (_dropHighlight == null) return;
        _dropHighlight.Classes.Remove("drop");
        _dropHighlight = null;
    }

    private static Border? FindDropTarget(object? source)
    {
        var visual = source as Visual;
        while (visual != null)
        {
            if (visual is Border border && border.Classes.Contains("vnode"))
                return border;
            visual = visual.GetVisualParent();
        }
        return null;
    }

    private static bool IsInsideSlider(object? source)
    {
        var visual = source as Visual;
        while (visual != null)
        {
            if (visual is Slider) return true;
            visual = visual.GetVisualParent();
        }
        return false;
    }

    private async void OnCopyUrlClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || string.IsNullOrEmpty(viewModel.Url)) return;
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard != null)
            {
                await clipboard.SetTextAsync(viewModel.Url);
                viewModel.NotifyUrlCopied();
            }
        }
        catch
        {
            // Clipboard can be locked by another process; ignore and leave the label unchanged.
        }
    }
}
