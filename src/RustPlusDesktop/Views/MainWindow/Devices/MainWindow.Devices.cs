using RustPlusDesk.Helpers;
using RustPlusDesk.Models;
using RustPlusDesk.Services.Data;
using RustPlusDesk.Services.Devices;
using RustPlusDesk.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using StorageSnap = RustPlusDesk.Models.StorageSnapshot;
using WpfUi = Wpf.Ui.Controls;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    // =========================================================
    // API Backpressure Tracker
    // Incremented on consecutive poll failures, decremented on success.
    // Low-priority polls (shops, storage) skip their tick while active.
    // =========================================================
    private int _apiConsecutiveTimeouts = 0;
    private const int ApiPressureThreshold = 5;
    private bool IsApiUnderPressure => _apiConsecutiveTimeouts >= ApiPressureThreshold;

    private void OnApiPollSuccess()
    {
        if (_apiConsecutiveTimeouts > 0)
        {
            _apiConsecutiveTimeouts = 0;
            AppendLog("[pressure] API pressure relieved.");
        }
    }

    private void OnApiPollTimeout()
    {
        _apiConsecutiveTimeouts = Math.Min(10, _apiConsecutiveTimeouts + 1);
        if (_apiConsecutiveTimeouts == ApiPressureThreshold)
            AppendLog("[pressure] API under pressure – low-priority polls paused.");
    }
    // =========================================================

