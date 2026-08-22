using System.ComponentModel;
using System.IO;

using Drawing = System.Drawing;

using WinForms = System.Windows.Forms;
using Wpf = System.Windows;
using WpfResources = System.Windows.Resources;
using KeyPatch.Windows.Hooks;
using KeyPatch.Windows.Input;

namespace KeyPatch;

public partial class App : Wpf.Application
{
    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ContextMenuStrip? _trayMenu;

    private bool _isExiting;

    // Keyboard hook service for system-wide autocorrect
    private KeyboardHookService? _keyboardHookService;

    // Tray menu item for toggling autocorrect
    private WinForms.ToolStripMenuItem? _autocorrectMenuItem;

    protected override void OnStartup(Wpf.StartupEventArgs e)
    {
        base.OnStartup(e);

        MainWindow window = new();

        MainWindow = window;

        window.Closing += MainWindow_Closing;

        CreateTrayIcon();

        // Start keyboard hook service using a snapshot function to obtain corrections
        _keyboardHookService = CreateKeyboardHookService(window);
        try
        {
            _keyboardHookService.Start();

            // Reflect initial running state in the tray menu toggle
            if (_autocorrectMenuItem is not null)
            {
                _autocorrectMenuItem.Checked = true;
            }
        }
        catch
        {
            // Hook failed; continue without system-wide autocorrect
            if (_autocorrectMenuItem is not null)
            {
                _autocorrectMenuItem.Checked = false;
            }
        }

        window.Show();
    }

    private void CreateTrayIcon()
    {
        _trayMenu = CreateTrayMenu();

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "KeyPatch",
            ContextMenuStrip = _trayMenu,
            Visible = true
        };

        _trayIcon.DoubleClick += (_, _) =>
            Dispatcher.Invoke(ShowMainWindow);
    }

    private WinForms.ContextMenuStrip CreateTrayMenu()
    {
        WinForms.ContextMenuStrip menu = new()
        {
            BackColor = Drawing.Color.FromArgb(37, 37, 38),
            ForeColor = Drawing.Color.FromArgb(241, 241, 241),

            Font = new Drawing.Font(
                "Segoe UI",
                9.5f,
                Drawing.FontStyle.Regular),

            Renderer = new KeyPatchMenuRenderer(),

            ShowImageMargin = false,
            ShowCheckMargin = false,
            DropShadowEnabled = true,

            Padding = new WinForms.Padding(1)
        };

        // Toggleable autocorrect menu item
        _autocorrectMenuItem = new WinForms.ToolStripMenuItem("Enable autocorrect")
        {
            CheckOnClick = true,
            Checked = false, // default; OnStartup will update after starting the service
            ForeColor = Drawing.Color.FromArgb(241, 241, 241),
            Padding = new WinForms.Padding(left: 10, top: 2, right: 14, bottom: 2),
            Margin = WinForms.Padding.Empty
        };

        _autocorrectMenuItem.Click += (_, _) =>
            Dispatcher.Invoke(() =>
            {
                if (_autocorrectMenuItem is null)
                    return;

                if (_autocorrectMenuItem.Checked)
                {
                    // Enable: create and start the keyboard hook service
                    if (_keyboardHookService is null)
                    {
                        try
                        {
                            _keyboardHookService = CreateKeyboardHookService((MainWindow)MainWindow!);
                            _keyboardHookService.Start();
                        }
                        catch
                        {
                            // Failed to start; uncheck
                            _autocorrectMenuItem.Checked = false;
                        }
                    }
                }
                else
                {
                    // Disable
                    _keyboardHookService?.Dispose();
                    _keyboardHookService = null;
                }
            });

        WinForms.ToolStripMenuItem openItem = new("Open KeyPatch")
        {
            ForeColor = Drawing.Color.FromArgb(241, 241, 241),

            // Compact vertical padding.
            Padding = new WinForms.Padding(
                left: 10,
                top: 2,
                right: 14,
                bottom: 2),

            Margin = WinForms.Padding.Empty
        };

        openItem.Click += (_, _) =>
            Dispatcher.Invoke(ShowMainWindow);

        WinForms.ToolStripSeparator separator = new()
        {
            Margin = new WinForms.Padding(
                left: 0,
                top: 1,
                right: 0,
                bottom: 1)
        };

        WinForms.ToolStripMenuItem exitItem = new("Exit")
        {
            ForeColor = Drawing.Color.FromArgb(241, 241, 241),

            Padding = new WinForms.Padding(
                left: 10,
                top: 2,
                right: 14,
                bottom: 2),

            Margin = WinForms.Padding.Empty
        };

        exitItem.Click += (_, _) =>
            Dispatcher.Invoke(ExitApplication);

        // Place "Open KeyPatch" at the top of the menu per UX request.
        menu.Items.Add(openItem);
        menu.Items.Add(separator);
        menu.Items.Add(_autocorrectMenuItem);
        menu.Items.Add(exitItem);

        return menu;
    }

    private static KeyboardHookService CreateKeyboardHookService(MainWindow window)
    {
        return new KeyboardHookService(
            window.GetCorrectionsSnapshot);
    }

    private static Drawing.Icon LoadTrayIcon()
    {
        Uri iconUri = new(
            "pack://application:,,,/Assets/icon.ico",
            UriKind.Absolute);

        WpfResources.StreamResourceInfo? resource =
            GetResourceStream(iconUri);

        if (resource is null)
        {
            throw new InvalidOperationException(
                "KeyPatch could not load Assets/icon.ico.");
        }

        using Stream iconStream = resource.Stream;
        using Drawing.Icon sourceIcon = new(iconStream);

        // The icon must survive after the resource stream closes.
        return (Drawing.Icon)sourceIcon.Clone();
    }

    private void MainWindow_Closing(
        object? sender,
        CancelEventArgs e)
    {
        if (_isExiting)
        {
            return;
        }

        // Clicking X hides KeyPatch instead of terminating it.
        e.Cancel = true;

        if (sender is Wpf.Window window)
        {
            window.Hide();
        }
    }

    private void ShowMainWindow()
    {
        if (MainWindow is null)
        {
            return;
        }

        if (!MainWindow.IsVisible)
        {
            MainWindow.Show();
        }

        if (MainWindow.WindowState == Wpf.WindowState.Minimized)
        {
            MainWindow.WindowState = Wpf.WindowState.Normal;
        }

        MainWindow.Activate();
        MainWindow.Focus();
    }

    private void ExitApplication()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;

        DisposeTrayIcon();

        // Closing is allowed now because _isExiting is true.
        MainWindow?.Close();

        Shutdown();
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;

            Drawing.Icon? icon = _trayIcon.Icon;

            _trayIcon.Dispose();
            icon?.Dispose();

            _trayIcon = null;
        }

        _trayMenu?.Dispose();
        _trayMenu = null;

        // Dispose keyboard hook service
        if (_keyboardHookService is not null)
        {
            _keyboardHookService.Dispose();
            _keyboardHookService = null;
        }
    }

    protected override void OnSessionEnding(
        Wpf.SessionEndingCancelEventArgs e)
    {
        _isExiting = true;

        DisposeTrayIcon();

        base.OnSessionEnding(e);
    }

    protected override void OnExit(Wpf.ExitEventArgs e)
    {
        DisposeTrayIcon();

        // Ensure keyboard hook is disposed
        if (_keyboardHookService is not null)
        {
            _keyboardHookService.Dispose();
            _keyboardHookService = null;
        }

        base.OnExit(e);
    }
}
