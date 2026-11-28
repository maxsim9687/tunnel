using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Tonnel.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Tonnel;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Служба TUN и её установка — без окна программы.
        if (args.Contains("--service"))
        {
            System.ServiceProcess.ServiceBase.Run(new TunWindowsService());
            return 0;
        }
        if (args.Contains("--service-console"))
        {
            // Та же служба, но в обычном процессе — для проверок.
            using var host = new TunServiceHost();
            host.Start();
            Thread.Sleep(Timeout.Infinite);
            return 0;
        }
        if (args.Contains("--install-service")) return TunServiceSetup.Install();
        if (args.Contains("--uninstall-service")) return TunServiceSetup.Uninstall();
        new App(args).Run();
        return 0;
    }
}

public sealed class App : Application
{
    const string MutexName = @"Local\Tonnel.SingleInstance";
    const string PipeName = "Tonnel.Pipe";

    readonly string[] _args;
    readonly CancellationTokenSource _pipeCts = new();
    Mutex? _mutex;
    bool _ownsMutex, _exiting, _trayHintShown;
    Controller _c = null!;
    MainWindow _win = null!;
    Forms.NotifyIcon? _tray;
    Forms.ToolStripMenuItem? _toggleItem;

    public App(string[] args)
    {
        _args = args;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Один экземпляр: второй запуск передаёт свои аргументы первому и закрывается.
        _mutex = new Mutex(false, MutexName);
        try { _ownsMutex = _mutex.WaitOne(_args.Contains("--elevated") ? 10000 : 0); }
        catch (AbandonedMutexException) { _ownsMutex = true; }
        if (!_ownsMutex)
        {
            Forward(_args);
            Shutdown();
            return;
        }

        // Любая непредвиденная ошибка пишется в журнал, а программа продолжает работать.
        DispatcherUnhandledException += (_, ev) =>
        {
            AppLog.Error("интерфейс", ev.Exception);
            ev.Handled = true;
            _c?.Toast("Что-то пошло не так, но программа продолжает работать. Подробности в журнале.", "error");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
        {
            if (ev.ExceptionObject is Exception ex) AppLog.Error("фон", ex);
            try { _c?.Shutdown(); } catch { } // при падении не оставляем включённый прокси
        };
        TaskScheduler.UnobservedTaskException += (_, ev) => { AppLog.Error("задача", ev.Exception); ev.SetObserved(); };
        AppLog.Write($"запуск {typeof(App).Assembly.GetName().Version}, админ: {Platform.IsAdmin}, аргументы: {string.Join(' ', _args)}, " +
            $"sing-box: {CoreRunner.FindCore() ?? "нет"}, xray: {CoreRunner.FindCore("xray.exe") ?? "нет"}");

        var state = Store.Load();
        if (state.ProxyWasSet)
        {
            // Программа закрылась аварийно с включённым прокси — вернём настройки Windows.
            try { SystemProxy.Restore(state); Store.Save(state); AppLog.Write("восстановлен системный прокси после аварийного выхода"); } catch { }
        }
        CoreRunner.KillStale();
        Platform.RegisterProtocol();
        try { Platform.SetAutoStart(state.Settings.AutoStart); } catch { }

        _win = new MainWindow(state.Settings);
        _c = new Controller(state, json => _win.Post(json))
        {
            WindowCommand = a => Dispatcher.InvokeAsync(() => OnWindowCommand(a)),
            StatusChanged = on => Dispatcher.InvokeAsync(() => UpdateTray(on)),
            ElevateRequested = () => Dispatcher.InvokeAsync(Elevate),
            AttentionNeeded = () => Dispatcher.InvokeAsync(ShowMain),
            ReadClipboard = () => Dispatcher.Invoke(() => Clipboard.ContainsText() ? Clipboard.GetText() : ""),
            ThemeBackground = bg => Dispatcher.InvokeAsync(() => _win.SetBackground(bg)),
            UpdateReady = file => Dispatcher.InvokeAsync(() =>
            {
                // Отключаемся и отпускаем всё, установщик заменит файлы и сам откроет новую версию.
                _c.Shutdown();
                Updater.Install(file);
                QuitApp();
            }),
        };
        _win.Attach(_c);
        _win.Closing += (_, ev) =>
        {
            if (_exiting) return;
            ev.Cancel = true;
            _win.SavePlacement();
            Store.Save(_c.State);
            if (_c.State.Settings.CloseToTray)
            {
                _win.Hide();
                if (!_trayHintShown && _tray != null)
                {
                    _trayHintShown = true;
                    _tray.ShowBalloonTip(3000, "Tunnel работает в фоне", "Значок у часов: щелчок открывает окно, правый щелчок — меню.", Forms.ToolTipIcon.Info);
                }
            }
            else QuitApp();
        };

        // Сон и смена сети: после пробуждения проверяем, что туннель жив, иначе переподключаемся.
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, ev) =>
        {
            if (ev.Mode == Microsoft.Win32.PowerModes.Resume) _ = _c.CheckHealth("компьютер проснулся, а туннель не отвечает");
        };
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (_, ev) =>
        {
            if (ev.IsAvailable) _ = _c.CheckHealth("сеть вернулась, а туннель не отвечает");
        };

        CreateTray();
        StartPipeServer();
        if (!_args.Contains("--tray")) _win.Show();
        HandleArgs(_args);
        if (state.Settings.AutoConnect && !_args.Contains("--connect")) _ = _c.Connect();
    }