private void ListDevices_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_vm != null)
        {
            _vm.SelectedDevice = e.NewValue as SmartDevice;
        }
    }

    private Point _dragStartPoint;
    private TreeViewItem? _draggedItemContainer;
    private SmartDevice? _draggedDevice;
    private TreeViewItem? _dropVisualItemContainer;
    private Popup? _dragPreviewPopup;
    private FrameworkElement? _dragPreviewSource;
    private double _dragPreviewSourceOpacity = 1;
    private bool _isDeviceDragInProgress;

    private void TreeViewItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject depObj)
        {
            var parentBorder = FindParentBorderByName(depObj, "IconBorder");
            if (parentBorder != null)
            {
                // Let the click pass to the IconBorder's handler but do not initiate drag/drop
                return;
            }
        }

        _dragStartPoint = e.GetPosition(null);
        if (sender is TreeViewItem tvi)
        {
            _draggedItemContainer = tvi;
            _draggedDevice = tvi.Header as SmartDevice ?? tvi.DataContext as SmartDevice;
            // Allow event to continue for selection
        }
    }

    private Border? FindParentBorderByName(DependencyObject child, string name)
    {
        if (child == null) return null;
        if (child is Border border && border.Name == name) return border;
        try
        {
            var parent = VisualTreeHelper.GetParent(child);
            return parent != null ? FindParentBorderByName(parent, name) : null;
        }
        catch
        {
            return null;
        }
    }

    private void TreeViewItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && !_isDeviceDragInProgress && _draggedItemContainer != null && _draggedDevice != null)
        {
            Point currentPosition = e.GetPosition(null);
            if (Math.Abs(currentPosition.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(currentPosition.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                var dragContainer = _draggedItemContainer;
                var dragDevice = _draggedDevice;
                if (dragContainer == null || dragDevice == null)
                {
                    return;
                }

                try
                {
                    _isDeviceDragInProgress = true;
                    ShowDragPreview(dragContainer);
                    dragContainer.GiveFeedback += TreeViewItem_GiveFeedback;
                    dragContainer.QueryContinueDrag += TreeViewItem_QueryContinueDrag;
                    DragDrop.DoDragDrop(dragContainer, dragDevice, DragDropEffects.Move);
                }
                finally
                {
                    dragContainer.QueryContinueDrag -= TreeViewItem_QueryContinueDrag;
                    dragContainer.GiveFeedback -= TreeViewItem_GiveFeedback;
                    HideDragPreview();
                    ClearDropVisual();
                    _isDeviceDragInProgress = false;
                    _draggedDevice = null;
                    _draggedItemContainer = null;
                }
            }
        }
    }

    private void TreeViewItem_QueryContinueDrag(object sender, QueryContinueDragEventArgs e)
    {
        if ((e.KeyStates & DragDropKeyStates.RightMouseButton) == DragDropKeyStates.RightMouseButton)
        {
            e.Action = DragAction.Cancel;
            e.Handled = true;
        }
    }

    private void TreeViewItem_GiveFeedback(object sender, GiveFeedbackEventArgs e)
    {
        UpdateDragPreviewPosition();
        e.UseDefaultCursors = true;
        e.Handled = false;
    }

    private void TreeViewItem_DragEnter(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(SmartDevice)))
        {
            e.Effects = DragDropEffects.None;
            ClearDropVisual();
        }
        else if (sender is TreeViewItem item)
        {
            UpdateDropVisual(item, e);
        }
        e.Handled = true;
    }

    private void TreeViewItem_DragOver(object sender, DragEventArgs e)
    {
        if (sender is TreeViewItem item && e.Data.GetDataPresent(typeof(SmartDevice)))
        {
            UpdateDropVisual(item, e);
            e.Effects = DragDropEffects.Move;
        }
        else
        {
            e.Effects = DragDropEffects.None;
            ClearDropVisual();
        }

        e.Handled = true;
    }

    private void TreeViewItem_DragLeave(object sender, DragEventArgs e)
    {
        if (ReferenceEquals(sender, _dropVisualItemContainer))
        {
            ClearDropVisual();
        }

        e.Handled = true;
    }

    private void TreeViewItem_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearDropVisual();

        if (_draggedDevice == null || !e.Data.GetDataPresent(typeof(SmartDevice)))
            return;

        var targetContainer = sender as TreeViewItem;
        if (targetContainer == null) return;

        var targetDevice = targetContainer.Header as SmartDevice ?? targetContainer.DataContext as SmartDevice;
        if (targetDevice == null || ReferenceEquals(_draggedDevice, targetDevice))
            return;

        if (IsDescendant(_draggedDevice, targetDevice))
            return;

        if (_vm.Selected?.Devices == null) return;

        Point dropPosition = e.GetPosition(targetContainer);
        double containerHeight = targetContainer.ActualHeight;

        bool dropInto = dropPosition.Y > (containerHeight * 0.25) && dropPosition.Y < (containerHeight * 0.75);

        RemoveDeviceFromHierarchy(_vm.Selected.Devices, _draggedDevice);

        if (dropInto)
        {
            if (!targetDevice.IsGroup)
            {
                var newGroup = new SmartDevice
                {
                    EntityId = GenerateGroupId(),
                    Kind = "Group",
                    IsGroup = true,
                    Alias = "Group " + (_vm.Selected.Devices.Count(d => d.IsGroup) + 1),
                    Children = new System.Collections.ObjectModel.ObservableCollection<SmartDevice>(),
                    IsExpanded = true
                };

                var parentLevel = FindParentCollection(_vm.Selected.Devices, targetDevice) ?? _vm.Selected.Devices;
                int idx = parentLevel.IndexOf(targetDevice);
                if (idx >= 0)
                {
                    parentLevel.Insert(idx, newGroup);
                    parentLevel.Remove(targetDevice);
                }
                else
                {
                    _vm.Selected.Devices.Add(newGroup);
                }

                newGroup.Children.Add(targetDevice);
                newGroup.Children.Add(_draggedDevice);
            }
            else
            {
                if (targetDevice.Children == null)
                    targetDevice.Children = new System.Collections.ObjectModel.ObservableCollection<SmartDevice>();

                targetDevice.Children.Add(_draggedDevice);
                targetDevice.IsExpanded = true;
            }
        }
        else
        {
            bool insertBefore = dropPosition.Y <= (containerHeight * 0.25);
            var parentCol = FindParentCollection(_vm.Selected.Devices, targetDevice);
            if (parentCol != null)
            {
                int index = parentCol.IndexOf(targetDevice);
                if (!insertBefore) index++;
                
                if (index >= parentCol.Count)
                    parentCol.Add(_draggedDevice);
                else
                    parentCol.Insert(index, _draggedDevice);
            }
            else
            {
                _vm.Selected.Devices.Add(_draggedDevice);
            }
        }

        CleanupEmptyGroups(_vm.Selected.Devices);
        _vm.Selected.NotifySmartSwitchesChanged();
        _vm?.Save();
        _draggedDevice = null;
        _draggedItemContainer = null;
    }

    private void UpdateDropVisual(TreeViewItem targetContainer, DragEventArgs e)
    {
        if (_draggedDevice == null)
        {
            ClearDropVisual();
            return;
        }

        var targetDevice = targetContainer.Header as SmartDevice ?? targetContainer.DataContext as SmartDevice;
        if (targetDevice == null ||
            ReferenceEquals(_draggedDevice, targetDevice) ||
            IsDescendant(_draggedDevice, targetDevice))
        {
            e.Effects = DragDropEffects.None;
            ClearDropVisual();
            return;
        }

        if (!ReferenceEquals(_dropVisualItemContainer, targetContainer))
        {
            ClearDropVisual();
            _dropVisualItemContainer = targetContainer;
        }

        targetContainer.Tag = GetDropVisualState(targetContainer, e);
    }

    private static string GetDropVisualState(TreeViewItem targetContainer, DragEventArgs e)
    {
        var position = e.GetPosition(targetContainer);
        var height = Math.Max(1, targetContainer.ActualHeight);

        if (position.Y <= height * 0.25)
        {
            return "DropBefore";
        }

        if (position.Y >= height * 0.75)
        {
            return "DropAfter";
        }

        return "DropInto";
    }

    private void ClearDropVisual()
    {
        if (_dropVisualItemContainer != null)
        {
            _dropVisualItemContainer.Tag = null;
            _dropVisualItemContainer = null;
        }
    }

    private void ShowDragPreview(TreeViewItem item)
    {
        var rowCard = FindVisualChildByName<FrameworkElement>(item, "DeviceRowCard");
        if (rowCard == null || rowCard.ActualWidth <= 0 || rowCard.ActualHeight <= 0)
        {
            return;
        }

        _dragPreviewSource = rowCard;
        _dragPreviewSourceOpacity = rowCard.Opacity;
        rowCard.Opacity = 0.38;

        var previewCard = new Border
        {
            Width = rowCard.ActualWidth,
            Height = rowCard.ActualHeight,
            Background = new VisualBrush(rowCard),
            CornerRadius = new CornerRadius(10),
            Opacity = 0.86,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 0,
                Opacity = 0.55,
                Color = Color.FromRgb(0, 0, 0)
            }
        };

        var hint = new Border
        {
            Margin = new Thickness(0, 6, 0, 0),
            Padding = new Thickness(8, 4, 8, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Color.FromArgb(230, 11, 15, 20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "Right-click or Esc to cancel",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 160, 179))
            }
        };

        var preview = new StackPanel
        {
            IsHitTestVisible = false
        };
        preview.Children.Add(previewCard);
        preview.Children.Add(hint);

        _dragPreviewPopup = new Popup
        {
            AllowsTransparency = true,
            IsHitTestVisible = false,
            Placement = PlacementMode.AbsolutePoint,
            Child = preview
        };

        UpdateDragPreviewPosition();
        _dragPreviewPopup.IsOpen = true;
    }

    private void UpdateDragPreviewPosition()
    {
        if (_dragPreviewPopup == null || !TryGetCursorPosition(out var screenPoint))
        {
            return;
        }

        _dragPreviewPopup.HorizontalOffset = screenPoint.X + 14;
        _dragPreviewPopup.VerticalOffset = screenPoint.Y + 12;
    }

    private void HideDragPreview()
    {
        if (_dragPreviewSource != null)
        {
            _dragPreviewSource.Opacity = _dragPreviewSourceOpacity;
            _dragPreviewSource = null;
        }

        if (_dragPreviewPopup != null)
        {
            _dragPreviewPopup.IsOpen = false;
            _dragPreviewPopup.Child = null;
            _dragPreviewPopup = null;
        }
    }

    private bool TryGetCursorPosition(out Point point)
    {
        point = default;

        if (!GetCursorPos(out var nativePoint))
        {
            return false;
        }

        point = new Point(nativePoint.X, nativePoint.Y);
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget != null)
        {
            point = source.CompositionTarget.TransformFromDevice.Transform(point);
        }

        return true;
    }

    private static T? FindVisualChildByName<T>(DependencyObject parent, string name)
        where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T element && element.Name == name)
            {
                return element;
            }

            var match = FindVisualChildByName<T>(child, name);
            if (match != null)
            {
                return match;
            }
        }

        return null;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private bool IsDescendant(SmartDevice potentialParent, SmartDevice potentialChild)
    {
        if (potentialParent.Children == null) return false;
        if (potentialParent.Children.Contains(potentialChild)) return true;
        foreach (var child in potentialParent.Children)
        {
            if (child.IsGroup && IsDescendant(child, potentialChild))
                return true;
        }
        return false;
    }

    private bool RemoveDeviceFromHierarchy(System.Collections.ObjectModel.ObservableCollection<SmartDevice> col, SmartDevice toRemove)
    {
        if (col == null) return false;
        if (col.Remove(toRemove)) return true;
        foreach (var dev in col)
        {
            if (dev.IsGroup && dev.Children != null)
            {
                if (RemoveDeviceFromHierarchy(dev.Children, toRemove)) return true;
            }
        }
        return false;
    }

    private System.Collections.ObjectModel.ObservableCollection<SmartDevice>? FindParentCollection(System.Collections.ObjectModel.ObservableCollection<SmartDevice> col, SmartDevice target)
    {
        if (col == null) return null;
        if (col.Contains(target)) return col;
        foreach (var dev in col)
        {
            if (dev.IsGroup && dev.Children != null)
            {
                var found = FindParentCollection(dev.Children, target);
                if (found != null) return found;
            }
        }
        return null;
    }

    private void CleanupEmptyGroups(System.Collections.ObjectModel.ObservableCollection<SmartDevice> col)
    {
        if (col == null) return;
        for (int i = col.Count - 1; i >= 0; i--)
        {
            var dev = col[i];
            if (dev.IsGroup)
            {
                if (dev.Children != null)
                {
                    CleanupEmptyGroups(dev.Children);
                }

                if (dev.Children == null || dev.Children.Count == 0)
                {
                    col.RemoveAt(i);
                }
            }
        }
    }

    private uint GenerateGroupId()
    {
        var rng = new Random();
        uint highBit = 0x80000000;
        uint randomBits = (uint)rng.Next(1, int.MaxValue);
        return highBit | randomBits;
    }

    private readonly DeviceGroupToggle _deviceGroupToggle = new();

    private async void GroupToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SmartDevice { IsGroup: true } group } || _vm.Selected is not { } profile)
            return;

        var client = _rust;
        var connection = _connectionPollingCts.Token;
        int selectionVersion = _mapSelectionVersion;
        var groupName = group.PureName;
        bool IsCurrent() => !connection.IsCancellationRequested && selectionVersion == _mapSelectionVersion
            && ReferenceEquals(_vm.Selected, profile) && ReferenceEquals(_rust, client)
            && profile.IsConnected && !_isDeletingServer;

        bool IsBusy(SmartDevice device)
        {
            if (_logicEngineRunningAction || _deviceAutomationRunningAction) return true;
            lock (_toggleBusy)
                return _toggleBusy.TryGetValue(device.EntityId, out var since) && DateTime.UtcNow - since <= ToggleBusyTTL;
        }

        bool sentPrevious = false;
        async Task<bool> TryToggleAsync(SmartDevice device, bool on)
        {
            // Keep commands serial and give the companion API breathing room after each attempt.
            if (sentPrevious) await Task.Delay(800, connection);
            if (!IsCurrent() || device.IsMissing || device.IsToggleBusy || device.IsRelayPending || IsBusy(device)) return false;
            if (!TryMarkToggleBusy(device.EntityId)) return false;
            sentPrevious = true;
            try
            {
                device.IsToggleBusy = true;
                AppendLog($"[group/toggle] Sending {(on ? "ON" : "OFF")} to #{device.EntityId} ({device.Name})...");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(connection);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                // A teammate's device waits for them, which a five-second timeout would cut short.
                if (device.IsRelayed) await SwitchRelayedDeviceAsync(device, on, connection);
                else await client.ToggleSmartSwitchAsync(device.EntityId, on, timeout.Token);
                return true;
            }
            finally
            {
                // A connection reset clears the shared busy table; don't remove a new server's lock.
                if (!connection.IsCancellationRequested) UnmarkToggleBusy(device.EntityId);
                device.IsToggleBusy = false;
                if (IsCurrent()) VerifyToggleSoon(device);
            }
        }

        try
        {
            var result = await _deviceGroupToggle.RunAsync(group, IsBusy, TryToggleAsync, IsCurrent,
                onFailure: (device, error) => AppendLog($"[group/toggle] #{device.EntityId} failed: {error.Message}"));
            if (result == null) return; // A second click on this group does not start another batch.

            var message = result is { Changed: 0, Unchanged: 0, Skipped: 0, Failed: 0, Interrupted: 0 }
                ? string.Format(Loc.Text("DeviceGroupToggleEmpty", "{0} has no smart switches."), groupName)
                : string.Format(Loc.Text("DeviceGroupToggleSummary", "{0}: {1} changed, {2} already set, {3} skipped (missing or busy), {4} failed."),
                    groupName, result.Changed, result.Unchanged, result.Skipped, result.Failed);
            if (result.Interrupted > 0)
                message += " " + string.Format(Loc.Text("DeviceGroupToggleInterrupted",
                    "{0} not completed because the server connection changed or was unavailable."), result.Interrupted);
            AppendLog($"[group/toggle] {message}");
            var appearance = result.Failed > 0 || result.Skipped > 0 || result.Interrupted > 0
                ? WpfUi.ControlAppearance.Caution : WpfUi.ControlAppearance.Info;
            ShowInfoSnackbar(Properties.Resources.DevicesTab, message, appearance);
        }
        catch (Exception ex)
        {
            AppendLog($"[group/toggle] Error: {ex.Message}");
            ShowInfoSnackbar(Properties.Resources.DevicesTab,
                string.Format(Loc.Text("DeviceGroupToggleFailed", "Could not toggle {0}."), groupName),
                WpfUi.ControlAppearance.Caution);
        }
    }

    private List<SmartDevice> GetSwitchesRecursive(IEnumerable<SmartDevice> devices) =>
        DeviceGroupToggle.GetSwitches(devices).ToList();

    private SmartDevice? FindDeviceById(IEnumerable<SmartDevice>? devices, uint id)
    {
        if (devices == null) return null;
        foreach (var d in devices)
        {
            if (d.EntityId == id) return d;
            if (d.IsGroup && d.Children != null)
            {
                var found = FindDeviceById(d.Children, id);
                if (found != null) return found;
            }
        }
        return null;
    }

    private async void BtnDeleteDevice_Click(object sender, RoutedEventArgs e)
    {
        var dev = ListDevices.SelectedItem as SmartDevice ?? _vm?.SelectedDevice;
        if (dev != null)
        {
            await DeleteSingleDeviceAsync(dev);
        }
        else if (_vm?.Selected?.HasMissingDevices == true)
        {
            await DeleteAllMissingDevicesAsync();
        }
    }

    private async void BtnDeleteAllMissingDevices_Click(object sender, RoutedEventArgs e)
    {
        await DeleteAllMissingDevicesAsync();
    }

    private async void Device_DeleteMissing_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is SmartDevice dev)
        {
            await DeleteSingleDeviceAsync(dev);
        }
        else if (ListDevices.SelectedItem is SmartDevice selectedDev)
        {
            await DeleteSingleDeviceAsync(selectedDev);
        }
        else if (_vm?.SelectedDevice is SmartDevice vmDev)
        {
            await DeleteSingleDeviceAsync(vmDev);
        }
    }

    private async void ListDevices_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            var dev = ListDevices.SelectedItem as SmartDevice ?? _vm?.SelectedDevice;
            if (dev != null)
            {
                e.Handled = true;
                await DeleteSingleDeviceAsync(dev);
            }
        }
    }

    private async void Device_DeleteAllMissing_Click(object sender, RoutedEventArgs e)
    {
        await DeleteAllMissingDevicesAsync();
    }

    private void ListDevicesContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu)
        {
            bool hasMissing = _vm?.Selected?.HasMissingDevices == true;
            foreach (var mi in menu.Items.OfType<MenuItem>())
            {
                if (mi.Name == "MenuListDeleteAllMissing")
                {
                    mi.Visibility = hasMissing ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            if (!hasMissing)
            {
                menu.IsOpen = false;
            }
        }
    }

    private static List<SmartDevice> CollectMissingDevices(IEnumerable<SmartDevice> source)
    {
        var list = new List<SmartDevice>();
        foreach (var d in source)
        {
            if (d.IsMissing) list.Add(d);
            if (d.Children != null && d.Children.Count > 0)
            {
                list.AddRange(CollectMissingDevices(d.Children));
            }
        }
        return list;
    }

    /// <summary>
    /// A yes/no question in the app's Fluent style, owned by and centred on the main window.
    /// Returns true only for the primary button.
    /// </summary>
    private async Task<bool> ConfirmFluentAsync(string title, string message, string primaryText, string closeText)
    {
        var box = new WpfUi.MessageBox
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            PrimaryButtonText = primaryText,
            CloseButtonText = closeText,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        return await box.ShowDialogAsync() == WpfUi.MessageBoxResult.Primary;
    }

    private async Task DeleteSingleDeviceAsync(SmartDevice dev)
    {
        if (_vm.Selected?.Devices == null || dev == null) return;

        if (!dev.IsMissing)
        {
            string msg = dev.IsGroup
                ? $"Are you sure you want to delete '{dev.PureName}' and all its grouped devices?"
                : $"Are you sure you want to delete '{dev.PureName}' (#{dev.EntityId})?\n\nThis device is still active and responding.";

            if (!await ConfirmFluentAsync("Delete Device", msg, "Delete", "Cancel")) return;
        }

        // Facepunch's notification history and the cloud both still list it; without this
        // the next launch's pairing sync puts it straight back.
        _vm.Selected.MarkDeviceRemoved(dev);
        RemoveDeviceAndChildrenFromHotkeys(dev);
        RemoveDeviceFromHierarchy(_vm.Selected.Devices, dev);
        RemoveOwnedOilRigRulesForDevice(dev);
        CleanupEmptyGroups(_vm.Selected.Devices);

        if (_vm.SelectedDevice == dev)
        {
            _vm.SelectedDevice = null;
        }

        _vm.Selected.SyncChatCommands();
        _vm.Selected.NotifyFlatDevicesChanged();
        _vm.Selected.NotifyMissingDevicesChanged();
        _vm.NotifyDevicesChanged();
        _vm.Save();
        AppendLog($"Device #{dev.EntityId} removed.");

        SaveOwnOverlayToJson();

        if (TrackingService.CloudSyncEnabled && Services.Cloud.CloudAuth.IsCloudAvailable)
        {
            try
            {
                await UploadDevicesSnapshotForCurrentServerAsync(explicitWipe: true);
                AppendLog("[dev/sync] Pushed updated device list to cloud.");
            }
            catch (Exception ex)
            {
                AppendLog("[dev/sync] Error: " + ex.Message);
            }
        }
    }

    private async Task DeleteAllMissingDevicesAsync()
    {
        if (_vm.Selected?.Devices == null) return;

        var missing = CollectMissingDevices(_vm.Selected.Devices);
        if (missing.Count == 0) return;

        if (!await ConfirmFluentAsync(
                "Delete Missing Devices",
                $"Are you sure you want to delete {missing.Count} missing device(s) from '{_vm.Selected.Name}'?",
                "Delete",
                "Cancel")) return;

        foreach (var dev in missing)
        {
            _vm.Selected.MarkDeviceRemoved(dev);
            RemoveDeviceAndChildrenFromHotkeys(dev);
            RemoveDeviceFromHierarchy(_vm.Selected.Devices, dev);
            RemoveOwnedOilRigRulesForDevice(dev);
        }
        CleanupEmptyGroups(_vm.Selected.Devices);

        _vm.Selected.SyncChatCommands();
        _vm.Selected.NotifyFlatDevicesChanged();
        _vm.Selected.NotifyMissingDevicesChanged();
        _vm.NotifyDevicesChanged();
        _vm.Save();
        AppendLog($"Deleted {missing.Count} missing device(s) from {_vm.Selected.Name}.");

        SaveOwnOverlayToJson();

        if (TrackingService.CloudSyncEnabled && Services.Cloud.CloudAuth.IsCloudAvailable)
        {
            try
            {
                await UploadDevicesSnapshotForCurrentServerAsync(explicitWipe: true);
                AppendLog("[dev/sync] Pushed updated device list to cloud.");
            }
            catch (Exception ex)
            {
                AppendLog("[dev/sync] Error: " + ex.Message);
            }
        }

        ShowInfoSnackbar("Devices", $"Removed {missing.Count} missing device(s).", WpfUi.ControlAppearance.Success);
    }

    private void RemoveDeviceAndChildrenFromHotkeys(SmartDevice dev)
    {
        var map = MapForCurrentServer();
        if (map == null) return;
        
        bool changed = false;

        void RemoveRecursive(SmartDevice d)
        {
            foreach (var list in map.Values)
            {
                if (list.Remove(d.EntityId)) changed = true;
            }
            if (d.Children != null)
            {
                foreach (var child in d.Children) RemoveRecursive(child);
            }
        }

        RemoveRecursive(dev);
        if (changed) SaveHotkeys();
    }

    private void OnSelectAlarmAudioFileClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi) return;

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Audio Files|*.mp3;*.wav|All Files|*.*"
        };

        if (dlg.ShowDialog() != true) return;

        if (mi.Tag is SmartDevice dev)
        {
            dev.AudioFilePath = dlg.FileName;
            _vm.Save();
            AppendLog($"Selected audio for #{dev.EntityId}: {dlg.SafeFileName}");
        }
        else if (Equals(mi.Tag, "GenericAlarm"))
        {
            TrackingService.GenericAlarmAudioFilePath = dlg.FileName;
            AppendLog($"Selected generic alarm audio: {dlg.SafeFileName}");
        }
    }

    private void OnResetAlarmAudioFileClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is SmartDevice dev)
        {
            dev.AudioFilePath = null;
            _vm.Save();
            AppendLog($"Reset audio to default for #{dev.EntityId}");
        }
        else if (sender is MenuItem generic && Equals(generic.Tag, "GenericAlarm"))
        {
            TrackingService.GenericAlarmAudioFilePath = string.Empty;
            AppendLog("Reset generic alarm audio to default");
        }
    }

    private System.Windows.Media.MediaPlayer? _alarmPlayer;
    private System.Windows.Media.MediaPlayer? _loopPlayer;
    private bool _isLooping;

    public void StopLoopPlayer()
    {
        Dispatcher.Invoke(() =>
        {
            if (_loopPlayer != null && _isLooping)
            {
                _isLooping = false;
                _loopPlayer.Stop();
                AppendLog($"[audio] Stopped looping audio.");
            }
        });
    }

    public void StopAlarmPlayer()
    {
        Dispatcher.Invoke(() =>
        {
            if (_alarmPlayer != null)
            {
                _alarmPlayer.Stop();
                AppendLog($"[audio] Stopped standard alarm audio.");
            }
        });
    }

    private void PlayAlarmAudio(SmartDevice? dev)
    {
        // Wenn ein Gerät erkannt wurde, prüfen wir seine individuellen Audio-Einstellungen.
        // Wenn kein Gerät erkannt wurde, verwenden wir den generischen benutzerdefinierten oder Standard-Sound.
        if (dev != null && !dev.AudioEnabled) return;

        try
        {
            string baseDir = System.IO.Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            string audioFile = "";

            if (dev != null && !string.IsNullOrWhiteSpace(dev.AudioFilePath))
            {
                audioFile = dev.AudioFilePath!;
            }
            else if (dev == null && !string.IsNullOrWhiteSpace(TrackingService.GenericAlarmAudioFilePath))
            {
                audioFile = TrackingService.GenericAlarmAudioFilePath;
            }
            else
            {
                // Standard-Pfad unter Assets
                audioFile = System.IO.Path.Combine(baseDir, "Assets", "icons", "rust-c4.mp3");
                if (!System.IO.File.Exists(audioFile))
                {
                    // Fallback für alte Ordnerstruktur
                    audioFile = System.IO.Path.Combine(baseDir, "icons", "rust-c4.mp3");
                }
            }

            if (System.IO.File.Exists(audioFile))
            {
                var fullPath = System.IO.Path.GetFullPath(audioFile);
                Dispatcher.Invoke(() =>
                {
                    bool useLoopPlayer = dev != null && dev.AudioLoopEnabled;

                    if (useLoopPlayer)
                    {
                        if (_loopPlayer == null)
                        {
                            _loopPlayer = new System.Windows.Media.MediaPlayer();
                            _loopPlayer.MediaFailed += (s, e) => AppendLog($"[audio] Loop Media Failed: {e.ErrorException?.Message}");
                            _loopPlayer.MediaEnded += (s, e) => {
                                if (_isLooping && _loopPlayer != null)
                                {
                                    _loopPlayer.Position = TimeSpan.Zero;
                                    _loopPlayer.Play();
                                }
                            };
                        }

                        _loopPlayer.Stop(); // Stoppen, falls noch etwas läuft
                        _loopPlayer.Open(new Uri(fullPath, UriKind.Absolute));
                        _loopPlayer.Volume = 1.0;
                        _isLooping = true;
                        _loopPlayer.Play(); // Starten
                        
                        AppendLog($"[audio] Looping: {fullPath}");
                    }
                    else
                    {
                        if (_alarmPlayer == null)
                        {
                            _alarmPlayer = new System.Windows.Media.MediaPlayer();
                            _alarmPlayer.MediaFailed += (s, e) => AppendLog($"[audio] Media Failed: {e.ErrorException?.Message}");
                        }

                        _alarmPlayer.Stop(); // Stoppen, falls noch etwas läuft
                        _alarmPlayer.Open(new Uri(fullPath, UriKind.Absolute));
                        _alarmPlayer.Volume = 1.0;
                        _alarmPlayer.Play(); // Starten
                        
                        AppendLog($"[audio] Playing: {fullPath}");
                    }
                });
            }
            else
            {
                AppendLog($"[audio] File not found: {audioFile}");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[audio] Error playing alarm audio: {ex.Message}");
        }
    }

private async void DeviceToggle_Click(object sender, RoutedEventArgs e)
    {
        lock (_toggleBusy)
        {
            foreach (var id in _toggleBusy.Where(kv => DateTime.UtcNow - kv.Value > ToggleBusyTTL).Select(kv => kv.Key).ToList())
                _toggleBusy.Remove(id);
        }
        if ((sender as ToggleButton)?.DataContext is not SmartDevice d) return;
        if (!await EnsureConnectedAsync()) { ((ToggleButton)sender).IsChecked = d.IsOn; return; }

        var desired = ((ToggleButton)sender).IsChecked == true;
        try
        {
            await SwitchDeviceAsync(d, desired);
            // Verify holst du dir ja schon – zur Sicherheit:
            d.IsOn = desired;
        }
        catch (Exception ex)
        {
            AppendLog("Control error: " + ex.Message);
            ((ToggleButton)sender).IsChecked = d.IsOn; // UI zurücksetzen
        }
    }


    private bool _suppressToggleHandler;
    private async void DeviceToggle_Checked(object sender, RoutedEventArgs e)
        => await HandleDeviceToggleAsync(sender, true);

    private async void DeviceToggle_Unchecked(object sender, RoutedEventArgs e)
        => await HandleDeviceToggleAsync(sender, false);

    // 1) Toggle-Handler bleibt so – ohne Refresh-Aufruf
    private static bool LooksLikeNotConnected(Exception ex)
    {
        var s = ex.Message?.ToLowerInvariant() ?? "";
        return ex is WebSocketException
            || ex is IOException
            || s.Contains("nicht verbunden")
            || s.Contains("not connected")
            || s.Contains("websocket")
            || s.Contains("closed")
            || s.Contains("aborted");
    }

    private async Task HandleDeviceToggleAsync(object sender, bool on, bool ignoreGlobalBusy = false)
    {
        if (_suppressToggleHandler) return;
        if ((sender as FrameworkElement)?.DataContext is not SmartDevice dev) return;
        if (!string.Equals(dev.Kind, "SmartSwitch", StringComparison.OrdinalIgnoreCase)) return;

        if (dev.IsRelayed && dev.IsRelayPending)
        {
            AppendLog($"[relay] #{dev.EntityId} is still waiting for {dev.RelayOwnerName}.");
            RevertRelayedToggle(dev, on);
            return;
        }

        // The switch is bound two-way, so the click has already set dev.IsOn. A click that is
        // not sent must take that back, or the list shows a state the server never got.
        if (_logicEngineRunningAction)
        {
            AppendLog("[LogicEngine] Manual toggle blocked: Logic Engine is executing an action.");
            RevertSkippedToggle(dev, on);
            return;
        }

        if (_deviceAutomationRunningAction)
        {
            AppendLog("[DeviceAutomation] Manual toggle blocked while an automation action is running.");
            RevertSkippedToggle(dev, on);
            return;
        }

        if (!ignoreGlobalBusy && _globalToggleBusy)
        {
            RevertSkippedToggle(dev, on);
            return;
        }
        if (!TryMarkToggleBusy(dev.EntityId))
        {
            AppendLog($"(skip) Toggle #{dev.EntityId} already in progress");
            RevertSkippedToggle(dev, on);
            return;
        }

        if (!ignoreGlobalBusy)
        {
            _globalToggleBusy = true;
        }

        dev.IsToggleBusy = true;
        int attempts = 0;
        bool success = false;
        bool isFake = dev.IsFakeSandbox || (_vm?.Selected?.IsFakeSandbox == true);
        try
        {
            if (isFake)
            {
                dev.IsOn = on;
                _vm?.Save();
                AppendLog($"[DEV] Simulated switch #{dev.EntityId} ({dev.PureName}) -> {(on ? "ON" : "OFF")}");
                return;
            }

            // Paired by a teammate: the server only answers them, so they switch it.
            if (dev.IsRelayed)
            {
                // The answer can take a while; other switches must not wait for it.
                if (!ignoreGlobalBusy) _globalToggleBusy = false;
                try
                {
                    await SwitchRelayedDeviceAsync(dev, on);
                    success = true;
                }
                catch (DeviceRelayException ex)
                {
                    AppendLog($"[relay] #{dev.EntityId} not switched ({ex.Reason}): {ex.Message}");
                    ShowInfoSnackbar(Loc.Text("DeviceRelayTitle", "Cloud devices from team"), ex.Message, WpfUi.ControlAppearance.Caution);
                    RevertRelayedToggle(dev, on);
                }
                catch (Exception ex)
                {
                    AppendLog($"[relay] #{dev.EntityId} not switched: {ex.Message}");
                    RevertRelayedToggle(dev, on);
                }
                return;
            }

            if (!await EnsureConnectedAsync())
            {
                RevertSkippedToggle(dev, on);
                return;
            }

            if ((DateTime.UtcNow - _lastPairingPingAt).TotalMilliseconds < 1200)
            {
                AppendLog("Pairing ping just arrived – delaying toggle 1.2s …");
                await Task.Delay(1200);
            }

            AppendLog($"Sending {(on ? "ON" : "OFF")} to #{dev.EntityId} …");

            const int maxAttempts = 3;

            while (attempts < maxAttempts && !success)
            {
                attempts++;
                try
                {
                    // Shorter timeout (5s) for toggling to avoid clogging the queue
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await _rust.ToggleSmartSwitchAsync(dev.EntityId, on, cts.Token);
                    success = true;
                }
                catch (Exception ex)
                {
                    if (attempts >= maxAttempts)
                    {
                        AppendLog($"Device #{dev.EntityId}: Switching failed after {attempts} attempts – {ex.Message}");
                        dev.IsMissing = true;
                        // The verify below probes the device and restores the real state.
                    }
                    else
                    {
                        // More breathing room between retries (2s)
                        AppendLog($"Device #{dev.EntityId}: Toggle attempt {attempts} failed, retrying in 2s …");
                        await Task.Delay(2000);
                        if (!await EnsureConnectedAsync()) break;
                    }
                }
            }
        }
        finally
        {
            // REMOVED: Aggressive RefreshDeviceStateAsync probe.
            // If success is false, dev.IsMissing was already set in the catch block.
            // We don't want to flood the API with more probes if the toggle already failed.
            
            UnmarkToggleBusy(dev.EntityId);
            dev.IsToggleBusy = false;

            // Release global lock after a small cooldown to prevent spamming different switches
            if (!ignoreGlobalBusy)
            {
                _ = Task.Delay(500).ContinueWith(_ => _globalToggleBusy = false);
            }

            if (!isFake)
            {
                VerifyToggleSoon(dev);
            }
        }
    }

    // Set just before a click or key on a list switch flips it. Code that sets IsOn (Logic
    // Engine, automations, chat commands) flips the bound switch too, and must not be undone.
    private (uint id, DateTime at) _userToggleIntent;

    private void DeviceToggle_PreviewMouseDown(object sender, MouseButtonEventArgs e) => MarkUserToggleIntent(sender);

    private void DeviceToggle_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter) MarkUserToggleIntent(sender);
    }

    private void MarkUserToggleIntent(object sender)
    {
        if ((sender as FrameworkElement)?.DataContext is SmartDevice dev)
            _userToggleIntent = (dev.EntityId, DateTime.UtcNow);
    }

    private bool IsUserToggle(SmartDevice dev) =>
        _userToggleIntent.id == dev.EntityId && DateTime.UtcNow - _userToggleIntent.at < TimeSpan.FromSeconds(2);

    /// <summary>
    /// Undo a click on a relayed switch that did not happen. Unlike a skipped toggle this is
    /// long after the click, so it does not wait for the user's intent to be recent.
    /// </summary>
    private void RevertRelayedToggle(SmartDevice dev, bool clicked)
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if (dev.IsOn != clicked) return;
            _suppressToggleHandler = true;
            dev.IsOn = !clicked;
            _suppressToggleHandler = false;
        });
    }

    private void RevertSkippedToggle(SmartDevice dev, bool clicked)
    {
        VerifyToggleSoon(dev);
        if (!IsUserToggle(dev)) return;

        // Deferred, because WPF is still inside the binding update that set the clicked value.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if (dev.IsOn != clicked) return;
            _suppressToggleHandler = true;
            dev.IsOn = !clicked;
            _suppressToggleHandler = false;
        });
    }

    private static readonly TimeSpan ToggleVerifyDelay = TimeSpan.FromMilliseconds(1500);
    private readonly Dictionary<uint, CancellationTokenSource> _toggleVerify = new();
    private readonly SemaphoreSlim _toggleVerifyGate = new(1, 1);

    /// <summary>
    /// Asks the server for the switch's real state once the clicking has stopped. A burst of
    /// clicks can leave the list out of step with the game, and an unchanged switch sends no
    /// broadcast that would put it right, so only a probe can. Each click restarts the wait,
    /// so a burst costs one request.
    /// </summary>
    private void VerifyToggleSoon(SmartDevice dev)
    {
        // Asking the server about a teammate's device only spends the rate limit on not_found.
        if (dev.IsRelayed) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => VerifyToggleSoon(dev));
            return;
        }
        var id = dev.EntityId;
        var cts = new CancellationTokenSource();
        if (_toggleVerify.Remove(id, out var previous)) previous.Cancel();
        _toggleVerify[id] = cts;
        var profile = _vm.Selected;
        var connection = _connectionPollingCts.Token;

        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                while (true)
                {
                    await Task.Delay(ToggleVerifyDelay, cts.Token);
                    if (!dev.IsToggleBusy) break;
                }
                if (connection.IsCancellationRequested || !ReferenceEquals(_vm.Selected, profile)) return;
                if (profile?.IsConnected != true) return;

                // A group hotkey verifies every switch it touched; one probe at a time keeps
                // that inside Rust+'s rate limit.
                EntityProbeResult r;
                await _toggleVerifyGate.WaitAsync(cts.Token);
                try { r = await ProbeWithRetryAsync(id, log: false, maxAttempts: 1); }
                finally
                {
                    _ = Task.Delay(400).ContinueWith(_ => _toggleVerifyGate.Release());
                }
                if (cts.IsCancellationRequested || dev.IsToggleBusy || !r.Exists || r.IsOn is not bool actual) return;

                dev.IsMissing = false;
                dev.LastPolledAt = DateTime.UtcNow;
                if (dev.IsOn == actual) return;

                AppendLog($"[verify] #{id} is {(actual ? "ON" : "OFF")} in game; list corrected.");
                _suppressToggleHandler = true;
                dev.IsOn = actual;
                _suppressToggleHandler = false;
                _vm.NotifyDevicesChanged();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { AppendLog($"[verify] #{id} probe failed: {ex.Message}"); }
            finally
            {
                if (_toggleVerify.TryGetValue(id, out var current) && current == cts) _toggleVerify.Remove(id);
                cts.Dispose();
            }
        });
    }

    private bool _globalToggleBusy = false;
    private readonly Dictionary<uint, StorageSnap> _storageCache = new();

    private void CacheStorage(uint id, StorageSnap? snap)
    {
        if (snap == null) return;
        _storageCache[id] = snap;
    }

    private bool TryGetCachedStorage(uint id, out StorageSnap? snap)
        => _storageCache.TryGetValue(id, out snap);
    private async Task<EntityProbeResult> ProbeWithRetryAsync(uint entityId, bool log = true, int maxAttempts = 3)
    {
        int attempts = 0;
        int max = Math.Max(1, maxAttempts);
        while (attempts < max)
        {
            attempts++;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
                var r = await _rust.ProbeEntityAsync(entityId, cts.Token);
                if (r.Exists) return r;

                // If the probe returned successfully but the entity doesn't exist, stop retrying.
                if (!r.Exists) break;

                if (attempts < max) await Task.Delay(500);
            }
            catch (Exception ex)
            {
                if (attempts >= max) throw;
                if (log) AppendLog($"[probe] #{entityId} attempt {attempts} failed: {ex.Message} – retrying …");
                await Task.Delay(1000);
                await EnsureConnectedAsync();
            }
        }
        return new EntityProbeResult(false, null, null);
    }

    private async Task RefreshDeviceStateAsync(SmartDevice dev, bool log = true, bool forcePull = false, int maxRetries = 3)
    {
        if (_rust is not RustPlusClientReal real) return;

        // Skip refreshing if it's a Group, because Groups don't exist on the Rust server
        if (dev.IsGroup) return;
        // Paired by a teammate: the server answers not_found to this player by design, which
        // would mark it missing and cost a request each time.
        if (dev.IsRelayed) return;

        if (RustPlusClientReal.IsStorageDevice(dev))
        {
            try
            {
                // (1) Cache → UI
                if (real.TryGetCachedStorage(dev.EntityId, out var cached) && cached != null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        var uiSnap = new StorageSnapshot
                        {
                            // Rust+ reports vanilla upkeep; a modded server's real cost scales it.
                            UpkeepSeconds = _vm?.Selected?.ScaleUpkeep(cached.UpkeepSeconds) ?? cached.UpkeepSeconds,
                            IsToolCupboard = cached.IsToolCupboard,
                            SnapshotUtc = cached.SnapshotUtc
                        };
                        foreach (var it in cached.Items)
                            uiSnap.Items.Add(it);

                        dev.Storage = uiSnap;
                    });
                }
                else
                {
                    dev.Storage ??= new StorageSnapshot();
                }

                // (2) einmalig subscriben
                try
                {
                    await real.EnsureSubOnceAsync(dev.EntityId);
                }
                catch (Exception subEx)
                {
                    if (log) AppendLog($"[stor/sub] #{dev.EntityId} failed: {subEx.Message}");
                }

                // (3) bei forcePull denselben Weg wie Refresh nutzen
                // OPTIMIERUNG: Wenn wir bereits Daten haben, verzichten wir beim normalen Refresh auf den Probe.
                // Storage Monitore sind eventbasiert; ein Probe triggert oft unnötige Ratelimits.
                bool shouldProbe = forcePull || dev.Storage == null || dev.Storage.ItemsCount == 0;
                
                if (shouldProbe)
                {
                    try
                    {
                        var rStor = await ProbeWithRetryAsync(dev.EntityId, log);
                        if (rStor.Exists)
                        {
                            dev.IsMissing = false;
                            dev.LastPolledAt = DateTime.UtcNow;
                        }
                        else
                        {
                            // Wenn der Probe fehlschlägt, wir aber bereits valide Daten haben, 
                            // gehen wir von einem ratelimit aus und grauen NICHT aus.
                            if (dev.Storage != null && dev.Storage.ItemsCount > 0)
                            {
                                if (log) AppendLog($"#{dev.EntityId}: probe failed, but keeping existing data (ratelimit?).");
                            }
                            else
                            {
                                dev.IsMissing = true;
                                if (log) AppendLog($"#{dev.EntityId}: not reachable / demoted");
                            }
                        }
                    }
                    catch (Exception pullEx)
                    {
                        if (dev.Storage == null || dev.Storage.ItemsCount == 0)
                            dev.IsMissing = true;
                        if (log) AppendLog($"[stor/poll] #{dev.EntityId} probe EX: {pullEx.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                dev.Storage ??= new StorageSnapshot();
                dev.IsMissing = true;
                if (log) AppendLog($"[stor/refresh] #{dev.EntityId} EX: {ex.Message}");
            }
            return; // WICHTIG: Nach Storage-Spezialbehandlung nicht in den generischen Block laufen
        }

        // ===== Generisch (SmartAlarm & Co.) =====
        try
        {
            var r = await ProbeWithRetryAsync(dev.EntityId, log, maxRetries);

            // Kind nur setzen, wenn noch keines bekannt ist – nie ein bestehendes Kind überschreiben.
            // Verhindert, dass ein SmartSwitch durch eine verzögerte/falsche Probe-Antwort
            // zu einem SmartAlarm oder anderem Typ degradiert wird.
            if (!string.IsNullOrWhiteSpace(r.Kind) && string.IsNullOrWhiteSpace(dev.Kind))
            {
                dev.Kind = r.Kind;
            }

            dev.IsMissing = !r.Exists;
            if (r.Exists) dev.LastPolledAt = DateTime.UtcNow;

            _suppressToggleHandler = true;
            if ((dev.Kind ?? r.Kind)?.Equals("SmartAlarm", StringComparison.OrdinalIgnoreCase) == true)
            {
                // Alarmstatus nie aus Probe übernehmen – immer false lassen
                dev.IsOn = false;
            }
            else
            {
                // IsOn nur aktualisieren wenn der Probe-Wert sich vom bekannten Zustand
                // unterscheidet. Verhindert, dass ein gerade manuell gesetzter Zustand
                // durch einen zeitversetzten Probe überschrieben wird.
                if (r.IsOn.HasValue && r.IsOn != dev.IsOn)
                    dev.IsOn = r.IsOn;
            }
            _suppressToggleHandler = false;

            if (log)
            {
                if (!r.Exists)
                    AppendLog($"#{dev.EntityId}: not reachable / demoted");
                else
                    AppendLog($"State #{dev.EntityId}: {(r.IsOn is bool b ? (b ? "ON" : "OFF") : "–")} ({r.Kind ?? "?"})");
            }
            _vm?.NotifyDevicesChanged();
        }
        catch (Exception ex)
        {
            dev.IsMissing = true;
            _vm?.NotifyDevicesChanged();
            if (log) AppendLog("Probe-Error: " + ex.Message);
        }
    }

private async void BtnDeviceRefresh_Click(object sender, RoutedEventArgs e)
    {
        await RefreshAllDevicesStatusAsync();
    }

    private async void BtnDeviceInfo_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedDevice is null) { AppendLog("No Device Selected."); return; }
        if (!await EnsureConnectedAsync()) return;

        try
        {
            await RefreshDeviceStateAsync(_vm.SelectedDevice); // <-- einheitlicher Pfad
        }
        catch (Exception ex)
        {
            AppendLog("Info-Error: " + ex.Message);
        }
    }

    private void RehydrateCamerasFromStorageInto(ServerProfile current)
    {
        try
        {
            var all = StorageService.LoadProfiles();
            var saved = all.FirstOrDefault(p =>
                p.Host.Equals(current.Host, StringComparison.OrdinalIgnoreCase) &&
                p.Port == current.Port &&
                p.SteamId64 == current.SteamId64);

            current.CameraIds ??= new ObservableCollection<string>();

            if (saved?.CameraIds is { Count: > 0 })
            {
                foreach (var id in saved.CameraIds)
                    if (!current.CameraIds.Any(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)))
                        current.CameraIds.Add(id);
            }
        }
        catch (Exception ex)
        {
            AppendLog("RehydrateCams-Error: " + ex.Message);
        }
    }

    private void RehydrateDevicesFromStorageInto(ServerProfile current)
    {
        try
        {
            var all = StorageService.LoadProfiles();
            var saved = all.FirstOrDefault(p =>
                p.Host.Equals(current.Host, StringComparison.OrdinalIgnoreCase) &&
                p.Port == current.Port &&
                p.SteamId64 == current.SteamId64);

            current.Devices ??= new();

            if (saved?.Devices is { Count: > 0 })
            {
                _suppressToggleHandler = true;
                try
                {
                    // 1) upsert
                    foreach (var s in saved.Devices)
                    {
                        var ex = FindDeviceById(current.Devices, s.EntityId);
                        if (ex == null)
                        {
                            current.Devices.Add(s);
                        }
                        else
                        {
                            if (!string.IsNullOrWhiteSpace(s.Name)) ex.Name = s.Name;
                            if (!string.IsNullOrWhiteSpace(s.Kind)) ex.Kind = s.Kind;
                            ex.IsOn = s.IsOn;
                            // ⚠️ SmartAlarm nie als "true" aus Storage hochholen
                            if (string.Equals(ex.Kind, "SmartAlarm", StringComparison.OrdinalIgnoreCase))
                                ex.IsOn = false;
                            ex.IsMissing = s.IsMissing;
                            if (!string.IsNullOrWhiteSpace(s.Alias)) ex.Alias = s.Alias;
                            ex.CustomIconId = s.CustomIconId;
                            ex.CustomIconShortName = s.CustomIconShortName;
                        }
                    }
                }
                finally
                {
                    _suppressToggleHandler = false;
                }

                // 2) optional: entfernen, was im Storage nicht mehr existiert
                // for (int i = current.Devices.Count - 1; i >= 0; i--)
                //     if (!saved.Devices.Any(d => d.EntityId == current.Devices[i].EntityId))
                //         current.Devices.RemoveAt(i);
            }

            _vm.NotifyDevicesChanged();
        }
        catch (Exception ex)
        {
            AppendLog("Rehydrate-Error: " + ex.Message);
        }
    }

    private void Device_Rename_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SmartDevice dev) return;
        dev.IsEditing = true;
    }

    private bool IsOilRigAlarmAssigned(string rigTarget)
    {
        var profile = _vm?.Selected;
        if (profile?.LogicRules == null) return false;

        return profile.LogicRules.Any(rule =>
            rule.TriggerType == "SmartAlarm" &&
            rule.TriggerEntityId != 0 &&
            rule.Steps.Any(s => s.StepType == "StartTimer" && s.TimerTarget == rigTarget));
    }

    private void DeviceContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu) return;
        if (menu.DataContext is not SmartDevice dev) return;

        bool isAlarm = string.Equals(dev.Kind, "SmartAlarm", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(dev.Kind, "Smart Alarm", StringComparison.OrdinalIgnoreCase);

        MenuItem? menuSmall = null;
        MenuItem? menuLarge = null;
        MenuItem? menuDeleteMissing = null;
        MenuItem? menuDeleteAllMissing = null;
        Separator? sepMissing = null;

        foreach (var item in menu.Items)
        {
            if (item is MenuItem mi)
            {
                if (mi.Name == "MenuSetSmallOilRig") menuSmall = mi;
                else if (mi.Name == "MenuSetLargeOilRig") menuLarge = mi;
                else if (mi.Name == "MenuDeleteMissingDevice") menuDeleteMissing = mi;
                else if (mi.Name == "MenuDeleteAllMissingDevices") menuDeleteAllMissing = mi;
            }
            else if (item is Separator sep && sep.Name == "SepMissingDevices")
            {
                sepMissing = sep;
            }
        }

        bool hasAnyMissing = _vm?.Selected?.HasMissingDevices == true;
        bool isThisMissing = dev.IsMissing;

        if (menuDeleteMissing != null)
        {
            menuDeleteMissing.Visibility = Visibility.Visible;
            menuDeleteMissing.Header = isThisMissing
                ? (TryFindResource("UiDeleteMissingDevice") ?? "Delete missing device")
                : (TryFindResource("Delete") ?? "Delete");
        }

        if (menuDeleteAllMissing != null)
            menuDeleteAllMissing.Visibility = hasAnyMissing ? Visibility.Visible : Visibility.Collapsed;

        if (sepMissing != null)
            sepMissing.Visibility = Visibility.Visible;

        if (!isAlarm)
        {
            if (menuSmall != null) menuSmall.Visibility = Visibility.Collapsed;
            if (menuLarge != null) menuLarge.Visibility = Visibility.Collapsed;
            return;
        }

        var profile = _vm?.Selected;
        var ruleSmall = profile?.LogicRules?.FirstOrDefault(r =>
            r.TriggerType == "SmartAlarm" &&
            r.Steps.Any(s => s.StepType == "StartTimer" && s.TimerTarget == "SmallOilRig"));

        var ruleLarge = profile?.LogicRules?.FirstOrDefault(r =>
            r.TriggerType == "SmartAlarm" &&
            r.Steps.Any(s => s.StepType == "StartTimer" && s.TimerTarget == "LargeOilRig"));

        bool isThisSmall = ruleSmall != null && ruleSmall.TriggerEntityId == dev.EntityId && dev.EntityId != 0;
        bool isThisLarge = ruleLarge != null && ruleLarge.TriggerEntityId == dev.EntityId && dev.EntityId != 0;

        bool isAnySmall = ruleSmall != null && ruleSmall.TriggerEntityId != 0;
        bool isAnyLarge = ruleLarge != null && ruleLarge.TriggerEntityId != 0;

        if (menuSmall != null)
        {
            if (isThisSmall)
            {
                menuSmall.Header = Properties.Resources.GetString("UiRemoveAsSmallOilRigTrigger");
                menuSmall.Tag = "REMOVE";
                menuSmall.Visibility = Visibility.Visible;
            }
            else if (isThisLarge || isAnySmall)
            {
                menuSmall.Visibility = Visibility.Collapsed;
            }
            else
            {
                menuSmall.Header = Properties.Resources.GetString("UiSetAsSmallOilRigTrigger");
                menuSmall.Tag = "SET";
                menuSmall.Visibility = Visibility.Visible;
            }
        }

        if (menuLarge != null)
        {
            if (isThisLarge)
            {
                menuLarge.Header = Properties.Resources.GetString("UiRemoveAsLargeOilRigTrigger");
                menuLarge.Tag = "REMOVE";
                menuLarge.Visibility = Visibility.Visible;
            }
            else if (isThisSmall || isAnyLarge)
            {
                menuLarge.Visibility = Visibility.Collapsed;
            }
            else
            {
                menuLarge.Header = Properties.Resources.GetString("UiSetAsLargeOilRigTrigger");
                menuLarge.Tag = "SET";
                menuLarge.Visibility = Visibility.Visible;
            }
        }
    }

    private void Device_SetSmallOilRig_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.DataContext is not SmartDevice dev) return;

        if (string.Equals(item.Tag as string, "REMOVE", StringComparison.OrdinalIgnoreCase))
            RemoveDeviceAsOilRigTrigger(dev, "SmallOilRig");
        else
            SetDeviceAsOilRigTrigger(dev, "SmallOilRig");
    }

    private void Device_SetLargeOilRig_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.DataContext is not SmartDevice dev) return;

        if (string.Equals(item.Tag as string, "REMOVE", StringComparison.OrdinalIgnoreCase))
            RemoveDeviceAsOilRigTrigger(dev, "LargeOilRig");
        else
            SetDeviceAsOilRigTrigger(dev, "LargeOilRig");
    }

    /// <summary>
    /// Shows and edits the alarm's in-game text.
    ///
    /// The app fills this in by itself the first time an alarm fires while it is running, but
    /// that means triggering every alarm once before Alexa can tell them apart. Typing it is
    /// the shortcut, and seeing what is stored is the only way to check whether the automatic
    /// route worked.
    /// </summary>
    private void Device_EditAlarmTitle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.DataContext is not SmartDevice dev) return;

        var dlg = new Views.Windows.PromptDialog(
            Properties.Resources.UiInGameAlarmTitle, dev.InGameAlarmTitle ?? "")
        {
            Owner = this
        };

        if (dlg.ShowDialog() != true) return;

        string entered = (dlg.InputText ?? "").Trim();
        if (string.Equals(entered, dev.InGameAlarmTitle ?? "", StringComparison.Ordinal)) return;

        dev.InGameAlarmTitle = entered;
        AppendLog(string.IsNullOrEmpty(entered)
            ? $"[alarm] Cleared in-game title for {dev.PureName} (#{dev.EntityId})."
            : $"[alarm] In-game title for {dev.PureName} (#{dev.EntityId}) set to \"{entered}\".");

        try { _vm.Save(); } catch { }

        // The cloud worker is the consumer and runs elsewhere, so push it now rather than
        // waiting for the next routine sync.
        _ = UploadDevicesSnapshotForCurrentServerAsync();
    }

    private void RemoveDeviceAsOilRigTrigger(SmartDevice dev, string rigTarget)
    {
        var profile = _vm?.Selected;
        if (profile?.LogicRules == null) return;

        var rulesToRemove = profile.LogicRules.Where(r =>
            r.TriggerType == "SmartAlarm" &&
            (r.TriggerEntityId == dev.EntityId || r.TriggerEntityId == 0) &&
            r.Steps.Any(s => s.StepType == "StartTimer" && s.TimerTarget == rigTarget)).ToList();

        foreach (var rule in rulesToRemove)
        {
            profile.LogicRules.Remove(rule);
        }

        RefreshOilRigTimerCapability();
        LogicEnginePanel?.RefreshListBindings();
        _vm?.NotifyDevicesChanged();
        _vm?.Save();
        AppendLog($"[Devices] Deleted {rigTarget} rule for alarm #{dev.EntityId} ({dev.DisplayName}).");
    }

    /// <summary>
    /// Sweeps up the oil-rig timer rules an alarm owned when the alarm itself is deleted.
    ///
    /// Setting an alarm as an oil-rig trigger creates a Logic Engine rule keyed to that alarm's
    /// entity id (see <see cref="SetDeviceAsOilRigTrigger"/>). Deleting the device used to leave
    /// that rule behind: a trigger pointing at an entity that no longer exists, still counting as
    /// a rig timer for the crate command and still badging nothing. This removes only the rules
    /// this feature owns — an oil-rig StartTimer keyed to the exact device (or one of its
    /// children, which the delete takes with it). A rule left at TriggerEntityId 0 belongs to no
    /// device and is never swept up here.
    /// </summary>
    private void RemoveOwnedOilRigRulesForDevice(SmartDevice dev)
    {
        var profile = _vm?.Selected;
        if (profile?.LogicRules == null) return;

        var ids = new HashSet<uint>();
        void Collect(SmartDevice d)
        {
            ids.Add(d.EntityId);
            if (d.Children != null)
                foreach (var child in d.Children) Collect(child);
        }
        Collect(dev);

        var owned = profile.LogicRules.Where(r =>
            r.TriggerType == "SmartAlarm" &&
            r.TriggerEntityId != 0 &&
            ids.Contains(r.TriggerEntityId) &&
            EnumerateSteps(r).Any(s => s.StepType == "StartTimer" && s.IsOilRigTimer)).ToList();

        if (owned.Count == 0) return;

        foreach (var rule in owned) profile.LogicRules.Remove(rule);

        RefreshOilRigTimerCapability();
        LogicEnginePanel?.RefreshListBindings();
        AppendLog($"[Devices] Removed {owned.Count} orphaned oil-rig rule(s) owned by deleted alarm #{dev.EntityId}.");
    }

    private void SetDeviceAsOilRigTrigger(SmartDevice dev, string rigTarget)
    {
        var profile = _vm?.Selected;
        if (profile == null) return;

        profile.LogicRules ??= new List<LogicRule>();

        var rule = profile.LogicRules.FirstOrDefault(r =>
            r.TriggerType == "SmartAlarm" &&
            r.Steps.Any(s => s.StepType == "StartTimer" && s.TimerTarget == rigTarget));

        if (rule != null)
        {
            rule.IsEnabled = true;
            rule.TriggerEntityId = dev.EntityId;
        }
        else
        {
            rule = new LogicRule
            {
                Id = Guid.NewGuid().ToString(),
                Name = rigTarget == "SmallOilRig" ? "Small Oil Rig Chat/Timer" : "Large Oil Rig Chat/Timer",
                CustomIconId = -1768880890,
                CustomIconShortName = "fish.smallshark",
                IsEnabled = true,
                IsLoopEnabled = false,
                LoopCount = 1,
                IsExpanded = true,
                TriggerType = "SmartAlarm",
                TriggerEntityId = dev.EntityId,
                TriggerCommand = "rulecommand",
                TriggerRuleId = "",
                TriggerState = true,
                ConditionOperator = "NONE",
                ConditionDeviceEntityId = 0,
                ConditionDeviceState = true,
                Steps = new System.Collections.ObjectModel.ObservableCollection<LogicStep>
                {
                    new LogicStep
                    {
                        StepType = "StartTimer",
                        TimerMinutes = _vm?.Selected?.OilRigCrateMinutes ?? ServerProfile.VanillaOilRigCrateMinutes,
                        TimerTarget = rigTarget,
                        TimerName = "",
                        ShowCrateOnMap = false,
                        AlarmTextHint = "",
                        WaitSeconds = 10,
                        TargetEntityId = 0,
                        TargetGroupName = "",
                        ToggleState = null,
                        ConditionOperator = "ALL_OFFLINE",
                        ConditionDeviceIdsCsv = "",
                        ConditionalSteps = new System.Collections.ObjectModel.ObservableCollection<LogicStep>()
                    }
                }
            };
            profile.LogicRules.Add(rule);
        }

        // The trigger is a Logic Engine rule. With the engine left off it stays silent when the rig
        // is hacked, and having to switch the engine on as well was a step people did not know about.
        profile.IsLogicEngineActive = true;

        RefreshOilRigTimerCapability();
        LogicEnginePanel?.RefreshListBindings();
        _vm?.NotifyDevicesChanged();
        _vm?.Save();
        AppendLog($"[Devices] Set alarm #{dev.EntityId} ({dev.DisplayName}) as {rigTarget} trigger.");
    }

    private void DeviceName_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is TextBlock tb && tb.DataContext is SmartDevice dev)
        {
            e.Handled = true;
            dev.IsEditing = true;
        }
    }

    private void SwitchCommandPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            BeginSwitchCommandEditing((sender as FrameworkElement)?.DataContext as SmartDevice);
        }
    }

    private void SwitchCommand_Edit_Click(object sender, RoutedEventArgs e)
    {
        BeginSwitchCommandEditing((sender as FrameworkElement)?.DataContext as SmartDevice);
    }

    private void BeginSwitchCommandEditing(SmartDevice? dev)
    {
        if (dev == null || !IsSwitchDevice(dev)) return;
        dev.IsEditingSwitchCommand = true;
    }

    private void TxtSwitchCommand_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb && tb.DataContext is SmartDevice dev)
            EndSwitchCommandEditing(dev, tb.Text, save: true);
    }

    private void TxtSwitchCommand_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox tb || tb.DataContext is not SmartDevice dev) return;

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            EndSwitchCommandEditing(dev, tb.Text, save: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EndSwitchCommandEditing(dev, tb.Text, save: false);
        }
    }

    private void TxtSwitchCommand_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox tb && tb.Visibility == Visibility.Visible)
        {
            tb.Focus();
            tb.SelectAll();
        }
    }

    private void EndSwitchCommandEditing(SmartDevice dev, string text, bool save)
    {
        if (!dev.IsEditingSwitchCommand) return;

        if (save)
        {
            SetSwitchCommand(dev, text);
        }

        dev.IsEditingSwitchCommand = false;
        ListDevices.Items.Refresh();
    }

    private void SetSwitchCommand(SmartDevice dev, string text)
    {
        var profile = _vm?.Selected;
        if (profile == null || !IsSwitchDevice(dev)) return;

        profile.SyncChatCommands();
        var mapping = profile.SwitchCommandMappings.FirstOrDefault(m => m.EntityId == dev.EntityId);
        if (mapping == null) return;

        mapping.Command = text;
        _vm?.Save();
        profile.NotifySmartSwitchesChanged();
    }

    private static bool IsSwitchDevice(SmartDevice dev)
    {
        return string.Equals(dev.Kind, "SmartSwitch", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(dev.Kind, "Smart Switch", StringComparison.OrdinalIgnoreCase);
    }

    private void TxtRename_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb && tb.DataContext is SmartDevice dev)
        {
            EndRenameEditing(dev, tb, save: true);
        }
    }

    private void TxtRename_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is TextBox tb && tb.DataContext is SmartDevice dev)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                EndRenameEditing(dev, tb, save: true);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                EndRenameEditing(dev, tb, save: false);
            }
        }
    }

    private void TxtRename_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox tb && tb.Visibility == Visibility.Visible)
        {
            tb.Focus();
            tb.SelectAll();
        }
    }

    private void EndRenameEditing(SmartDevice dev, TextBox tb, bool save)
    {
        if (!dev.IsEditing) return;

        if (save)
        {
            var be = tb.GetBindingExpression(TextBox.TextProperty);
            be?.UpdateSource();

            if (string.IsNullOrWhiteSpace(dev.Alias))
            {
                dev.Alias = null;
            }

            _vm?.Save();
            SaveOwnOverlayToJson();
            if (TrackingService.CloudSyncEnabled && Services.Cloud.CloudAuth.IsCloudAvailable)
            {
                try
                {
                    _ = UploadDevicesSnapshotForCurrentServerAsync();
                }
                catch (Exception ex)
                {
                    AppendLog("[dev/sync] Error: " + ex.Message);
                }
            }
        }
        else
        {
            tb.Text = dev.Alias;
        }

        dev.IsEditing = false;
    }

