using System.Net.Http;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Tonnel.Core;

/// <summary>Загрузка подписки по ссылке и разбор её содержимого.</summary>
public static class Subscriptions
{
    public const string UserAgent = "Tunnel/0.2";

    static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
    })
    {
        Timeout = TimeSpan.FromSeconds(25),
        MaxResponseContentBufferSize = 16 * 1024 * 1024,
    };

    static readonly string[] SingBoxTypes =
        { "vless", "vmess", "trojan", "shadowsocks", "hysteria", "hysteria2", "tuic", "anytls", "socks", "http", "ssh", "wireguard" };

    public static async Task<Subscription> Fetch(string url, Subscription? into = null, bool sendHwid = true)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http"))
            throw new InvalidOperationException("Это не ссылка на подписку: она должна начинаться с https://");

        var (body, headers) = await Get(uri, UserAgent, sendHwid);
        // Некоторые панели показывают неизвестным клиентам HTML-страницу. Спросим как ядро sing-box.
        if (LooksLikeHtml(body)) (body, headers) = await Get(uri, "sing-box/1.12.0", sendHwid);
        if (LooksLikeHtml(body))
            throw new InvalidOperationException("По ссылке открылась веб-страница, а не подписка. Скопируйте ссылку подписки из бота ещё раз.");

        var servers = ParseBody(body);
        if (servers.Count == 0) throw new InvalidOperationException("В подписке не нашлось ни одного сервера.");

        var sub = into ?? new Subscription { Id = LinkParser.Hash(Guid.NewGuid().ToString())[..8] };
        sub.Url = uri.ToString();
        sub.Servers = servers;
        foreach (var s in servers) s.SubId = sub.Id;
        ApplyHeaders(sub, headers, uri);
        sub.UpdatedAt = DateTime.UtcNow;
        sub.LastError = null;
        return sub;
    }

    /// <summary>
    /// Анонимный ID устройства: хэш от MachineGuid, ничего личного не уходит.
    /// Панели с лимитом устройств (например, Remnawave) без него могут не выдать подписку.
    /// </summary>
    public static string DeviceId()
    {
        string seed;
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            seed = k?.GetValue("MachineGuid") as string ?? Environment.MachineName;
        }
        catch { seed = Environment.MachineName; }
        return LinkParser.Hash("tonnel|" + seed) + LinkParser.Hash(seed + "|tonnel")[..6];
    }

    static async Task<(string body, Dictionary<string, string> headers)> Get(Uri uri, string ua, bool sendHwid)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        req.Headers.UserAgent.Clear();
        req.Headers.TryAddWithoutValidation("User-Agent", ua);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        if (sendHwid)
        {
            req.Headers.TryAddWithoutValidation("x-hwid", DeviceId());
            req.Headers.TryAddWithoutValidation("x-device-os", "Windows");
            req.Headers.TryAddWithoutValidation("x-ver-os", Environment.OSVersion.Version.ToString());
            req.Headers.TryAddWithoutValidation("x-device-model", "PC");
        }
        using var resp = await Http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(resp.StatusCode switch
            {
                HttpStatusCode.NotFound => "Подписка не найдена (404). Возможно, ссылка устарела.",
                HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => "Сервер подписки отказал в доступе. Проверьте, что подписка оплачена.",
                _ => $"Сервер подписки ответил ошибкой {(int)resp.StatusCode}.",
            });
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in resp.Headers.Concat(resp.Content.Headers))
            h[kv.Key] = string.Join(",", kv.Value);
        return (Encoding.UTF8.GetString(bytes), h);
    }

    static bool LooksLikeHtml(string body)
    {
        var t = body.TrimStart().ToLowerInvariant();
        return t.StartsWith("<!doctype") || t.StartsWith("<html");
    }

    /// <summary>Понимает список ссылок (в base64 или открытым текстом), JSON sing-box и JSON Xray.</summary>
    public static List<Server> ParseBody(string text)
    {
        text = text.Trim().TrimStart('﻿');
        var list = new List<Server>();
        if (text.Contains("[Interface]", StringComparison.OrdinalIgnoreCase) && text.Contains("[Peer]", StringComparison.OrdinalIgnoreCase))
        {
            // Файл WireGuard / AmneziaWG вставлен целиком.
            if (LinkParser.ParseWireGuardConf(text, "WireGuard") is { } wg) list.Add(wg);
        }
        else if (text.StartsWith('['))
        {
            // Массив полных конфигов Xray — так отдают JSON-подписки Remnawave/3x-ui.
            if (JsonNode.Parse(text) is JsonArray configs)
                foreach (var c in configs)
                    if (c is JsonObject o && FromXrayConfig(o) is { } s) list.Add(s);
        }
        else if (text.StartsWith('{'))
        {
            var root = JsonNode.Parse(text) as JsonObject;
            bool isXray = root?["outbounds"] is JsonArray a && a.OfType<JsonObject>().Any(o => o["protocol"] != null);
            if (isXray) { if (FromXrayConfig(root!) is { } s) list.Add(s); }
            else list.AddRange(ParseSingBoxJson(text));
        }
        else
        {
            if (!text.Contains("://"))
            {
                var decoded = LinkParser.B64(text);
                if (decoded != null && decoded.Contains("://")) text = decoded;
            }
            foreach (var line in text.Split('\n'))
                if (LinkParser.Parse(line) is { } s) list.Add(s);
        }
        return Dedupe(list);
    }

    static IEnumerable<Server> ParseSingBoxJson(string text)
    {
        var root = JsonNode.Parse(text);
        // В sing-box 1.11+ WireGuard лежит в «endpoints», остальное — в «outbounds».
        var nodes = (root?["outbounds"] as JsonArray ?? new JsonArray()).Concat(root?["endpoints"] as JsonArray ?? new JsonArray()).ToList();
        foreach (var node in nodes)
        {
            if (node is not JsonObject o) continue;
            var type = o["type"]?.ToString() ?? "";
            if (!SingBoxTypes.Contains(type) || o["detour"] != null) continue;
            var host = o["server"]?.ToString() ?? o["peers"]?[0]?["address"]?.ToString() ?? "";
            int.TryParse((o["server_port"] ?? o["peers"]?[0]?["port"])?.ToString(), out var port);
            if (host.Length == 0) continue;
            var name = o["tag"]?.ToString() ?? $"{host}:{port}";
            var copy = (JsonObject)o.DeepClone();
            copy.Remove("tag");
            var label = type switch
            {
                "vless" => copy["tls"]?["reality"] != null ? "VLESS · Reality" : "VLESS",
                "vmess" => "VMess",
                "trojan" => "Trojan",
                "shadowsocks" => "Shadowsocks",
                "hysteria" => "Hysteria",
                "hysteria2" => "Hysteria2",
                "tuic" => "TUIC",
                "anytls" => "AnyTLS",
                "wireguard" => "WireGuard",
                "socks" => "SOCKS5",
                "http" => "HTTP",
                "ssh" => "SSH",
                _ => type,
            };
            yield return new Server
            {
                Tag = "s" + LinkParser.Hash($"{type}|{host}|{port}|{name}"),
                Name = name,
                Protocol = label,
                Host = host,
                Port = port,
                Country = Countries.Detect(name),
                OutboundJson = copy.ToJsonString(),
            };
        }
    }

    static readonly string[] XrayProxyProtocols = { "vless", "vmess", "trojan", "shadowsocks", "hysteria", "wireguard", "socks", "http" };

    /// <summary>Берёт из конфига Xray первый прокси-outbound; название — из поля remarks.</summary>
    static Server? FromXrayConfig(JsonObject cfg)
    {
        if (cfg["outbounds"] is not JsonArray outs) return null;
        var ob = outs.OfType<JsonObject>().FirstOrDefault(o => XrayProxyProtocols.Contains(o["protocol"]?.ToString() ?? ""));
        if (ob == null) return null;
        var proto = ob["protocol"]!.ToString();
        var st = ob["settings"];
        var first = st?["vnext"]?[0] ?? st?["servers"]?[0] ?? st?["peers"]?[0] ?? st;
        var host = first?["address"]?.ToString() ?? first?["endpoint"]?.ToString() ?? "";
        int.TryParse(first?["port"]?.ToString(), out var port);
        if (host.Length == 0) return null;
        var net = ob["streamSettings"]?["network"]?.ToString() ?? "tcp";
        var sec = ob["streamSettings"]?["security"]?.ToString() ?? "none";
        var name = cfg["remarks"]?.ToString() ?? $"{host}:{port}";
        var copy = (JsonObject)ob.DeepClone();
        copy.Remove("tag");
        copy.Remove("proxySettings");
        if (copy["streamSettings"]?["sockopt"] is JsonObject so) so.Remove("dialerProxy");

        var label = new List<string> { proto switch { "vless" => "VLESS", "vmess" => "VMess", "trojan" => "Trojan", "shadowsocks" => "Shadowsocks", "hysteria" => "Hysteria2", "wireguard" => "WireGuard", _ => proto.ToUpperInvariant() } };
        if (sec == "reality") label.Add("Reality");
        if (net is not ("tcp" or "raw")) label.Add(net == "xhttp" ? "XHTTP" : net.ToUpperInvariant());
        if (sec == "tls") label.Add("TLS");

        return new Server
        {
            Tag = "x" + LinkParser.Hash($"{proto}|{host}|{port}|{name}"),
            Name = name,
            Protocol = string.Join(" · ", label),
            Host = host,
            Port = port,
            Country = Countries.Detect(name),
            XrayJson = copy.ToJsonString(),
        };
    }

    public static List<Server> Dedupe(List<Server> list)
    {
        var seen = new HashSet<string>();
        foreach (var s in list)
        {
            var tag = s.Tag;
            for (int n = 2; !seen.Add(tag); n++) tag = s.Tag + "-" + n;
            s.Tag = tag;
        }
        return list;
    }

    /// <summary>Заголовки, которые отдают панели (Marzban, 3x-ui, Remnawave и другие).</summary>
    static void ApplyHeaders(Subscription sub, Dictionary<string, string> h, Uri uri)
    {
        if (h.TryGetValue("subscription-userinfo", out var info))
        {
            foreach (var part in info.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length != 2 || !long.TryParse(kv[1].Trim(), out var v)) continue;
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "upload": sub.Upload = v; break;
                    case "download": sub.Download = v; break;
                    case "total": sub.Total = v; break;
                    case "expire": sub.Expire = v; break;
                }
            }
        }
        string? title = null;
        if (h.TryGetValue("profile-title", out var t))
        {
            title = t.StartsWith("base64:", StringComparison.OrdinalIgnoreCase) ? LinkParser.B64(t[7..]) : t;
        }
        if (string.IsNullOrWhiteSpace(sub.Name) || title != null)
            sub.Name = string.IsNullOrWhiteSpace(title) ? uri.Host : title.Trim();
        if (h.TryGetValue("profile-update-interval", out var iv) && int.TryParse(iv.Trim(), out var hours) && hours > 0)
            sub.UpdateHours = Math.Clamp(hours, 1, 168);
        if (h.TryGetValue("support-url", out var su)) sub.SupportUrl = su.Trim();
        if (h.TryGetValue("announce", out var an))
        {
            var text = an.StartsWith("base64:", StringComparison.OrdinalIgnoreCase) ? LinkParser.B64(an[7..]) : an;
            sub.Announce = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        if (h.TryGetValue("profile-web-page-url", out var wp)) sub.WebPage = wp.Trim();
    }
}
