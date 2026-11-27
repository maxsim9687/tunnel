using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tonnel.Core;

/// <summary>
/// Разбирает ссылки-ключи (vless://, vmess://, trojan://, ss://, hysteria2://, tuic://)
/// и превращает их в outbound для sing-box.
/// </summary>
public static class LinkParser
{
    public static Server? Parse(string line)
    {
        line = line.Trim();
        if (line.Length == 0 || line.StartsWith('#')) return null;
        int i = line.IndexOf("://", StringComparison.Ordinal);
        if (i <= 0) return null;
        var scheme = line[..i].ToLowerInvariant();
        try
        {
            return scheme switch
            {
                "vless" => Vless(line),
                "vmess" => Vmess(line),
                "trojan" => Trojan(line),
                "ss" => Shadowsocks(line),
                "hysteria2" or "hy2" => Hysteria2(line),
                "hysteria" => Hysteria1(line),
                "tuic" => Tuic(line),
                "wireguard" or "wg" => WireGuard(line),
                "socks" or "socks5" => Socks(line),
                "anytls" => AnyTls(line),
                _ => null,
            };
        }
        catch
        {
            return null;
        }
    }

    // ---------- протоколы ----------

    static Server Vless(string line)
    {
        var u = Url.Split(line);
        var ob = new JsonObject
        {
            ["type"] = "vless",
            ["server"] = u.Host,
            ["server_port"] = u.Port,
            ["uuid"] = u.User,
        };
        var flow = u.Q("flow");
        if (flow != null && flow.StartsWith("xtls-rprx-vision", StringComparison.OrdinalIgnoreCase))
            ob["flow"] = "xtls-rprx-vision";
        ob["packet_encoding"] = "xudp";

        var sec = (u.Q("security") ?? "none").ToLowerInvariant();
        var net = (u.Q("type") ?? "tcp").ToLowerInvariant();

        // XHTTP умеет только Xray: такой сервер пойдёт через него.
        if (net is "xhttp" or "splithttp")
        {
            var srv = Finish(u.Name, u.Host, u.Port, Label("VLESS", sec, "xhttp"), ob, null);
            srv.OutboundJson = "";
            srv.XrayJson = XrayVless(u, sec).ToJsonString();
            return srv;
        }

        var tls = Tls(u, sec, u.Host);
        if (tls != null) ob["tls"] = tls;
        var tr = Transport(net, u.Q("host"), u.Q("path"), u.Q("serviceName"), u.Q("headerType"));
        if (tr != null) ob["transport"] = tr;

        return Finish(u.Name, u.Host, u.Port, Label("VLESS", sec, net), ob, TransportUnsupported(net));
    }

    /// <summary>Outbound Xray для VLESS поверх XHTTP.</summary>
    static JsonObject XrayVless(Url u, string sec)
    {
        var user = new JsonObject { ["id"] = u.User, ["encryption"] = u.Q("encryption") ?? "none" };
        if (u.Q("flow") is { } flow) user["flow"] = flow;
        var xhttp = new JsonObject { ["path"] = u.Q("path") ?? "/", ["mode"] = u.Q("mode") ?? "auto" };
        if (u.Q("host") is { } host) xhttp["host"] = host;
        if (u.Q("extra") is { } extra)
        {
            try { xhttp["extra"] = JsonNode.Parse(extra); } catch { }
        }
        var stream = new JsonObject { ["network"] = "xhttp", ["security"] = sec is "reality" or "tls" ? sec : "none", ["xhttpSettings"] = xhttp };
        var sni = u.Q("sni") ?? u.Q("host") ?? u.Host;
        var fp = u.Q("fp") ?? "chrome";
        if (sec == "reality")
        {
            var r = new JsonObject
            {
                ["serverName"] = sni,
                ["publicKey"] = u.Q("pbk") ?? "",
                ["shortId"] = u.Q("sid") ?? "",
                ["fingerprint"] = fp,
            };
            if (u.Q("spx") is { } spx) r["spiderX"] = spx;
            stream["realitySettings"] = r;
        }
        else if (sec == "tls")
        {
            var t = new JsonObject { ["serverName"] = sni, ["fingerprint"] = fp };
            if (u.Q("alpn") is { } alpn) t["alpn"] = Arr(alpn.Split(','));
            if (u.Q("allowInsecure") is "1" or "true") t["allowInsecure"] = true;
            stream["tlsSettings"] = t;
        }
        return new JsonObject
        {
            ["protocol"] = "vless",
            ["settings"] = new JsonObject
            {
                ["vnext"] = new JsonArray
                {
                    new JsonObject { ["address"] = u.Host, ["port"] = u.Port, ["users"] = new JsonArray { user } },
                },
            },
            ["streamSettings"] = stream,
        };
    }

