using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using OpenDesker.Models;
using OpenDesker.Services;
using OpenDesker.Views;
using WinForms = System.Windows.Forms;

namespace OpenDesker;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private FenceManager? _fenceManager;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        WinForms.Application.SetUnhandledExceptionMode(WinForms.UnhandledExceptionMode.CatchException);
        WinForms.Application.ThreadException += (_, args) => LogCrash(args.Exception);

        bool isSmokeTest = e.Args.Any(a => a.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase));

        _singleInstanceMutex = new Mutex(true, "KleeDesker_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew && !isSmokeTest)
        {
            Shutdown();
            return;
        }

        if (isSmokeTest)
        {
            RunSmokeTest();
            return;
        }

        _fenceManager = new FenceManager(Dispatcher);
        _fenceManager.Start();
    }

    private void RunSmokeTest()
    {
        try
        {
            var mgr = new FenceManager(Dispatcher);
            bool prevHide = mgr.Config.HideNativeDesktopIcons;
            mgr.Config.HideNativeDesktopIcons = false;
            mgr.Start();

            // Open SettingsWindow & exercise full ApplicationIdle render + navigation + revert
            var settings = new SettingsWindow(mgr, new ConfigService());
            settings.Show();
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            settings.NavRulesBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            settings.NavBehaviorBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            settings.NavAppearanceBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            settings.Close();

            // Open QuickSearchWindow
            var search = new QuickSearchWindow(mgr, new Interop.ShellIconService());
            search.Show();
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            search.Close();

            // Open BoxAppearanceDialog & InputDialog & ConfirmDialog
            var sampleFence = mgr.Config.Fences.FirstOrDefault() ?? new FenceConfig { Title = "SmokeTest" };
            var boxDlg = new BoxAppearanceDialog(sampleFence, mgr.Config);
            boxDlg.Show();
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            boxDlg.Close();

            // Exercise FenceWindow Tabs & Sections sub-group modes + BoxAppearanceDialog switcher
            var subFence = new FenceConfig
            {
                Title = "Games",
                Type = FenceType.Normal,
                SubGroupViewMode = BoxSubGroupViewMode.Tabs,
                SubGroups = new()
                {
                    new FenceSubGroup { Name = "单机游戏" },
                    new FenceSubGroup { Name = "网游" }
                }
            };
            var subWin = new FenceWindow(subFence, mgr, new Interop.ShellIconService());
            subWin.Show();
            subWin.RefreshItems();
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            subFence.SubGroupViewMode = BoxSubGroupViewMode.Sections;
            subFence.ScrollBarWidth = 14;
            subWin.RefreshItems();
            subWin.ApplyAppearance();
            if (Math.Abs(subWin.EffectiveScrollBarWidth - 14) > 0.01)
                throw new InvalidOperationException("EffectiveScrollBarWidth did not update to 14");
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            var subBoxDlg = new BoxAppearanceDialog(subFence, mgr.Config);
            if (subBoxDlg.SubGroupModePanel.Visibility != Visibility.Visible)
                throw new InvalidOperationException("SubGroupModePanel should be visible when fence has sub-groups");
            subBoxDlg.Show();
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            subBoxDlg.Close();
            subWin.Close();

            var inputDlg = new InputDialog("Test", "Prompt", "Value");
            inputDlg.Show();
            inputDlg.Close();

            var confirmDlg = new ConfirmDialog("Test", "Message", isQuestion: true);
            confirmDlg.Show();
            confirmDlg.Close();

            // Exercise AlignmentOverlayWindow + Tray icon resource
            var overlay = new AlignmentOverlayWindow();
            var snapRes = SnapService.SnapResizeWithGuides(
                100, 100, 280, 220,
                false, true, false, true, 180, 96,
                new[] { new RectBox(420, 100, 280, 220) }, true);
            overlay.ShowGuides(snapRes);
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            overlay.ClearAndHide();
            overlay.Close();

            var icoStream = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (icoStream == null) throw new InvalidOperationException("Missing app.ico resource");
            using (var testIco = new System.Drawing.Icon(icoStream.Stream, new System.Drawing.Size(32, 32)))
            {
                if (testIco.Width != 32) throw new InvalidOperationException("Unexpected tray icon size");
            }

            mgr.Config.HideNativeDesktopIcons = prevHide;
            mgr.Dispose();
            Shutdown(0);
        }
        catch (Exception ex)
        {
            LogCrash(ex);
            Console.Error.WriteLine(ex);
            Shutdown(1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            LogCrash(ex);
    }

    private static void LogCrash(Exception ex)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KleeDesker");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _fenceManager?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