    void HandleArgs(IEnumerable<string> args)
    {
        foreach (var a in args)
        {
            if (Platform.ImportFromArg(a) is { } link)
            {
                ShowMain();
                _c.Import(link);
            }
        }
        if (args.Contains("--connect")) _ = _c.Connect();
        if (args.Contains("--show")) ShowMain();
    }

    void ShowMain()
    {
        _win.Show();
        if (_win.WindowState == WindowState.Minimized) _win.WindowState = WindowState.Normal;
        _win.Activate();
    }

    void OnWindowCommand(string a)
    {
        switch (a)
        {
            case "min": _win.WindowState = WindowState.Minimized; break;
            case "max": _win.WindowState = _win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; break;
            case "close": _win.Close(); break;
            case "drag": Platform.BeginDrag(_win.Hwnd); break;
            case "quit": QuitApp(); break;
        }
    }

    void Elevate()
    {
        _c.Shutdown();
        try { _mutex?.ReleaseMutex(); _ownsMutex = false; } catch { }
        if (Platform.StartElevated("--elevated --connect"))
        {
            _exiting = true;
            _pipeCts.Cancel();
            if (_tray != null) _tray.Visible = false;
            Shutdown();
            return;
        }
        try { _ownsMutex = _mutex?.WaitOne(0) ?? false; } catch { }
        _c.Toast("Запуск с правами администратора отменён. Режиму «Системный прокси» права не нужны.", "error");
    }