    static Server Trojan(string line)
    {
        var u = Url.Split(line);
        var ob = new JsonObject
        {
            ["type"] = "trojan",
            ["server"] = u.Host,
            ["server_port"] = u.Port,
            ["password"] = u.User,
        };
        var sec = (u.Q("security") ?? "tls").ToLowerInvariant();
        var net = (u.Q("type") ?? "tcp").ToLowerInvariant();
        var tls = Tls(u, sec, u.Host);
        if (tls != null) ob["tls"] = tls;
        var tr = Transport(net, u.Q("host"), u.Q("path"), u.Q("serviceName"), u.Q("headerType"));
        if (tr != null) ob["transport"] = tr;

        return Finish(u.Name, u.Host, u.Port, Label("Trojan", sec == "tls" ? "none" : sec, net), ob, TransportUnsupported(net));
    }

    static Server Vmess(string line)
    {
        var payload = line[(line.IndexOf("://", StringComparison.Ordinal) + 3)..];
        var json = B64(payload.Split('#')[0]);
        if (json == null || !json.TrimStart().StartsWith('{'))
        {
            // Новый формат vmess://uuid@host:port?… — устроен как vless.
            var s = Vless("vless" + line[5..]);
            var o = JsonNode.Parse(s.OutboundJson)!.AsObject();
            o["type"] = "vmess";
            o.Remove("flow");
            o.Remove("packet_encoding");
            o["security"] = "auto";
            s.OutboundJson = o.ToJsonString();
            s.Protocol = s.Protocol.Replace("VLESS", "VMess");
            return s;
        }

        var j = JsonNode.Parse(json)!.AsObject();
        string S(string k) => j[k]?.ToString() ?? "";
        var host = S("add");
        int.TryParse(S("port"), out var port);
        int.TryParse(S("aid"), out var aid);
        var ob = new JsonObject
        {
            ["type"] = "vmess",
            ["server"] = host,
            ["server_port"] = port,
            ["uuid"] = S("id"),
            ["security"] = string.IsNullOrEmpty(S("scy")) ? "auto" : S("scy"),
            ["alter_id"] = aid,
        };
        var net = string.IsNullOrEmpty(S("net")) ? "tcp" : S("net").ToLowerInvariant();
        var sec = S("tls").ToLowerInvariant() == "tls" ? "tls" : "none";
        if (sec == "tls")
        {
            var q = new Url();
            if (S("sni") != "") q.Query["sni"] = S("sni");
            if (S("host") != "") q.Query["host"] = S("host");
            if (S("alpn") != "") q.Query["alpn"] = S("alpn");
            if (S("fp") != "") q.Query["fp"] = S("fp");
            ob["tls"] = Tls(q, "tls", host);
        }
        var tr = Transport(net, S("host"), S("path"), S("path"), S("type"));
        if (tr != null) ob["transport"] = tr;
        return Finish(S("ps"), host, port, Label("VMess", sec, net), ob, TransportUnsupported(net));
    }

    static Server Shadowsocks(string line)
    {
        var rest = line[5..];
        string name = "";
        int h = rest.IndexOf('#');
        if (h >= 0) { name = Uri.UnescapeDataString(rest[(h + 1)..]); rest = rest[..h]; }
        string query = "";
        int qm = rest.IndexOf('?');
        if (qm >= 0) { query = rest[(qm + 1)..]; rest = rest[..qm]; }
        rest = rest.TrimEnd('/');

        // Старый формат: всё вместе в base64.
        if (!rest.Contains('@')) rest = B64(rest) ?? throw new FormatException();

        int at = rest.LastIndexOf('@');
        var userinfo = rest[..at];
        var hostport = rest[(at + 1)..];
        var plain = Uri.UnescapeDataString(userinfo);
        if (!plain.Contains(':')) plain = B64(userinfo) ?? throw new FormatException();
        int c = plain.IndexOf(':');
        var method = plain[..c];
        var password = plain[(c + 1)..];

        var u = Url.Split("ss://x@" + hostport + (query.Length > 0 ? "?" + query : ""));
        var ob = new JsonObject
        {
            ["type"] = "shadowsocks",
            ["server"] = u.Host,
            ["server_port"] = u.Port,
            ["method"] = method,
            ["password"] = password,
        };
        var plugin = u.Q("plugin");
        if (plugin != null)
        {
            int sc = plugin.IndexOf(';');
            ob["plugin"] = sc >= 0 ? plugin[..sc] : plugin;
            if (sc >= 0) ob["plugin_opts"] = plugin[(sc + 1)..];
        }
        return Finish(name, u.Host, u.Port, "Shadowsocks", ob, null);
    }

