using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace Tonnel.Core;

/// <summary>Всё, что касается Windows: права, автозапуск, ссылки tonnel://, порты.</summary>
public static class Platform
{
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Tunnel.exe");

    public static bool IsAdmin
    {
        get
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void SetAutoStart(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        k.DeleteValue("Tonnel", false); // запись старого имени программы
        if (on) k.SetValue("Tunnel", $"\"{ExePath}\" --tray");
        else k.DeleteValue("Tunnel", false);
    }

    /// <summary>Регистрирует ссылки вида tonnel://add/https://… для текущего пользователя.</summary>
    public static void RegisterProtocol()
    {
        // tunnel:// — новое имя, tonnel:// — старое: обе ссылки открывают программу.
        foreach (var scheme in new[] { "tunnel", "tonnel" }) RegisterScheme(scheme);
    }

    static void RegisterScheme(string scheme)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + scheme);
            k.SetValue("", "URL:Tunnel");
            k.SetValue("URL Protocol", "");
            using var icon = k.CreateSubKey("DefaultIcon");
            icon.SetValue("", $"\"{ExePath}\",0");
            using var cmd = k.CreateSubKey(@"shell\open\command");
            cmd.SetValue("", $"\"{ExePath}\" \"%1\"");
        }
        catch { }
    }

    /// <summary>Перезапуск с правами администратора. false — пользователь отказался в окне UAC.</summary>
    public static bool StartElevated(string args)
    {
        try
        {
            Process.Start(new ProcessStartInfo(ExePath, args) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    /// <summary>Запуск себя с правами администратора и ожидание. -1 — пользователь отказался в окне UAC.</summary>
    public static async Task<int> RunElevatedAndWait(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(ExePath, args) { UseShellExecute = true, Verb = "runas" })!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception) { return -1; }
    }

    /// <summary>Сборка Tunnel Proxy: только системный прокси.</summary>
    public static bool ProxyOnly =>
#if PROXY_ONLY
        true;
#else
        false;
#endif

    public static void OpenUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http" || u.Scheme == "tg"))
            Process.Start(new ProcessStartInfo(u.ToString()) { UseShellExecute = true });
    }

    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    public static bool PortFree(int port)
    {
        try
        {
            var l = new TcpListener(IPAddress.Loopback, port);
            l.Start();
            l.Stop();
            return true;
        }
        catch { return false; }
    }

    /// <summary>Достаёт ссылку на подписку из аргумента запуска: tonnel://add/…, tonnel://import?url=…, https://…</summary>
    public static string? ImportFromArg(string arg)
    {
        arg = arg.Trim().Trim('"');
        if (arg.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return arg;
        var scheme = arg.StartsWith("tunnel://", StringComparison.OrdinalIgnoreCase) ? "tunnel://"
            : arg.StartsWith("tonnel://", StringComparison.OrdinalIgnoreCase) ? "tonnel://" : null;
        if (scheme == null) return null;

        var rest = arg[scheme.Length..];
        int q = rest.IndexOf("url=", StringComparison.OrdinalIgnoreCase);
        if (q >= 0) rest = rest[(q + 4)..];
        else
        {
            int slash = rest.IndexOf('/');
            rest = slash >= 0 ? rest[(slash + 1)..] : "";
        }
        if (rest.Contains("%3A", StringComparison.OrdinalIgnoreCase)) rest = Uri.UnescapeDataString(rest);
        if (rest.StartsWith("http", StringComparison.OrdinalIgnoreCase) || rest.Contains("://")) return rest;
        var decoded = LinkParser.B64(rest);
        return decoded != null && decoded.Contains("://") ? decoded : null;
    }

    // ---------- рамка окна ----------

    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Начать перетаскивание окна, как будто схватили за заголовок.</summary>
    public static void BeginDrag(IntPtr hwnd)
    {
        ReleaseCapture();
        SendMessage(hwnd, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
    }

    /// <summary>Скруглённые углы и тёмная рамка Windows 11.</summary>
    public static void StyleWindow(IntPtr hwnd)
    {
        int round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        int dark = 1;
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
    }
}

/// <summary>Системный прокси Windows (тот, что в «Параметры → Сеть → Прокси»).</summary>
public static class SystemProxy
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    const string Bypass = "localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*;<local>";

    public static void Enable(int port, AppState st)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (!st.ProxyWasSet)
        {
            st.PrevProxyEnable = k.GetValue("ProxyEnable") is int e ? e : 0;
            st.PrevProxyServer = k.GetValue("ProxyServer") as string;
            st.PrevProxyOverride = k.GetValue("ProxyOverride") as string;
            st.ProxyWasSet = true;
        }
        k.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
        k.SetValue("ProxyServer", $"127.0.0.1:{port}");
        k.SetValue("ProxyOverride", Bypass);
        Refresh();
    }

    public static void Restore(AppState st)
    {
        if (!st.ProxyWasSet) return;
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue("ProxyEnable", st.PrevProxyEnable, RegistryValueKind.DWord);
        if (st.PrevProxyServer != null) k.SetValue("ProxyServer", st.PrevProxyServer); else k.DeleteValue("ProxyServer", false);
        if (st.PrevProxyOverride != null) k.SetValue("ProxyOverride", st.PrevProxyOverride); else k.DeleteValue("ProxyOverride", false);
        st.ProxyWasSet = false;
        Refresh();
    }

    [DllImport("wininet.dll", SetLastError = true)]
    static extern bool InternetSetOption(IntPtr hInternet, int option, IntPtr buffer, int length);

    static void Refresh()
    {
        InternetSetOption(IntPtr.Zero, 39, IntPtr.Zero, 0); // INTERNET_OPTION_SETTINGS_CHANGED
        InternetSetOption(IntPtr.Zero, 37, IntPtr.Zero, 0); // INTERNET_OPTION_REFRESH
    }
}