public List<ExportedDeviceDto> Devices { get; set; } = new();

    private async void BtnDevicesExport_Click(object sender, RoutedEventArgs e)
    {
        if (IsFreeDeviceSyncLimitExceeded())
        {
            ShowPremiumLimitDialog(Properties.Resources.PremiumInfoDevicesDesc);
            return;
        }

        if (TrackingService.CloudSyncEnabled)
        {
            // Disable sync
            TrackingService.CloudSyncEnabled = false;
            TrackingService.UploadConsentGiven = false;
            _ = Services.Auth.SupabaseAuthManager.UpdateCloudSyncConsentAsync(false);
        }
        else
        {
            // Enable sync
            if (!TrackingService.UploadConsentGiven)
            {
                var dlg = new CloudDisclaimerWindow { Owner = this };
                dlg.ShowDialog();
                if (!dlg.CloudSyncAccepted)
                {
                    TrackingService.CloudSyncEnabled = false;
                    TrackingService.UploadConsentGiven = false;
                    _ = Services.Auth.SupabaseAuthManager.UpdateCloudSyncConsentAsync(false);
                    UpdateCloudSyncUI();
                    return;
                }
                TrackingService.CloudSyncEnabled = true;
                TrackingService.UploadConsentGiven = true;
                _ = Services.Auth.SupabaseAuthManager.UpdateCloudSyncConsentAsync(true);
            }
            else
            {
                TrackingService.CloudSyncEnabled = true;
                _ = Services.Auth.SupabaseAuthManager.UpdateCloudSyncConsentAsync(true);
            }

            // Immediately sync current state
            if (_vm.Selected != null && await EnsureConnectedAsync())
            {
                try
                {
                    await UploadDevicesSnapshotForCurrentServerAsync();
                }
                catch (Exception ex)
                {
                    AppendLog("[dev/sync] Error: " + ex.Message);
                }
            }
        }
        UpdateCloudSyncUI();
    }

    private async Task<int> UploadDevicesSnapshotForCurrentServerAsync(bool explicitWipe = false)
    {
        if (!explicitWipe && !_ownCloudRestoreReady)
        {
            AppendLog("[dev/cloud] Skipping device autosync until cloud restore is complete.");
            return 0;
        }

        var profile = _vm.Selected;
        if (profile?.Devices == null)
            throw new InvalidOperationException("No devices in current profile.");
        if (profile.IsFakeSandbox)
            return 0;

        var realDevices = profile.Devices.Where(d => !d.IsFakeSandbox).ToList();
        var canvasOverlay = BuildCurrentOverlaySaveDataForMe();
        var synced = await DeviceDataModule.UploadDevicesSnapshotAsync(GetServerKey(), _mySteamId, realDevices, canvasOverlay, explicitWipe);
        if (synced > 0)
            MarkDevicesCloudSynced(synced);

        return synced;
    }

    private void Device_TriggerFakeAlarm_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.DataContext is SmartDevice dev)
        {
            TriggerFakeAlarm(dev);
        }
    }

    private void BtnTriggerFakeAlarm_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is SmartDevice dev)
        {
            TriggerFakeAlarm(dev);
        }
    }

    private ExportedDeviceDto MapDeviceToDto(SmartDevice d)
    {
        return DeviceDataModule.MapDeviceToDto(d);
    }

    private async void BtnDevicesImport_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is null)
        {
            AppendLog("[dev/import] No server selected.");
            return;
        }

        if (!await EnsureConnectedAsync())
            return;

        try
        {
            // 1) Alle Team-Mitglieder + eigene SteamId inkludieren
            var allSteamIds = TeamMembers
                .Where(tm => tm.SteamId != 0)
                .Select(tm => tm.SteamId)
                .ToHashSet();

            // Sicherstellen dass eigene SteamId immer dabei ist (für Neuinstallation / Cloud-Import eigener Devices)
            if (_mySteamId != 0)
                allSteamIds.Add(_mySteamId);

            // 2) Cloud-Fetch (anon key genügt, kein Discord-Login nötig)
            //    Parallel für alle IDs – Fehler einzelner IDs werden ignoriert
            if (Services.Cloud.CloudAuth.IsCloudAvailable && TrackingService.CloudSyncEnabled)
            {
                var fetchTasks = allSteamIds.Select(sid => TryFetchAndUpdateOverlayAsync(sid));
                await Task.WhenAll(fetchTasks);
            }

            // 3) Import-Kandidaten sammeln (Cloud zuerst, Fallback auf lokale Datei)
            var items = new List<DeviceImportItem>();

            // Cloud: one team-scoped call returns every teammate's devices already
            // de-duplicated by entity id on the server, so the same device several
            // teammates synced shows once (no client-side merge needed).
            if (Services.Cloud.CloudAuth.IsCloudAvailable && TrackingService.CloudSyncEnabled)
            {
                try
                {
                    var teamDevices = await DeviceDataModule.FetchTeamDevicesAsync(GetServerKey());
                    foreach (var (dto, ownerSteamId, ownerName) in teamDevices)
                    {
                        var tm = new TeamMemberVM
                        {
                            SteamId = ownerSteamId,
                            Name = ownerSteamId == _mySteamId ? "Me" : ownerName,
                        };
                        AddDeviceToImportItems(items, dto, tm);
                    }
                }
                catch (Exception ex)
                {
                    AppendLog($"[dev/import] Team device fetch failed: {ex.Message}");
                }
            }

            // Fallback: local backups when the cloud returned nothing (offline, or
            // nobody has synced). Dedup by entity id since local files can also carry
            // the same device under several owners.
            if (items.Count == 0)
            {
                foreach (var sid in allSteamIds)
                {
                    var tm = TeamMembers.FirstOrDefault(t => t.SteamId == sid)
                          ?? new TeamMemberVM { SteamId = sid, Name = sid == _mySteamId ? "Me" : sid.ToString() };

                    var path = GetOverlayJsonPathForPlayerServer(sid);
                    if (!File.Exists(path))
                        continue;

                    try
                    {
                        var json = File.ReadAllText(path);
                        var data = System.Text.Json.JsonSerializer.Deserialize<OverlaySaveData>(json);
                        if (data?.Devices == null || data.Devices.Count == 0)
                            continue;

                        // Entity IDs are handed out fresh on every wipe, while the server key is
                        // ip-port and survives one unchanged. A snapshot written before the current
                        // wipe therefore lists devices that no longer exist — they import without
                        // complaint and then sit there red, which is exactly what looked like broken
                        // device sharing.
                        bool fromPreviousWipe = IsSnapshotFromPreviousWipe(data);

                        foreach (var d in data.Devices)
                        {
                            CollectIndividualDevices(items, d, tm, fromPreviousWipe);
                        }
                    }
                    catch (Exception ex)
                    {
                        AppendLog($"[dev/import] Can't parse local overlay for {sid}: {ex.Message}");
                    }
                }
            }

            if (items.Count == 0)
            {
                ShowInfoSnackbar("Device Import",
                    RustPlusDesk.Properties.Resources.GetString("CodeUiNoDeviceExportsFoundForYourTeamServer") +
                    "Make sure Cloud Sync is enabled and at least one team member has synced their devices.",
                    Wpf.Ui.Controls.ControlAppearance.Info);
                return;
            }



            var dlg = new DeviceImportWindow(
    items,
    id => _rust.ProbeEntityAsync(id));

            dlg.Owner = this;
            var ok = dlg.ShowDialog() == true;
            if (!ok) return;

            var toImport = dlg.SelectedItems;
            if (toImport == null || toImport.Count == 0) return;

            // 3) Ausgewählte Devices ins aktuelle Profile übernehmen
            foreach (var it in toImport)
            {
                if (it.OriginalDto != null)
                {
                    // Rekursiver Import via DTO - prüfen auf allen Ebenen
                    if (FindDeviceById(_vm.Selected.Devices, it.OriginalDto.EntityId) != null)
                        continue;

                    var dev = MapDtoToDeviceFiltered(it.OriginalDto);
                    ApplyImportedRelayOwner(dev, it);
                    _vm.Selected.Devices.Add(dev);
                }
                else
                {
                    // Fallback
                    if (FindDeviceById(_vm.Selected.Devices, it.EntityId) != null)
                        continue;

                    var dev = new SmartDevice
                    {
                        EntityId = it.EntityId,
                        Kind = it.Kind,
                        Name = it.Name,
                        Alias = it.Alias,
                        IsMissing = true
                    };
                    ApplyImportedRelayOwner(dev, it);
                    _vm.Selected.Devices.Add(dev);
                }
            }

            // Teammates' devices go to the "Cloud devices from team" section.
            DeviceRelay.ArrangeSection(_vm.Selected.Devices);

            // Imported switches and TC monitors need their chat-command mappings too.
            _vm.Selected.SyncChatCommands();
            _vm.NotifyDevicesChanged();
            _vm.Save();

            AppendLog($"[dev/import] Imported {toImport.Count} devices.");
            UpdateCloudSyncUI();

            // 4) Direkt anschließender Status-Refresh
            await RefreshAllDevicesStatusAsync();
        }
        catch (Exception ex)
        {
            AppendLog("[dev/import] Error: " + ex.Message);
            MessageBox.Show(RustPlusDesk.Properties.Resources.GetString("CodeUiDeviceImportFailed") + ex.Message,
                "Device Import", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task InitializeDevicesAsync(ServerProfile profile, bool reuseConnection)
    {
        // A teammate's devices answer only them: subscribing would fail for each one.
        var devices = profile.AllDevices.Where(d => !d.IsRelayed).ToList();
        if (devices.Count == 0 || _rust is not RustPlusClientReal real)
        {
            await ReconcileRelayedDevicesAsync(profile);
            return;
        }
        var ct = _connectionPollingCts.Token;
        // Saved timestamps cannot prove freshness on a new socket; subscription pushes can.
        if (!reuseConnection)
            foreach (var device in devices) device.LastPolledAt = DateTime.MinValue;
        var ids = devices.Select(d => d.EntityId).Distinct().ToList();
        try
        {
            _vm.IsDeviceSubscribePriming = ids.Count > 0;
            _vm.DeviceSubscribeMax = Math.Max(1, ids.Count);
            _vm.DeviceSubscribeProgress = 0;
            _vm.DeviceSubscribeText = "Preparing device subscriptions...";
            await real.PrimeSubscriptionsAsync(ids, (done, total, id) => Dispatcher.Invoke(() =>
            {
                if (ct.IsCancellationRequested || !ReferenceEquals(_vm.Selected, profile)) return;
                _vm.DeviceSubscribeMax = total;
                _vm.DeviceSubscribeProgress = done;
                _vm.DeviceSubscribeText = $"Subscribing device #{id}...";
            }), ct);
        }
        finally
        {
            _vm.IsDeviceSubscribePriming = false;
        }
        ct.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_vm.Selected, profile)) throw new OperationCanceledException();
        await RefreshAllDevicesStatusAsync(maxRetries: 1, skipIfRecentlyChecked: true, ct: ct);
        await Dispatcher.InvokeAsync(() => DeviceRelay.ArrangeSection(profile.Devices));
        await ReconcileRelayedDevicesAsync(profile);
    }

    internal static bool NeedsDeviceStatusRefresh(SmartDevice device, DateTime now) =>
        !device.IsGroup && (device.IsMissing || string.IsNullOrWhiteSpace(device.Kind)
            || device.LastPolledAt > now || now - device.LastPolledAt >= TimeSpan.FromMinutes(10));

    private readonly SemaphoreSlim _refreshAllLock = new(1, 1);
    private int _refreshAllBusy;
    private async Task RefreshAllDevicesStatusAsync(int maxRetries = 3, bool skipIfRecentlyChecked = false, CancellationToken ct = default)
    {
        await _refreshAllLock.WaitAsync(ct);
        Interlocked.Exchange(ref _refreshAllBusy, 1);
        try
        {
        void StartProgress(int max)
        {
            _vm.IsDeviceStatusChecking = true;
            _vm.DeviceStatusMax = Math.Max(1, max);
            _vm.DeviceStatusProgress = 0;
            _vm.DeviceStatusText = RustPlusDesk.Properties.Resources.GetString("CodeUiCheckingDevices");
            UpdateFullConnectButtonsEnabled();
        }

        if (_logicEngineRunningAction)
        {
            AppendLog("[LogicEngine] Manual refresh blocked: Logic Engine is executing an action.");
            return;
        }

        if (_vm.Selected is null)
        {
            AppendLog("No Server Selected.");
            return;
        }

        if (!_vm.Selected.AllDevices.Any()) return;

        if (!await EnsureConnectedAsync())
            return;

        var profile = _vm.Selected;
        var devices = profile.AllDevices.Where(d => !d.IsGroup && !d.IsRelayed).ToList();
        if (devices.Count == 0)
        {
            AppendLog("No Devices Available.");
            return;
        }

        // After a soft connect the devices are subscribed, and the server pushes every change, so
        // a full connect over the same socket only asks about those it could not reach - or has
        // not heard from in a while. Asking about all of them again ran into Rust+'s rate limit
        // and left them marked unreachable until a manual refresh.
        if (skipIfRecentlyChecked)
        {
            devices = devices
                .Where(d => NeedsDeviceStatusRefresh(d, DateTime.UtcNow))
                .ToList();

            if (devices.Count == 0)
            {
                AppendLog("Device status refresh skipped; subscriptions keep the devices up to date.");
                return;
            }
        }

        AppendLog("Updating Device Status (sequential).");
        StartProgress(devices.Count);

        foreach (var device in devices)
        {
            ct.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_vm.Selected, profile)) return;
            if (skipIfRecentlyChecked && !NeedsDeviceStatusRefresh(device, DateTime.UtcNow))
            {
                _vm.DeviceStatusProgress++;
                continue;
            }
            try
            {
                _vm.DeviceStatusText = string.Format(Properties.Resources.GetString("FormatCheckingDevice"), device.EntityId, device.DisplayName);
                await RefreshDeviceStateAsync(device, log: true, forcePull: true, maxRetries: maxRetries);
                ct.ThrowIfCancellationRequested();
                _vm.DeviceStatusProgress++;
                // Rust+ refills about three requests a second per player; four a second emptied the
                // bucket on a long device list, and every probe after that came back unreachable.
                await Task.Delay(400, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _vm.DeviceStatusProgress++;
                AppendLog($"Error refreshing {device.DisplayName}: {ex.Message}");
            }
        }
        
        _vm.Save();
        AppendLog("Refresh completed.");
        }
        finally
        {
            _vm.IsDeviceStatusChecking = false;
            UpdateFullConnectButtonsEnabled();
            Interlocked.Exchange(ref _refreshAllBusy, 0);
            _refreshAllLock.Release();
        }

    }

    /// <summary>
    /// Mark an imported device with the teammate it has to be switched through, unless this
    /// player can reach it with their own pairing. Children of a group follow the same rule,
    /// each by the owner its own copy names.
    /// </summary>
    private void ApplyImportedRelayOwner(SmartDevice dev, DeviceImportItem it)
    {
        foreach (var d in DeviceRelay.Flatten(new[] { dev }))
        {
            if (d.IsGroup) continue;

            bool isRow = ReferenceEquals(d, dev);
            var listed = d.RelayOwnerSteamId;
            var owner = DeviceRelay.RelayOwnerForImport(it.OwnerSteamId, listed?.ToString(), _mySteamId, isRow ? it.ExistsState : null);

            if (owner is ulong o)
                DeviceRelay.MarkRelayed(d, o, o == it.OwnerSteamId ? it.OwnerName : (d.RelayOwnerName ?? o.ToString()), d.TeamRelayBlocked || (isRow && it.OriginalDto?.TeamRelayBlocked == true));
            else
                DeviceRelay.Promote(d);
        }
    }

    private void AddDeviceToImportItems(List<DeviceImportItem> items, ExportedDeviceDto d, TeamMemberVM tm, bool fromPreviousWipe = false)
    {
        bool already = _vm.Selected?.Devices != null && FindDeviceById(_vm.Selected.Devices, d.EntityId) != null;

        var item = new DeviceImportItem
        {
            OwnerSteamId = tm.SteamId,
            OwnerName = tm.Name ?? tm.SteamId.ToString(),
            EntityId = d.EntityId,
            Kind = d.Kind,
            Name = d.Name,
            Alias = d.Alias,
            AlreadyPresent = already,
            IsTeammateDevice = tm.SteamId != 0 && tm.SteamId != _mySteamId,
            FromPreviousWipe = fromPreviousWipe,
            // Stale entries stay in the list so the reason is visible, but nobody imports
            // dead devices by accident.
            IsSelected = !already && !fromPreviousWipe,
            ExistsState = already ? "local" : "?",
            ServerName = _vm.Selected?.Name ?? string.Empty,
            OriginalDto = d // <- Hier speichern wir das volle DTO inklusive Children!
        };
        items.Add(item);
    }

    /// <summary>
    /// Whether a saved snapshot predates the wipe currently running on this server.
    ///
    /// WipeTimeUnix is the exact answer but only exists on snapshots written since it was
    /// added. For everything older the write timestamp is the next best thing: a snapshot last
    /// written before the wipe began cannot describe anything that exists now.
    /// </summary>
    private bool IsSnapshotFromPreviousWipe(OverlaySaveData? data)
    {
        var wipe = _vm?.Selected?.WipeTime;
        if (data == null || !wipe.HasValue) return false;

        long wipeUnix = new DateTimeOffset(DateTime.SpecifyKind(wipe.Value, DateTimeKind.Utc)).ToUnixTimeSeconds();

        if (data.WipeTimeUnix > 0) return data.WipeTimeUnix != wipeUnix;

        return data.LastUpdatedUnix > 0 && data.LastUpdatedUnix < wipeUnix;
    }

    private void CollectIndividualDevices(List<DeviceImportItem> items, ExportedDeviceDto d, TeamMemberVM tm, bool fromPreviousWipe = false)
    {
        if (d.IsGroup)
        {
            if (d.Children != null)
            {
                foreach (var child in d.Children)
                {
                    CollectIndividualDevices(items, child, tm, fromPreviousWipe);
                }
            }
        }
        else
        {
            AddDeviceToImportItems(items, d, tm, fromPreviousWipe);
        }
    }

    private SmartDevice MapDtoToDeviceFiltered(ExportedDeviceDto dto)
    {
        var dev = DeviceDataModule.MapDtoToDevice(dto);
        FilterExistingDevicesRecursively(dev);
        return dev;
    }

    private void FilterExistingDevicesRecursively(SmartDevice parent)
    {
        if (parent.Children == null || parent.Children.Count == 0) return;
        
        for (int i = parent.Children.Count - 1; i >= 0; i--)
        {
            var child = parent.Children[i];
            if (FindDeviceById(_vm?.Selected?.Devices, child.EntityId) != null)
            {
                parent.Children.RemoveAt(i);
            }
            else if (child.IsGroup)
            {
                FilterExistingDevicesRecursively(child);
            }
        }
    }

    private SmartDevice MapDtoToDevice(ExportedDeviceDto dto)
    {
        return DeviceDataModule.MapDtoToDevice(dto);
    }