    static Server Hysteria2(string line)
    {
        var u = Url.Split(line);
        int port = u.Port == 0 ? 443 : u.Port;
        var ob = new JsonObject
        {
            ["type"] = "hysteria2",
            ["server"] = u.Host,
            ["server_port"] = port,
            ["password"] = u.User,
        };
        // Диапазон портов: «443,20000-30000» в адресе или параметр mport.
        var ranges = new List<string>();
        foreach (var part in ((u.PortRaw.Contains(',') || u.PortRaw.Contains('-') ? u.PortRaw : "") + "," + (u.Q("mport") ?? ""))
                     .Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (part.Contains('-')) ranges.Add(part.Replace('-', ':'));
        if (ranges.Count > 0) ob["server_ports"] = Arr(ranges);

        if (u.Q("obfs") is "salamander")
            ob["obfs"] = new JsonObject { ["type"] = "salamander", ["password"] = u.Q("obfs-password") ?? "" };

        var tls = new JsonObject
        {
            ["enabled"] = true,
            ["server_name"] = u.Q("sni") ?? u.Host,
            ["alpn"] = Arr(new[] { "h3" }),
        };
        if (u.Q("insecure") is "1" or "true") tls["insecure"] = true;
        ob["tls"] = tls;
        return Finish(u.Name, u.Host, port, "Hysteria2", ob, null);
    }

    static Server Tuic(string line)
    {
        var u = Url.Split(line);
        var user = u.User;
        int c = user.IndexOf(':');
        var ob = new JsonObject
        {
            ["type"] = "tuic",
            ["server"] = u.Host,
            ["server_port"] = u.Port,
            ["uuid"] = c >= 0 ? user[..c] : user,
            ["password"] = c >= 0 ? user[(c + 1)..] : (u.Q("password") ?? ""),
            ["congestion_control"] = u.Q("congestion_control") ?? "bbr",
            ["udp_relay_mode"] = u.Q("udp_relay_mode") ?? "native",
        };
        var tls = new JsonObject
        {
            ["enabled"] = true,
            ["server_name"] = u.Q("sni") ?? u.Host,
            ["alpn"] = Arr((u.Q("alpn") ?? "h3").Split(',')),
        };
        if (u.Q("allow_insecure") is "1" or "true" || u.Q("insecure") is "1" or "true") tls["insecure"] = true;
        ob["tls"] = tls;
        return Finish(u.Name, u.Host, u.Port, "TUIC", ob, null);
    }

    /// <summary>Hysteria первой версии: hysteria://host:port?auth=…&amp;peer=…&amp;upmbps=…&amp;downmbps=…&amp;obfsParam=…</summary>
    static Server Hysteria1(string line)
    {
        var u = Url.Split(line);
        int port = u.Port == 0 ? 443 : u.Port;
        int.TryParse(u.Q("upmbps") ?? u.Q("up"), out var up);
        int.TryParse(u.Q("downmbps") ?? u.Q("down"), out var down);
        var ob = new JsonObject
        {
            ["type"] = "hysteria",
            ["server"] = u.Host,
            ["server_port"] = port,
            ["up_mbps"] = up > 0 ? up : 50,
            ["down_mbps"] = down > 0 ? down : 100,
        };
        var auth = u.Q("auth") ?? (u.User.Length > 0 ? u.User : null);
        if (auth != null) ob["auth_str"] = auth;
        if ((u.Q("obfsParam") ?? u.Q("obfs-password")) is { } obfs) ob["obfs"] = obfs;
        var tls = new JsonObject
        {
            ["enabled"] = true,
            ["server_name"] = u.Q("peer") ?? u.Q("sni") ?? u.Host,
            ["alpn"] = Arr((u.Q("alpn") ?? "hysteria").Split(',')),
        };
        if (u.Q("insecure") is "1" or "true") tls["insecure"] = true;
        ob["tls"] = tls;
        string? unsup = (u.Q("protocol") ?? "udp") is "udp" ? null : "Hysteria с faketcp/wechat-video не поддерживается";
        return Finish(u.Name, u.Host, port, "Hysteria", ob, unsup);
    }

    /// <summary>WireGuard-ссылка: wireguard://приватный_ключ@host:port?publickey=…&amp;address=…&amp;reserved=…&amp;mtu=…</summary>
    static Server WireGuard(string line)
    {
        var u = Url.Split(line);
        return WireGuardServer(u.Name, u.Host, u.Port, u.User,
            u.Q("publickey") ?? u.Q("peer_public_key") ?? u.Q("pbk") ?? "",
            u.Q("presharedkey") ?? u.Q("psk"),
            u.Q("address") ?? u.Q("ip") ?? "10.0.0.2/32",
            u.Q("reserved"), u.Q("mtu"), null);
    }

    /// <summary>WireGuard для sing-box: это «endpoint», а не обычный outbound.</summary>
    public static Server WireGuardServer(string name, string host, int port, string privateKey, string publicKey,
        string? psk, string addresses, string? reserved, string? mtu, string? unsupported)
    {
        var addr = addresses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(a => a.Contains('/') ? a : a + (a.Contains(':') ? "/128" : "/32"));
        var peer = new JsonObject
        {
            ["address"] = host,
            ["port"] = port,
            ["public_key"] = publicKey,
            ["allowed_ips"] = Arr(new[] { "0.0.0.0/0", "::/0" }),
            ["persistent_keepalive_interval"] = 25,
        };
        if (!string.IsNullOrEmpty(psk)) peer["pre_shared_key"] = psk;
        if (!string.IsNullOrEmpty(reserved))
        {
            var bytes = reserved.Split(',').Select(x => int.TryParse(x.Trim(), out var b) ? b : -1).ToArray();
            if (bytes.Length == 3 && bytes.All(b => b is >= 0 and <= 255))
                peer["reserved"] = new JsonArray(bytes.Select(b => (JsonNode)JsonValue.Create(b)!).ToArray());
        }
        var ob = new JsonObject
        {
            ["type"] = "wireguard",
            ["address"] = Arr(addr),
            ["private_key"] = privateKey,
            ["peers"] = new JsonArray { peer },
            ["mtu"] = int.TryParse(mtu, out var m) && m > 0 ? m : 1408,
        };
        return Finish(name, host, port, "WireGuard", ob, unsupported);
    }

    static Server Socks(string line)
    {
        var u = Url.Split(line);
        var ob = new JsonObject { ["type"] = "socks", ["server"] = u.Host, ["server_port"] = u.Port, ["version"] = "5" };
        var cred = u.User;
        // v2rayN кодирует «логин:пароль» в base64.
        if (cred.Length > 0 && !cred.Contains(':') && B64(cred) is { } dec && dec.Contains(':')) cred = dec;
        if (cred.Contains(':'))
        {
            int c = cred.IndexOf(':');
            ob["username"] = cred[..c];
            ob["password"] = cred[(c + 1)..];
        }
        return Finish(u.Name, u.Host, u.Port, "SOCKS5", ob, null);
    }

    static Server AnyTls(string line)
    {
        var u = Url.Split(line);
        var tls = new JsonObject { ["enabled"] = true, ["server_name"] = u.Q("sni") ?? u.Host };
        if (u.Q("insecure") is "1" or "true") tls["insecure"] = true;
        if (u.Q("fp") is { } fp) tls["utls"] = new JsonObject { ["enabled"] = true, ["fingerprint"] = fp };
        var ob = new JsonObject { ["type"] = "anytls", ["server"] = u.Host, ["server_port"] = u.Port, ["password"] = u.User, ["tls"] = tls };
        return Finish(u.Name, u.Host, u.Port, "AnyTLS", ob, null);
    }

    /// <summary>
    /// Файл WireGuard (.conf) целиком: [Interface] + [Peer].
    /// Конфиги AmneziaWG (с параметрами Jc, S1, H1…) распознаём, но помечаем: их понимает только клиент Amnezia.
    /// </summary>
    public static Server? ParseWireGuardConf(string text, string name)
    {
        var sec = "";
        var iface = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var peer = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.Trim();
            if (l.StartsWith('#') || l.Length == 0) continue;
            if (l.StartsWith('[')) { sec = l.Trim('[', ']').ToLowerInvariant(); continue; }
            int eq = l.IndexOf('=');
            if (eq < 0) continue;
            var k = l[..eq].Trim();
            var v = l[(eq + 1)..].Trim();
            if (sec == "interface") iface[k] = v;
            else if (sec == "peer" && !peer.ContainsKey(k)) peer[k] = v;
        }
        if (!iface.TryGetValue("PrivateKey", out var pk) || !peer.TryGetValue("PublicKey", out var pub) || !peer.TryGetValue("Endpoint", out var ep))
            return null;
        int c = ep.LastIndexOf(':');
        var host = ep[..c].Trim('[', ']');
        int.TryParse(ep[(c + 1)..], out var port);
        bool amnezia = new[] { "Jc", "Jmin", "Jmax", "S1", "S2", "H1", "H2", "H3", "H4" }.Any(iface.ContainsKey);
        var s = WireGuardServer(name, host, port, pk, pub, peer.GetValueOrDefault("PresharedKey"),
            iface.GetValueOrDefault("Address") ?? "10.0.0.2/32", null, iface.GetValueOrDefault("MTU"),
            amnezia ? "AmneziaWG работает только в клиенте Amnezia: ядро sing-box не умеет его маскировку" : null);
        if (amnezia) s.Protocol = "AmneziaWG";
        return s;
    }