    void QuitApp()
    {
        _win.SavePlacement();
        AppLog.Write("выход");
        _exiting = true;
        _c.Shutdown();
        _pipeCts.Cancel();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
        if (_ownsMutex) { try { _mutex?.ReleaseMutex(); } catch { } _ownsMutex = false; }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_exiting && _c != null) _c.Shutdown();
        _tray?.Dispose();
        base.OnExit(e);
    }

    // ---------- трей ----------

    void CreateTray()
    {
        _tray = new Forms.NotifyIcon { Icon = TrayIcons.Get(false), Text = "Tunnel: отключено", Visible = true };
        var menu = new Forms.ContextMenuStrip();
        _toggleItem = new Forms.ToolStripMenuItem("Подключить", null, (_, _) => _ = _c.IsActive ? _c.Disconnect() : _c.Connect());
        menu.Items.Add(_toggleItem);
        menu.Items.Add("Открыть Tunnel", null, (_, _) => ShowMain());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => QuitApp());
        _tray.ContextMenuStrip = menu;
        _tray.MouseClick += (_, ev) => { if (ev.Button == Forms.MouseButtons.Left) ShowMain(); };
    }

    void UpdateTray(bool on)
    {
        if (_tray == null) return;
        _tray.Icon = TrayIcons.Get(on);
        _tray.Text = on ? "Tunnel: подключено" : "Tunnel: отключено";
        if (_toggleItem != null) _toggleItem.Text = on ? "Отключить" : "Подключить";
    }

    // ---------- связь между экземплярами ----------

    static void Forward(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(2000);
            using var w = new StreamWriter(client);
            w.Write(string.Join("\n", args.Length == 0 ? new[] { "--show" } : args));
        }
        catch { }
    }

    void StartPipeServer()
    {
        var ct = _pipeCts.Token;
        Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // Разрешаем писать в канал обычному пользователю, даже если мы запущены от администратора.
                    var sec = new PipeSecurity();
                    sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    using (var me = WindowsIdentity.GetCurrent())
                        sec.AddAccessRule(new PipeAccessRule(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
                    await using var server = NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.In,
                        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, sec);
                    await server.WaitForConnectionAsync(ct);
                    using var reader = new StreamReader(server);
                    var text = await reader.ReadToEndAsync(ct);
                    var args = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    await Dispatcher.InvokeAsync(() => { ShowMain(); HandleArgs(args); });
                }
                catch (OperationCanceledException) { break; }
                catch { try { await Task.Delay(500, ct); } catch { break; } }
            }
        }, ct);
    }
}

/// <summary>Окно без системной рамки: заголовок и кнопки рисует сам интерфейс.</summary>
public sealed class MainWindow : Window
{
    readonly WebView2 _web = new();
    readonly Settings _settings;
    Controller? _c;
    bool _ready, _initStarted;