private void DeviceRow_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem lbi && lbi.DataContext is SmartDevice sd)
        {
            // Nur für StorageMonitor reagieren – SmartSwitches etc. bleiben unberührt
            if (string.Equals(sd.Kind, "StorageMonitor", StringComparison.OrdinalIgnoreCase))
            {
                sd.IsExpanded = !sd.IsExpanded;
              //  AppendLog($"[ui] expand #{sd.EntityId} -> {sd.IsExpanded}");
                e.Handled = true; // verhindert, dass noch andere Handler „verbrauchen“
            }
        }
    }
    private async void StorageRow_Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is SmartDevice sd)
        {
            sd.IsExpanded = !sd.IsExpanded;
            AppendLog($"[ui] expand #{sd.EntityId} -> {sd.IsExpanded}");

            if (sd.IsExpanded)
                await RefreshDeviceStateAsync(sd, log: true);
        }
        e.Handled = true;
    }

    private void Pill_PreviewMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;
    private void Pill_PreviewMouseUp(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void StorageChip_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;

        if (sender is not Button b) return;
        if (b.DataContext is not SmartDevice dev || dev.Storage == null || dev.Storage.ItemsCount == 0)
            return; // kein Flyout bei leeren Daten

        var cm = b.ContextMenu;
        if (cm == null) return;
        cm.PlacementTarget = b;
        cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        cm.IsOpen = true;
    }

    private void CtxClosedReleaseCapture(object? sender, RoutedEventArgs e)
    {
        // 3) Falls die Maus noch „gecaptured“ ist, freigeben
        try { Mouse.Capture(null); } catch { }
    }




    public sealed class SecondsToPrettyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null) return "";
            var sec = System.Convert.ToInt64(value);
            if (sec <= 0) return "Upkeep: –";
            var ts = TimeSpan.FromSeconds(sec);
            if (ts.TotalDays >= 1)
                return $" {(int)ts.TotalDays}d {ts.Hours}h";
            if (ts.TotalHours >= 1)
                return $"Upkeep: {(int)ts.TotalHours}h {ts.Minutes}m";
            return $"Upkeep: {ts.Minutes}m {ts.Seconds}s";
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