    // ---------- общие части ----------

    static JsonObject? Tls(Url u, string sec, string host)
    {
        if (sec is not ("tls" or "reality" or "xtls")) return null;
        var t = new JsonObject { ["enabled"] = true };
        var sni = u.Q("sni") ?? u.Q("peer") ?? u.Q("host") ?? host;
        t["server_name"] = sni.Split(',')[0];
        if (u.Q("allowInsecure") is "1" or "true" || u.Q("insecure") is "1" or "true") t["insecure"] = true;
        var alpn = u.Q("alpn");
        if (alpn != null) t["alpn"] = Arr(alpn.Split(',').Select(a => a.Trim()).Where(a => a.Length > 0));
        var fp = u.Q("fp");
        if (sec == "reality" && fp == null) fp = "chrome";
        if (fp != null) t["utls"] = new JsonObject { ["enabled"] = true, ["fingerprint"] = fp };
        if (sec == "reality")
            t["reality"] = new JsonObject
            {
                ["enabled"] = true,
                ["public_key"] = u.Q("pbk") ?? "",
                ["short_id"] = u.Q("sid") ?? "",
            };
        return t;
    }

    static JsonObject? Transport(string net, string? host, string? path, string? service, string? headerType)
    {
        host = string.IsNullOrWhiteSpace(host) ? null : host;
        path = string.IsNullOrWhiteSpace(path) ? null : path;
        switch (net)
        {
            case "ws":
            {
                var o = new JsonObject { ["type"] = "ws" };
                var p = path ?? "/";
                var m = Regex.Match(p, @"[?&]ed=(\d+)");
                if (m.Success)
                {
                    o["max_early_data"] = int.Parse(m.Groups[1].Value);
                    o["early_data_header_name"] = "Sec-WebSocket-Protocol";
                    p = Regex.Replace(p, @"[?&]ed=\d+", "");
                    if (p.Length == 0) p = "/";
                }
                o["path"] = p;
                if (host != null) o["headers"] = new JsonObject { ["Host"] = host };
                return o;
            }
            case "grpc":
                return new JsonObject { ["type"] = "grpc", ["service_name"] = string.IsNullOrWhiteSpace(service) ? (path ?? "") : service };
            case "http":
            case "h2":
            {
                var o = new JsonObject { ["type"] = "http" };
                if (host != null) o["host"] = Arr(host.Split(',').Select(x => x.Trim()));
                if (path != null) o["path"] = path;
                return o;
            }
            case "httpupgrade":
            {
                var o = new JsonObject { ["type"] = "httpupgrade", ["path"] = path ?? "/" };
                if (host != null) o["host"] = host;
                return o;
            }
            case "tcp":
            case "raw":
                if (headerType == "http")
                {
                    var o = new JsonObject { ["type"] = "http" };
                    if (host != null) o["host"] = Arr(host.Split(',').Select(x => x.Trim()));
                    if (path != null) o["path"] = path;
                    return o;
                }
                return null;
            default:
                return null;
        }
    }

