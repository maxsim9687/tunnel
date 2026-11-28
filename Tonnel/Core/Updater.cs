using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Tonnel.Core;

public sealed record UpdateInfo(Version Version, string Notes, string Url, long Size, string Sha256, string Date);

/// <summary>
/// Обновления с сайта vpn.maxsim.space: файл version.json описывает последнюю версию и её установщик.
/// Установщик скачивается, сверяется по SHA-256 и ставится поверх текущей версии без вопросов.
/// </summary>
public static class Updater
{
    public const string Host = "vpn.maxsim.space";
    public const string Feed = "https://" + Host + "/version.json";
    public const string Page = "https://" + Host + "/";

    static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
    {
        Timeout = TimeSpan.FromMinutes(20),
    };

    static Updater() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Tunnel-Windows/" + Current.ToString(3));

    public static Version Current
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 1, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    /// <summary>Установлено через установщик (в %LOCALAPPDATA%\Programs), а не запущено из папки сборки.</summary>
    public static bool IsInstalled =>
        Platform.ExePath.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), StringComparison.OrdinalIgnoreCase);

    static string Dir => Path.Combine(Path.GetTempPath(), "TonnelUpdate");

    /// <summary>Новая версия или null. Бросает исключение, если сайт недоступен.</summary>
    public static async Task<UpdateInfo?> Check()
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Feed + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        req.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        using var resp = await Http.SendAsync(req);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"Сайт обновлений ответил {(int)resp.StatusCode}");
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        if (!Version.TryParse(root.GetProperty("version").GetString()?.TrimStart('v', 'V'), out var v)) return null;
        v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        if (v <= Current) return null;
        // У Tunnel Proxy свой установщик: обновляемся тем же изданием.
        var setup = root.GetProperty("windows").GetProperty(Platform.ProxyOnly ? "proxySetup" : "setup");
        var url = setup.GetProperty("url").GetString() ?? "";
        // Ставим только то, что лежит на нашем сайте и по https.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" || !u.Host.Equals(Host, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ссылка на обновление ведёт не на сайт программы");
        return new UpdateInfo(v,
            root.TryGetProperty("notes", out var n) ? n.GetString() ?? "" : "",
            url,
            setup.GetProperty("size").GetInt64(),
            (setup.GetProperty("sha256").GetString() ?? "").ToLowerInvariant(),
            root.TryGetProperty("date", out var d) ? d.GetString() ?? "" : "");
    }

    public static async Task<string> Download(UpdateInfo u, Action<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Dir);
        var file = Path.Combine(Dir, $"TunnelSetup-{u.Version}.exe");
        var part = file + ".part";
        using (var resp = await Http.GetAsync(u.Url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? u.Size;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(part);
            var buf = new byte[1 << 17];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress((double)done / total);
            }
        }
        var size = new FileInfo(part).Length;
        if (u.Size > 0 && size != u.Size) { File.Delete(part); throw new InvalidOperationException("Файл обновления скачался не полностью — попробуйте ещё раз."); }
        string hash;
        await using (var fs = File.OpenRead(part)) hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
        if (u.Sha256.Length > 0 && hash != u.Sha256) { File.Delete(part); throw new InvalidOperationException("Контрольная сумма обновления не совпала — файл повреждён или подменён. Установка отменена."); }
        File.Move(part, file, true);
        return file;
    }

    /// <summary>Тихо ставит новую версию поверх текущей; установщик сам закроет программу и откроет новую.</summary>
    public static void Install(string file) =>
        Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });

    public static void Cleanup()
    {
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
    }
}