// kommt aus RustPlusClientReal.StorageSnapshotReceived
    private void OnStorageSnapshot(uint entityId, StorageSnapshot snap)
{
    Dispatcher.Invoke(() =>
    {
        SmartDevice? dev = null;

        // 1) Aktuelle Sicht (gefilterte Liste)
        if (_vm?.CurrentDevices != null)
            dev = FindDeviceById(_vm.CurrentDevices, entityId);

        // 2) Fallback: alle Devices des ausgewählten Servers
        if (dev == null)
            dev = FindDeviceById(_vm?.Selected?.Devices, entityId);

        if (dev == null)
            return;

        // A snapshot says nothing about a switch's or alarm's state. Counting it as a poll
        // made the startup refresh skip every switch, so a wrong on/off survived restarts.
        if (!RustPlusClientReal.IsStorageDevice(dev) && !string.IsNullOrWhiteSpace(dev.Kind))
            return;

        dev.IsMissing = false;
        dev.LastPolledAt = DateTime.UtcNow;

        var uiSnap = new StorageSnapshot
        {
            // Rust+ reports vanilla upkeep; a modded server's real cost scales it.
            UpkeepSeconds  = _vm?.Selected?.ScaleUpkeep(snap.UpkeepSeconds) ?? snap.UpkeepSeconds,
            IsToolCupboard = snap.IsToolCupboard,
            SnapshotUtc    = DateTime.UtcNow
        };
        foreach (var it in snap.Items)
            uiSnap.Items.Add(it);

        dev.Storage = uiSnap;

        if (!dev.IsExpanded)
            dev.IsExpanded = true;
    });
}

   
    

    private void StorPill_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        // Tooltip nur zeigen, wenn Daten da sind
        if (sender is FrameworkElement fe && fe.DataContext is SmartDevice dev)
        {
            // A teammate's cupboard: hovering asks its owner, like the upkeep chat command.
            if (dev.IsRelayed)
            {
                e.Handled = true;
                _ = FetchRelayedUpkeepAsync(dev);
                return;
            }

            if (dev.Storage == null || dev.Storage.ItemsCount == 0)
            {
                e.Handled = true;
                return;
            }

            // ScrollViewer im ToolTip suchen und an der Pille "cachen"
            if (fe.ToolTip is ToolTip tip)
            {
                // Suche nur einmal
                if (fe.Tag is not ScrollViewer)
                {
                    var sv = FindDescendant<ScrollViewer>(tip);
                    fe.Tag = sv; // kann null sein – dann versuchen wir's später nochmal
                }
            }
        }
    }

    private void StorPill_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is FrameworkElement fe)
        {
            // ScrollViewer aus dem Tag holen (oder on-the-fly suchen)
            var sv = fe.Tag as ScrollViewer;
            if (sv == null && fe.ToolTip is ToolTip tip)
            {
                sv = FindDescendant<ScrollViewer>(tip);
                fe.Tag = sv;
            }

            if (sv != null)
            {
                // Delta ist typischerweise ±120 – wir scrollen zeilenweise
                if (e.Delta < 0) sv.LineDown(); else sv.LineUp();
                e.Handled = true; // verhindert, dass das Radereignis nach hinten "durchfällt"
            }
        }
    }

    /// <summary>Findet das erste Descendant-Element vom Typ T im VisualTree.</summary>
    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root == null) return null;
        for (int i = 0, n = VisualTreeHelper.GetChildrenCount(root); i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) return t;
            var r = FindDescendant<T>(child);
            if (r != null) return r;
        }
        return null;
    }

    private void DeviceIcon_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        try
        {
            e.Handled = true;
            if (sender is FrameworkElement fe && fe.DataContext is SmartDevice dev)
            {
                var dlg = new RustPlusDesk.Views.Windows.ChangeDeviceIconDialog(dev.CustomIconId, dev.CustomIconShortName)
                {
                    Owner = this
                };
                
                _activeDialog = dlg;
                ApplyWindowBlur();
                if (Root != null)
                {
                    Root.IsHitTestVisible = false;
                }

                dlg.Closed += (s, ev) =>
                {
                    if (ReferenceEquals(_activeDialog, dlg))
                    {
                        _activeDialog = null;
                    }
                    RemoveWindowBlur();
                    if (Root != null)
                    {
                        Root.IsHitTestVisible = true;
                    }

                    if (dlg.IsSaved)
                    {
                        if (dlg.IsResetClicked)
                        {
                            dev.CustomIconId = null;
                            dev.CustomIconShortName = null;
                        }
                        else
                        {
                            dev.CustomIconId = dlg.SelectedIconId;
                            dev.CustomIconShortName = dlg.SelectedIconShortName;
                        }
                        
                        if (_vm != null)
                        {
                            _vm.Save();
                        }

                        // Save local and push sync
                        SaveOwnOverlayToJson();
                        if (TrackingService.CloudSyncEnabled && Services.Cloud.CloudAuth.IsCloudAvailable)
                        {
                            try
                            {
                                _ = UploadDevicesSnapshotForCurrentServerAsync();
                            }
                            catch (Exception ex)
                            {
                                AppendLog("[dev/sync] Error: " + ex.Message);
                            }
                        }
                    }
                };

                dlg.Show();
                CenterActiveDialog();
            }
        }
        catch (Exception ex)
        {
            AppendLog("[dev/icon] Dialog error: " + ex.Message);
        }
    }

    private void ApplyWindowBlur()
    {
        var blur = new System.Windows.Media.Effects.BlurEffect { Radius = 0 };
        if (Root != null)
        {
            Root.Effect = blur;
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0, 10, RustPlusDesk.Helpers.Motion.For(RustPlusDesk.Helpers.Motion.Fast))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            blur.BeginAnimation(System.Windows.Media.Effects.BlurEffect.RadiusProperty, anim);
        }
    }

    private void RemoveWindowBlur()
    {
        if (Root != null && Root.Effect is System.Windows.Media.Effects.BlurEffect blur)
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0, RustPlusDesk.Helpers.Motion.For(RustPlusDesk.Helpers.Motion.Fast))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn }
            };
            anim.Completed += (s, e) =>
            {
                if (ReferenceEquals(Root.Effect, blur))
                {
                    Root.Effect = null;
                }
            };
            blur.BeginAnimation(System.Windows.Media.Effects.BlurEffect.RadiusProperty, anim);
        }
    }

    internal static List<ShopSearchControl.AutocompleteItem> SearchItems(string query)
    {
        EnsureNewItemDbLoaded();
        string cleanQuery = (query ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(cleanQuery))
        {
            return new List<ShopSearchControl.AutocompleteItem>();
        }

        return sItemsById.Values
            .Where(ii => !string.IsNullOrWhiteSpace(ii.Display) && 
                         (ii.Display.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase) || 
                          (ii.ShortName != null && ii.ShortName.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase))))
            .Take(50)
            .Select(ii => new ShopSearchControl.AutocompleteItem
            {
                Id = ii.Id,
                Display = ii.Display,
                ShortName = ii.ShortName ?? "",
                Icon = ResolveItemIcon(ii.Id, ii.ShortName, 32)
            })
            .ToList();
    }
}