    static string? TransportUnsupported(string net) => net switch
    {
        "tcp" or "raw" or "ws" or "grpc" or "http" or "h2" or "httpupgrade" => null,
        "xhttp" or "splithttp" => "XHTTP не поддерживается ядром sing-box",
        _ => $"Транспорт {net} не поддерживается",
    };

    static string Label(string proto, string sec, string net)
    {
        var parts = new List<string> { proto };
        if (sec == "reality") parts.Add("Reality");
        if (net is not ("tcp" or "raw")) parts.Add(net switch { "ws" => "WS", "grpc" => "gRPC", "httpupgrade" => "HTTPUpgrade", "xhttp" => "XHTTP", _ => net.ToUpperInvariant() });
        if (sec == "tls") parts.Add("TLS");
        return string.Join(" · ", parts);
    }

    static Server Finish(string name, string host, int port, string label, JsonObject ob, string? unsupported)
    {
        if (string.IsNullOrWhiteSpace(host) || port <= 0 || port > 65535)
            throw new FormatException("нет адреса или порта");
        name = string.IsNullOrWhiteSpace(name) ? $"{host}:{port}" : name.Trim();
        var type = ob["type"]!.ToString();
        return new Server
        {
            Tag = "s" + Hash($"{type}|{host}|{port}|{name}"),
            Name = name,
            Protocol = label,
            Host = host,
            Port = port,
            Country = Countries.Detect(name),
            Unsupported = unsupported,
            OutboundJson = ob.ToJsonString(),
        };
    }

