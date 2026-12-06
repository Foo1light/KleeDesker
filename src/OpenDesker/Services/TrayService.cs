using System;
using System.Drawing;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace OpenDesker.Services;

/// <summary>
/// Manages the Windows system tray icon and context menu for 可莉桌面盒子 (KleeDesker).
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly FenceManager _manager;
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;

    public TrayService(FenceManager manager)
    {
        _manager = manager;
        _trayIcon = LoadAppIcon();
        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = LocalizationService.Instance["AppName"],
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => DispatchUi(() => _manager.ToggleAllBoxesVisibility());
        RebuildMenu();
    }

    private static void DispatchUi(Action action)
    {
        Application.Current?.Dispatcher.BeginInvoke(action);
    }

    public void RebuildMenu()
    {
        var loc = LocalizationService.Instance;
        _notifyIcon.Text = loc["AppName"];
        var menu = new WinForms.ContextMenuStrip();

        menu.Items.Add(
            _manager.Config.BoxesHidden ? loc["ShowAllBoxes"] : loc["HideAllBoxes"],
            null,
            (_, _) => DispatchUi(() => _manager.ToggleAllBoxesVisibility()));

        menu.Items.Add(loc["QuickSearch"], null, (_, _) => DispatchUi(() => _manager.ShowQuickSearch()));
        menu.Items.Add(new WinForms.ToolStripSeparator());

        menu.Items.Add(loc["NewBox"], null, (_, _) => DispatchUi(() => _manager.CreateNewNormalBoxPrompt()));
        menu.Items.Add(loc["NewFolderPortal"], null, (_, _) => DispatchUi(() => _manager.CreateNewFolderPortalPrompt()));
        menu.Items.Add(loc["AutoOrganize"], null, (_, _) => DispatchUi(() =>
        {
            var (items, boxes) = _manager.RunAutoOrganize();
            Views.ConfirmDialog.Info(
                loc["AppName"],
                string.Format(loc["AutoOrganizeDone"], items, boxes));
        }));

        menu.Items.Add(new WinForms.ToolStripSeparator());

        var nativeIconsItem = new WinForms.ToolStripMenuItem(loc["ToggleNativeIcons"])
        {
            Checked = !_manager.Config.HideNativeDesktopIcons,
            CheckOnClick = false
        };
        nativeIconsItem.Click += (_, _) => DispatchUi(() => _manager.SetNativeIconsHidden(!_manager.Config.HideNativeDesktopIcons));
        menu.Items.Add(nativeIconsItem);

        menu.Items.Add(loc["BackupLayout"], null, (_, _) => DispatchUi(() => _manager.ExportSnapshotPrompt()));
        menu.Items.Add(loc["RestoreLayout"], null, (_, _) => DispatchUi(() => _manager.ImportSnapshotPrompt()));
        menu.Items.Add(loc["Settings"], null, (_, _) => DispatchUi(() => _manager.ShowSettings()));

        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(loc["Exit"], null, (_, _) => DispatchUi(() => Application.Current.Shutdown()));

        var oldMenu = _notifyIcon.ContextMenuStrip;
        _notifyIcon.ContextMenuStrip = menu;
        oldMenu?.Dispose();
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo != null)
            {
                return new Icon(streamInfo.Stream, new System.Drawing.Size(32, 32));
            }
        }
        catch { }

        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var associated = Icon.ExtractAssociatedIcon(exe);
                if (associated != null) return associated;
            }
        }
        catch { }

        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}
