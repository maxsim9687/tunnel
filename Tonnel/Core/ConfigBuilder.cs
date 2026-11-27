using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tonnel.Core;

/// <summary>
/// Собирает config.json для sing-box (формат 1.12+): TUN или локальный прокси,
/// группа выбора сервера, авто-выбор по пингу, DNS через туннель и правила «РФ напрямую».
/// </summary>
public static class ConfigBuilder
{
    public const string TestUrl = "https://www.gstatic.com/generate_204";
    const string GeositeRu = "https://raw.githubusercontent.com/SagerNet/sing-geosite/rule-set/geosite-category-ru.srs";
    const string GeoipRu = "https://raw.githubusercontent.com/SagerNet/sing-geoip/rule-set/geoip-ru.srs";

    /// <param name="xrayPorts">Тег сервера → локальный SOCKS-порт Xray, для серверов, которые идут через Xray.</param>
    public static string Build(Settings s, IReadOnlyList<Server> servers, int clashPort, string secret, int mixedPort,
        IReadOnlyDictionary<string, int>? xrayPorts = null)
    {
        var ports = xrayPorts ?? new Dictionary<string, int>();
        xrayPorts = ports;
        // Сервер, которому нужен Xray, попадает в конфиг только если для него запущен Xray.
        servers = servers.Where(x => x.XrayJson != null ? ports.ContainsKey(x.Tag) : x.OutboundJson.Length > 0).ToList();
        var tags = servers.Select(x => x.Tag).ToList();
        var selected = tags.Contains(s.Selected) ? s.Selected : "auto";

        var outbounds = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "selector",
                ["tag"] = "proxy",
                ["outbounds"] = Arr(new[] { "auto" }.Concat(tags)),
                ["default"] = selected,
                ["interrupt_exist_connections"] = true,
            },
            new JsonObject
            {
                ["type"] = "urltest",
                ["tag"] = "auto",
                ["outbounds"] = Arr(tags),
                ["url"] = TestUrl,
                ["interval"] = "5m",
                ["tolerance"] = 50,
            },
        };
        var endpoints = new JsonArray();
        foreach (var srv in servers)
        {
            JsonObject o = srv.XrayJson != null && xrayPorts.TryGetValue(srv.Tag, out var xp)
                ? new JsonObject { ["type"] = "socks", ["server"] = "127.0.0.1", ["server_port"] = xp, ["version"] = "5" }
                : JsonNode.Parse(srv.OutboundJson)!.AsObject();
            o["tag"] = srv.Tag;
            // WireGuard в sing-box 1.11+ описывается как endpoint, но выбирается в группе как обычный сервер.
            if (o["type"]?.ToString() == "wireguard") endpoints.Add(o);
            else outbounds.Add(o);
        }
        outbounds.Add(new JsonObject { ["type"] = "direct", ["tag"] = "direct" });

        JsonObject inbound = s.Mode == "proxy"
            ? new JsonObject
            {
                ["type"] = "mixed",
                ["tag"] = "mixed-in",
                ["listen"] = "127.0.0.1",
                ["listen_port"] = mixedPort,
            }
            : new JsonObject
            {
                ["type"] = "tun",
                ["tag"] = "tun-in",
                ["interface_name"] = "Tonnel",
                ["address"] = Arr(new[] { "172.19.0.1/30" }),
                ["mtu"] = 9000,
                ["auto_route"] = true,
                ["strict_route"] = true,
                ["stack"] = "mixed",
            };

        var dnsRules = new JsonArray();
        // Адреса самих серверов всегда резолвим напрямую, иначе туннель ждал бы сам себя.
        var serverDomains = servers.Select(x => x.Host)
            .Where(h => !System.Net.IPAddress.TryParse(h, out _)).Distinct().ToList();
        if (serverDomains.Count > 0)
            dnsRules.Add(new JsonObject { ["domain"] = Arr(serverDomains), ["server"] = "dns-direct" });

        var routeRules = new JsonArray
        {
            new JsonObject { ["action"] = "sniff" },
            new JsonObject { ["protocol"] = "dns", ["action"] = "hijack-dns" },
            new JsonObject { ["ip_is_private"] = true, ["outbound"] = "direct" },
        };
        if (xrayPorts.Count > 0)
            // Трафик самого Xray выпускаем мимо туннеля, чтобы не было петли.
            routeRules.Insert(1, new JsonObject { ["process_name"] = Arr(new[] { "xray.exe" }), ["outbound"] = "direct" });
        var ruleSets = new JsonArray();
        if (s.BypassRu)
        {
            var ruDomains = new[] { "ru", "su", "xn--p1ai", "xn--d1acj3b" };
            dnsRules.Add(new JsonObject { ["domain_suffix"] = Arr(ruDomains), ["server"] = "dns-direct" });
            dnsRules.Add(new JsonObject { ["rule_set"] = Arr(new[] { "geosite-ru" }), ["server"] = "dns-direct" });
            routeRules.Add(new JsonObject { ["domain_suffix"] = Arr(ruDomains), ["outbound"] = "direct" });
            routeRules.Add(new JsonObject { ["rule_set"] = Arr(new[] { "geosite-ru", "geoip-ru" }), ["outbound"] = "direct" });
            ruleSets.Add(RuleSet("geosite-ru", GeositeRu));
            ruleSets.Add(RuleSet("geoip-ru", GeoipRu));
        }

        var route = new JsonObject
        {
            ["rules"] = routeRules,
            ["final"] = "proxy",
            ["auto_detect_interface"] = true,
            ["default_domain_resolver"] = "dns-direct",
        };
        if (ruleSets.Count > 0) route["rule_set"] = ruleSets;

        var root = new JsonObject
        {
            ["log"] = new JsonObject { ["level"] = "info", ["timestamp"] = false },
            ["dns"] = new JsonObject
            {
                ["servers"] = new JsonArray
                {
                    new JsonObject { ["type"] = "https", ["tag"] = "dns-remote", ["server"] = s.RemoteDns, ["detour"] = "proxy" },
                    new JsonObject { ["type"] = "udp", ["tag"] = "dns-direct", ["server"] = s.DirectDns },
                },
                ["rules"] = dnsRules,
                ["final"] = "dns-remote",
                ["strategy"] = "ipv4_only",
            },
            ["inbounds"] = new JsonArray { inbound },
            ["outbounds"] = outbounds,
            ["endpoints"] = endpoints,
            ["route"] = route,
            ["experimental"] = new JsonObject
            {
                ["clash_api"] = new JsonObject
                {
                    ["external_controller"] = $"127.0.0.1:{clashPort}",
                    ["secret"] = secret,
                },
                ["cache_file"] = new JsonObject { ["enabled"] = true, ["path"] = "cache.db" },
            },
        };

        return root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    /// <summary>Конфиг Xray: на каждый такой сервер свой локальный SOCKS-вход и свой выход.</summary>
    public static string BuildXray(IReadOnlyList<Server> servers, IReadOnlyDictionary<string, int> ports)
    {
        var inbounds = new JsonArray();
        var outbounds = new JsonArray();
        var rules = new JsonArray();
        int i = 0;
        foreach (var srv in servers)
        {
            if (srv.XrayJson == null || !ports.TryGetValue(srv.Tag, out var port)) continue;
            i++;
            inbounds.Add(new JsonObject
            {
                ["tag"] = $"in-{i}",
                ["listen"] = "127.0.0.1",
                ["port"] = port,
                ["protocol"] = "socks",
                ["settings"] = new JsonObject { ["auth"] = "noauth", ["udp"] = true },
            });
            var ob = JsonNode.Parse(srv.XrayJson)!.AsObject();
            ob["tag"] = $"out-{i}";
            outbounds.Add(ob);
            rules.Add(new JsonObject { ["type"] = "field", ["inboundTag"] = Arr(new[] { $"in-{i}" }), ["outboundTag"] = $"out-{i}" });
        }
        outbounds.Add(new JsonObject { ["tag"] = "direct", ["protocol"] = "freedom" });
        var root = new JsonObject
        {
            ["log"] = new JsonObject { ["loglevel"] = "warning" },
            ["inbounds"] = inbounds,
            ["outbounds"] = outbounds,
            ["routing"] = new JsonObject { ["rules"] = rules },
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    static JsonObject RuleSet(string tag, string url) => new()
    {
        ["type"] = "remote",
        ["tag"] = tag,
        ["format"] = "binary",
        ["url"] = url,
        ["download_detour"] = "direct",
        ["update_interval"] = "7d",
    };

    static JsonArray Arr(IEnumerable<string> items) => new(items.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
}