    public static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..10].ToLowerInvariant();

    static JsonArray Arr(IEnumerable<string> items) => new(items.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());

    /// <summary>Декодирует обычный и URL-safe base64, без паддинга тоже. null, если это не base64.</summary>
    public static string? B64(string s)
    {
        s = s.Trim().Replace("\r", "").Replace("\n", "").Replace(" ", "").Replace('-', '+').Replace('_', '/');
        if (s.Length == 0) return null;
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
        catch { return null; }
    }

    /// <summary>Разбор ссылки вида scheme://user@host:port?query#name без потерь (System.Uri портит такие строки).</summary>
    public sealed class Url
    {
        public string User = "", Host = "", PortRaw = "", Name = "";
        public int Port;
        public readonly Dictionary<string, string> Query = new(StringComparer.OrdinalIgnoreCase);

        public string? Q(string key) => Query.TryGetValue(key, out var v) && v.Length > 0 ? v : null;

        public static Url Split(string s)
        {
            var u = new Url();
            var rest = s[(s.IndexOf("://", StringComparison.Ordinal) + 3)..];
            int h = rest.IndexOf('#');
            if (h >= 0) { u.Name = Uri.UnescapeDataString(rest[(h + 1)..]); rest = rest[..h]; }
            int qm = rest.IndexOf('?');
            if (qm >= 0)
            {
                foreach (var pair in rest[(qm + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = pair.IndexOf('=');
                    var k = eq >= 0 ? pair[..eq] : pair;
                    var v = eq >= 0 ? pair[(eq + 1)..] : "";
                    u.Query[Uri.UnescapeDataString(k)] = Uri.UnescapeDataString(v);
                }
                rest = rest[..qm];
            }
            rest = rest.TrimEnd('/');
            int at = rest.LastIndexOf('@');
            if (at >= 0) { u.User = Uri.UnescapeDataString(rest[..at]); rest = rest[(at + 1)..]; }

            if (rest.StartsWith('['))
            {
                int e = rest.IndexOf(']');
                u.Host = rest[1..e];
                var after = rest[(e + 1)..];
                if (after.StartsWith(':')) u.PortRaw = after[1..];
            }
            else
            {
                int c = rest.LastIndexOf(':');
                if (c >= 0) { u.Host = rest[..c]; u.PortRaw = rest[(c + 1)..]; }
                else u.Host = rest;
            }
            var digits = new string(u.PortRaw.TakeWhile(char.IsDigit).ToArray());
            int.TryParse(digits, out u.Port);
            return u;
        }
    }
}