    public MainWindow(Settings settings)
    {
        _settings = settings;
        Title = "Tunnel";
        MinWidth = 880;
        MinHeight = 580;
        Width = Math.Max(MinWidth, settings.WinWidth ?? 1040);
        Height = Math.Max(MinHeight, settings.WinHeight ?? 660);
        // Прошлое положение окна, если оно всё ещё на экране (монитор могли отключить).
        if (settings.WinLeft is { } l && settings.WinTop is { } t &&
            l >= SystemParameters.VirtualScreenLeft - 50 && t >= SystemParameters.VirtualScreenTop - 10 &&
            l + 200 <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
            t + 100 <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = l;
            Top = t;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (settings.WinMaximized) WindowState = WindowState.Maximized;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1c));
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        // Тонкая полоска вокруг страницы, чтобы за край окна можно было тянуть.
        _web.Margin = new Thickness(3);
        _web.DefaultBackgroundColor = Drawing.Color.FromArgb(0x14, 0x16, 0x1c);
        Content = _web;
        SetBackground(settings.ThemeBg); // окно сразу в цвете темы — без белой вспышки при запуске
        try
        {
            using var exeIcon = Drawing.Icon.ExtractAssociatedIcon(Platform.ExePath);
            var src = exeIcon ?? TrayIcons.Get(true); // значок трея не освобождаем — он ещё нужен
            Icon = Imaging.CreateBitmapSourceFromHIcon(src.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        catch { }

        SourceInitialized += (_, _) => Platform.StyleWindow(Hwnd);
        Loaded += async (_, _) => await InitWeb();
        StateChanged += (_, _) =>
        {
            bool max = WindowState == WindowState.Maximized;
            // Развёрнутое окно без рамки вылезает за экран на толщину рамки — компенсируем.
            BorderThickness = max ? new Thickness(7) : new Thickness(0);
            _web.Margin = max ? new Thickness(0) : new Thickness(3);
            Post($"{{\"type\":\"win\",\"maximized\":{(max ? "true" : "false")}}}");
        };
    }

    public IntPtr Hwnd => new WindowInteropHelper(this).Handle;

    public void SavePlacement()
    {
        if (!IsLoaded) return;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (r.IsEmpty) return;
        _settings.WinLeft = r.Left;
        _settings.WinTop = r.Top;
        _settings.WinWidth = r.Width;
        _settings.WinHeight = r.Height;
        _settings.WinMaximized = WindowState == WindowState.Maximized;
    }

    public void Attach(Controller c) => _c = c;

    async Task InitWeb()
    {
        if (_initStarted) return;
        _initStarted = true;
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebData);
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось запустить встроенный браузер WebView2. Установите «Microsoft Edge WebView2 Runtime» с сайта Microsoft.\n\n" + ex.Message,
                "Tunnel", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        var core = _web.CoreWebView2;
        core.SetVirtualHostNameToFolderMapping("app.tonnel", Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.DenyCors);
        var s = core.Settings;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
#if DEBUG
        s.AreDevToolsEnabled = true;
#else
        s.AreDevToolsEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
#endif
        core.WebMessageReceived += (_, e) => _c?.Handle(e.WebMessageAsJson);
        core.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith("https://app.tonnel/", StringComparison.OrdinalIgnoreCase))
            {
                e.Cancel = true;
                Platform.OpenUrl(e.Uri);
            }
        };
        core.NewWindowRequested += (_, e) => { e.Handled = true; Platform.OpenUrl(e.Uri); };
        _ready = true;
        _web.Source = new Uri("https://app.tonnel/index.html");
    }

    public void Post(string json) => Dispatcher.InvokeAsync(() =>
    {
        if (!_ready || _web.CoreWebView2 == null) return;
        try { _web.CoreWebView2.PostWebMessageAsJson(json); } catch { }
    });

    public void SetBackground(string hex)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            Background = new SolidColorBrush(c);
            _web.DefaultBackgroundColor = Drawing.Color.FromArgb(c.R, c.G, c.B);
        }
        catch { }
    }
}

/// <summary>Значок «арка тоннеля», рисуется кодом: синий — подключено, серый — нет.</summary>
static class TrayIcons
{
    static Drawing.Icon? _on, _off;

    // Подключено — как значок программы (белая и коралловая арки), отключено — серый.
    public static Drawing.Icon Get(bool on) => on
        ? (_on ??= Make(Drawing.Color.FromArgb(0xf5, 0xf6, 0xfa), Drawing.Color.FromArgb(0xff, 0x8a, 0x5c)))
        : (_off ??= Make(Drawing.Color.FromArgb(0x8a, 0x8f, 0x98), Drawing.Color.FromArgb(0x8a, 0x8f, 0x98)));

    static Drawing.Icon Make(Drawing.Color color, Drawing.Color inner)
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);
            using var pen = new Drawing.Pen(color, 3.4f) { StartCap = Drawing.Drawing2D.LineCap.Round, EndCap = Drawing.Drawing2D.LineCap.Round };
            using var outer = new Drawing.Drawing2D.GraphicsPath();
            outer.AddLine(4, 28, 4, 16);
            outer.AddArc(4, 4, 24, 24, 180, 180);
            outer.AddLine(28, 16, 28, 28);
            g.DrawPath(pen, outer);
            using var pen2 = new Drawing.Pen(inner, 3.4f) { StartCap = Drawing.Drawing2D.LineCap.Round, EndCap = Drawing.Drawing2D.LineCap.Round };
            using var arch = new Drawing.Drawing2D.GraphicsPath();
            arch.AddLine(11, 28, 11, 18);
            arch.AddArc(11, 13, 10, 10, 180, 180);
            arch.AddLine(21, 18, 21, 28);
            g.DrawPath(pen2, arch);
        }
        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }
}
