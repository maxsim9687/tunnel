using System.Text;
using System.Text.Json.Nodes;
using Tonnel.Core;

// Ключи ниже случайные, но правильного формата: ядра проверяют формат ключей. Никуда не подключаемся.
Console.OutputEncoding = Encoding.UTF8;

// Режим осмотра настоящей подписки: $env:TONNEL_SUB = "<ссылка>"; dotnet run --project vpn-client\Tonnel.Check
// Печатает только названия, протоколы, страны и заголовки — без ключей и паролей.
var realSub = args.Length == 2 && args[0] == "--sub" ? args[1] : Environment.GetEnvironmentVariable("TONNEL_SUB");
if (!string.IsNullOrWhiteSpace(realSub))
{
    var raw = await new HttpClient().SendAsync(new HttpRequestMessage(HttpMethod.Get, realSub)
    {
        Headers = { { "User-Agent", Subscriptions.UserAgent }, { "x-hwid", Subscriptions.DeviceId() }, { "x-device-os", "Windows" } },
    });
    Console.WriteLine($"HTTP {(int)raw.StatusCode}, тип {raw.Content.Headers.ContentType}");
    foreach (var h in raw.Headers.Concat(raw.Content.Headers))
    {
        var v = string.Join(",", h.Value);
        if (h.Key.Equals("profile-title", StringComparison.OrdinalIgnoreCase) && v.StartsWith("base64:")) v += "  →  " + LinkParser.B64(v[7..]);
        if (h.Key.Equals("announce", StringComparison.OrdinalIgnoreCase) && v.StartsWith("base64:")) v += "  →  " + LinkParser.B64(v[7..]);
        if (h.Key is "Set-Cookie") v = "(скрыто)";
        Console.WriteLine($"  {h.Key}: {(v.Length > 160 ? v[..160] + "…" : v)}");
    }
    var bodyText = await raw.Content.ReadAsStringAsync();
    var kind = bodyText.TrimStart().StartsWith('[') ? "JSON Xray (массив)" : bodyText.TrimStart().StartsWith('{') ? "JSON" : bodyText.Contains("://") ? "ссылки текстом" : "base64";
    Console.WriteLine($"тело: {bodyText.Length} байт, формат: {kind}");

    var sub = await Subscriptions.Fetch(realSub, null, true);
    Console.WriteLine($"\nПодписка «{sub.Name}»: серверов {sub.Servers.Count}");
    Console.WriteLine($"  трафик: {(sub.Upload + sub.Download) / 1073741824.0:0.00} из {(sub.Total > 0 ? (sub.Total / 1073741824.0).ToString("0.##") + " ГБ" : "без лимита")}");
    Console.WriteLine($"  срок: {(sub.Expire > 0 ? DateTimeOffset.FromUnixTimeSeconds(sub.Expire).ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "бессрочно")}, обновление каждые {sub.UpdateHours} ч");
    Console.WriteLine($"  поддержка: {sub.SupportUrl ?? "—"}, страница: {sub.WebPage ?? "—"}");
    foreach (var s in sub.Servers)
    {
        var runes = string.Join(" ", s.Name.EnumerateRunes().Where(r => r.Value > 0x2000).Select(r => $"U+{r.Value:X}").Distinct().Take(4));
        Console.WriteLine($"  [{(s.Country == "" ? "??" : s.Country)}] {s.Name}  |  {s.Protocol}  |  {(s.XrayJson != null ? "через Xray" : "sing-box")}{(s.Unsupported != null ? "  |  НЕ ПОДДЕРЖАН: " + s.Unsupported : "")}{(runes.Length > 0 ? "  |  символы " + runes : "")}");
    }

    var core = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tonnel", "core");
    var usable = sub.Servers.Where(s => s.Unsupported == null).ToList();
    var xp = usable.Where(s => s.XrayJson != null).Select((s, i) => (s.Tag, 31000 + i)).ToDictionary(p => p.Tag, p => p.Item2);
    var dir = Path.Combine(Path.GetTempPath(), "tonnel-real");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "config.json"), ConfigBuilder.Build(new Settings(), usable, 9090, "s", 0, xp));
    File.WriteAllText(Path.Combine(dir, "xray.json"), ConfigBuilder.BuildXray(usable, xp));
    foreach (var (exe, a) in new[] { ("sing-box.exe", new[] { "check", "-c", Path.Combine(dir, "config.json") }), ("xray.exe", new[] { "run", "-test", "-c", Path.Combine(dir, "xray.json") }) })
    {
        if (exe == "xray.exe" && xp.Count == 0) continue;
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(core, exe)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var x in a) psi.ArgumentList.Add(x);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        Console.WriteLine($"{exe}: {(p.ExitCode == 0 ? "конфиг принят" : "ОШИБКА " + System.Text.RegularExpressions.Regex.Replace(o, @"\x1B\[[0-9;]*m", "").Trim().Split('\n').Last())}");
    }
    // Конфиги с ключами не оставляем на диске.
    Directory.Delete(dir, true);
    return 0;
}
static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
var pbk = B64Url(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
var wgPriv = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
var wgPub = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
var wgPsk = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
var ssKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
int fails = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) fails++; }

var vless = "vless://11111111-2222-3333-4444-555555555555@nl.example.org:443?type=tcp&security=reality&pbk=" + pbk + "&sid=ab12&sni=www.microsoft.com&fp=chrome&flow=xtls-rprx-vision#%F0%9F%87%B3%F0%9F%87%B1%20Amsterdam";
var xhttp = "vless://11111111-2222-3333-4444-555555555555@us.example.org:443?type=xhttp&security=reality&pbk=" + pbk + "&sid=01&sni=example.com&path=%2Fx&mode=auto#US%20New%20York";
var ws = "vless://11111111-2222-3333-4444-555555555555@de.example.org:443?type=ws&security=tls&host=cdn.example.org&path=%2Fws%3Fed%3D2048&sni=cdn.example.org#Германия";
var trojan = "trojan://p%40ss@pl.example.org:443?sni=pl.example.org#Варшава";
var ss = "ss://" + Convert.ToBase64String(Encoding.UTF8.GetBytes("2022-blake3-aes-128-gcm:" + ssKey)) + "@jp.example.org:8388#Tokyo";
var hy2 = "hysteria2://authpass@fi.example.org:443?sni=fi.example.org&obfs=salamander&obfs-password=xyz&insecure=1#FI-01";
var tuic = "tuic://11111111-2222-3333-4444-555555555555:pw@tr.example.org:443?congestion_control=bbr&alpn=h3&sni=tr.example.org#Istanbul";
var vmessJson = "{\"v\":\"2\",\"ps\":\"Франкфурт VMess\",\"add\":\"de2.example.org\",\"port\":\"443\",\"id\":\"11111111-2222-3333-4444-555555555555\",\"aid\":\"0\",\"net\":\"ws\",\"host\":\"de2.example.org\",\"path\":\"/v\",\"tls\":\"tls\"}";
var vmess = "vmess://" + Convert.ToBase64String(Encoding.UTF8.GetBytes(vmessJson));

var s1 = LinkParser.Parse(vless)!;
var o1 = JsonNode.Parse(s1.OutboundJson)!;
Check(s1.Country == "NL" && s1.Name.Contains("Amsterdam"), $"vless reality: страна {s1.Country}, имя «{s1.Name}», {s1.Protocol}");
Check(o1["tls"]!["reality"]!["public_key"]!.ToString() == pbk && o1["flow"]!.ToString() == "xtls-rprx-vision", "vless reality: ключ и flow");

var s2 = LinkParser.Parse(xhttp)!;
Check(s2.XrayJson != null && s2.OutboundJson == "" && s2.Country == "US", $"vless xhttp идёт через Xray: {s2.Protocol}");

var s3 = LinkParser.Parse(ws)!;
var o3 = JsonNode.Parse(s3.OutboundJson)!;
Check(o3["transport"]!["path"]!.ToString() == "/ws" && (int)o3["transport"]!["max_early_data"]! == 2048 && s3.Country == "DE", "vless ws: early data вынесен из пути");

var s4 = LinkParser.Parse(trojan)!;
Check(JsonNode.Parse(s4.OutboundJson)!["password"]!.ToString() == "p@ss" && s4.Country == "PL", "trojan: пароль раскодирован");

var s5 = LinkParser.Parse(ss)!;
Check(JsonNode.Parse(s5.OutboundJson)!["method"]!.ToString() == "2022-blake3-aes-128-gcm" && s5.Country == "JP", "shadowsocks 2022");

var s6 = LinkParser.Parse(hy2)!;
Check(JsonNode.Parse(s6.OutboundJson)!["obfs"]!["type"]!.ToString() == "salamander" && s6.Country == "FI", "hysteria2 + obfs");

var s7 = LinkParser.Parse(tuic)!;
Check(JsonNode.Parse(s7.OutboundJson)!["uuid"]!.ToString() == "11111111-2222-3333-4444-555555555555" && s7.Country == "TR", "tuic");

var s8 = LinkParser.Parse(vmess)!;
Check(JsonNode.Parse(s8.OutboundJson)!["transport"]!["type"]!.ToString() == "ws" && s8.Country == "DE", "vmess ws tls");

var hy1 = LinkParser.Parse("hysteria://hk.example.org:8443?protocol=udp&auth=secret&peer=hk.example.org&upmbps=30&downmbps=200&obfsParam=xp&insecure=1#Hong%20Kong")!;
var oh1 = JsonNode.Parse(hy1.OutboundJson)!;
Check(oh1["type"]!.ToString() == "hysteria" && (int)oh1["down_mbps"]! == 200 && oh1["obfs"]!.ToString() == "xp" && hy1.Country == "HK", "hysteria v1");

var wg = LinkParser.Parse("wireguard://" + Uri.EscapeDataString(wgPriv) + "@se.example.org:51820?publickey=" + Uri.EscapeDataString(wgPub) + "&address=10.7.0.2%2F32,fd00::2&reserved=1,2,3&mtu=1280#Sweden")!;
var owg = JsonNode.Parse(wg.OutboundJson)!;
Check(owg["type"]!.ToString() == "wireguard" && owg["peers"]![0]!["reserved"]!.AsArray().Count == 3 && owg["address"]!.AsArray()[1]!.ToString() == "fd00::2/128", "wireguard ссылка");

var wgConf = "[Interface]\nPrivateKey = " + wgPriv + "\nAddress = 10.8.0.5/32\nDNS = 1.1.1.1\n\n[Peer]\nPublicKey = " + wgPub + "\nPresharedKey = " + wgPsk + "\nEndpoint = 203.0.113.7:51820\nAllowedIPs = 0.0.0.0/0\n";
var wgl = Subscriptions.ParseBody(wgConf);
Check(wgl.Count == 1 && wgl[0].Unsupported == null && JsonNode.Parse(wgl[0].OutboundJson)!["peers"]![0]!["pre_shared_key"]!.ToString() == wgPsk, "файл WireGuard .conf");
var awg = Subscriptions.ParseBody(wgConf.Replace("DNS = 1.1.1.1", "Jc = 4\nJmin = 40\nJmax = 70\nS1 = 50\nH1 = 1234"));
Check(awg.Count == 1 && awg[0].Unsupported != null && awg[0].Protocol == "AmneziaWG", "AmneziaWG распознан и честно помечен");

var socks = LinkParser.Parse("socks://" + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:pw")) + "@198.51.100.4:1080#Proxy")!;
Check(JsonNode.Parse(socks.OutboundJson)!["username"]!.ToString() == "user", "socks5 с логином");
var anytls = LinkParser.Parse("anytls://pass@at.example.org:443?sni=at.example.org#Austria")!;
Check(JsonNode.Parse(anytls.OutboundJson)!["type"]!.ToString() == "anytls" && anytls.Country == "AT", "anytls");

var wgCfg = JsonNode.Parse(ConfigBuilder.Build(new Settings(), new List<Server> { s1, wg }, 9090, "s", 0))!;
Check(wgCfg["endpoints"]!.AsArray().Count == 1 && wgCfg["outbounds"]![0]!["outbounds"]!.AsArray().Any(t => t!.ToString() == wg.Tag), "WireGuard попадает в endpoints и в группу выбора");

Check(LinkParser.Parse("https://example.org") == null && LinkParser.Parse("мусор") == null, "посторонние строки пропускаются");
Check(Countries.Detect("Russia-01") == "RU" && Countries.Detect("Скорее быстрый") == "", "страна не угадывается по случайным словам");

// Подписка в base64, как её отдаёт большинство панелей.
var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n", vless, xhttp, ws, trojan, ss, hy2, tuic, vmess, "", "# комментарий")));
var list = Subscriptions.ParseBody(b64);
Check(list.Count == 8 && list.Select(x => x.Tag).Distinct().Count() == 8, $"подписка base64: серверов {list.Count}");

// JSON-подписка Xray (массив конфигов с remarks).
var xrayArr = "[{\"remarks\":\"🇫🇮 Helsinki XHTTP\",\"outbounds\":[{\"tag\":\"proxy\",\"protocol\":\"vless\",\"settings\":{\"vnext\":[{\"address\":\"fi2.example.org\",\"port\":443,\"users\":[{\"id\":\"x\",\"encryption\":\"none\"}]}]},\"streamSettings\":{\"network\":\"xhttp\",\"security\":\"reality\",\"realitySettings\":{\"serverName\":\"example.com\",\"fingerprint\":\"chrome\",\"shortId\":\"01\",\"publicKey\":\"" + pbk + "\"},\"xhttpSettings\":{\"path\":\"/x\"}}},{\"tag\":\"direct\",\"protocol\":\"freedom\"}]}]";
var xl = Subscriptions.ParseBody(xrayArr);
Check(xl.Count == 1 && xl[0].XrayJson != null && xl[0].Country == "FI" && xl[0].Protocol.Contains("XHTTP"), $"JSON-подписка Xray: {xl.FirstOrDefault()?.Protocol}");

// Конфиги.
var settings = new Settings { Mode = "tun", Selected = s1.Tag };
var all = list.Concat(xl).ToList();
var xrayPorts = all.Where(x => x.XrayJson != null).Select((x, i) => (x.Tag, Port: 30000 + i)).ToDictionary(p => p.Tag, p => p.Port);
var cfg = JsonNode.Parse(ConfigBuilder.Build(settings, all, 9090, "secret", 0, xrayPorts))!;
var outs = cfg["outbounds"]!.AsArray();
Check(outs[0]!["default"]!.ToString() == s1.Tag && outs.Count == all.Count + 3, "sing-box: группа выбора и все серверы");
Check(cfg["inbounds"]![0]!["type"]!.ToString() == "tun", "sing-box: режим TUN");
Check(outs.Any(o => o!["tag"]!.ToString() == s2.Tag && o["type"]!.ToString() == "socks"), "sing-box: XHTTP-сервер идёт через локальный SOCKS Xray");
Check(cfg["route"]!["rules"]!.AsArray().Any(r => r!["process_name"] != null), "sing-box: трафик xray.exe мимо туннеля");
Check(cfg["route"]!["rule_set"]!.AsArray().Count == 2, "sing-box: правила «РФ напрямую»");
var xcfg = JsonNode.Parse(ConfigBuilder.BuildXray(all, xrayPorts))!;
Check(xcfg["inbounds"]!.AsArray().Count == 2 && xcfg["outbounds"]![0]!["streamSettings"]!["network"]!.ToString() == "xhttp", "Xray: входы и XHTTP-выход");

var proxyCfg = JsonNode.Parse(ConfigBuilder.Build(new Settings { Mode = "proxy", BypassRu = false }, list, 9090, "s", 2080))!;
Check(proxyCfg["inbounds"]![0]!["type"]!.ToString() == "mixed" && proxyCfg["route"]!["rule_set"] == null, "sing-box: режим прокси без правил РФ");

// Если ядро уже скачано — пусть само проверит конфиг.
var outDir = Path.Combine(Path.GetTempPath(), "tonnel-check");
Directory.CreateDirectory(outDir);
// В конфиг для проверки ядром кладём все виды серверов сразу.
var every = all.Concat(new[] { hy1, wg, wgl[0], socks, anytls }).ToList();
File.WriteAllText(Path.Combine(outDir, "config.json"), ConfigBuilder.Build(settings, every, 9090, "secret", 0, xrayPorts));
File.WriteAllText(Path.Combine(outDir, "config-proxy.json"), ConfigBuilder.Build(new Settings { Mode = "proxy", BypassRu = false }, every, 9090, "s", 2080, xrayPorts));
File.WriteAllText(Path.Combine(outDir, "xray.json"), ConfigBuilder.BuildXray(every, xrayPorts));
Console.WriteLine($"конфиги записаны в {outDir}");

// ---------- Загрузка подписки по HTTP, как с панели бота ----------
{
    var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    probe.Start();
    int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();
    var http = new System.Net.HttpListener();
    http.Prefixes.Add($"http://127.0.0.1:{port}/");
    http.Start();
    var expire = DateTimeOffset.UtcNow.AddDays(28).ToUnixTimeSeconds();
    string? seenHwid = null;
    var serve = Task.Run(async () =>
    {
        for (int i = 0; i < 3; i++)
        {
            var ctx = await http.GetContextAsync();
            var ua = ctx.Request.UserAgent ?? "";
            seenHwid ??= ctx.Request.Headers["x-hwid"];
            string body;
            if (ctx.Request.Url!.AbsolutePath.StartsWith("/html") && ua.StartsWith("Tunnel"))
            {
                body = "<!doctype html><html><body>Откройте ссылку в приложении</body></html>";
                ctx.Response.ContentType = "text/html";
            }
            else if (ctx.Request.Url.AbsolutePath.StartsWith("/html"))
                body = xrayArr; // панель отдала клиенту-ядру JSON Xray
            else
            {
                body = b64;
                ctx.Response.Headers["subscription-userinfo"] = $"upload=1073741824; download=39728447488; total=107374182400; expire={expire}";
                ctx.Response.Headers["profile-title"] = "base64:" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Моя подписка"));
                ctx.Response.Headers["profile-update-interval"] = "6";
                ctx.Response.Headers["support-url"] = "https://t.me/example_support_bot";
            }
            var bytes = Encoding.UTF8.GetBytes(body);
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        }
    });

    var sub = await Subscriptions.Fetch($"http://127.0.0.1:{port}/sub/abc");
    Check(sub.Name == "Моя подписка" && sub.Servers.Count == 8, $"подписка по HTTP: «{sub.Name}», серверов {sub.Servers.Count}");
    Check(sub.Total == 107374182400 && sub.Upload + sub.Download == 40802189312 && sub.Expire == expire && sub.UpdateHours == 6,
        $"трафик {(sub.Upload + sub.Download) / 1e9:0.0} из {sub.Total / 1e9:0} ГБ, срок {DateTimeOffset.FromUnixTimeSeconds(sub.Expire):dd.MM}, обновление каждые {sub.UpdateHours} ч");
    Check(sub.SupportUrl == "https://t.me/example_support_bot", "ссылка на поддержку");
    Check(seenHwid is { Length: > 10 }, "панель получила анонимный ID устройства (x-hwid)");

    var sub2 = await Subscriptions.Fetch($"http://127.0.0.1:{port}/html/abc");
    Check(sub2.Servers.Count == 1 && sub2.Servers[0].XrayJson != null, "панель показала HTML-страницу — повтор как ядро, получен JSON Xray");
    await serve;
    http.Stop();

    try { await Subscriptions.Fetch("ftp://example.org/x"); Check(false, "не-https ссылка отклоняется"); }
    catch (InvalidOperationException) { Check(true, "не-https ссылка отклоняется с понятной ошибкой"); }
}

// ---------- Обновления с живого сайта ----------
if (Environment.GetEnvironmentVariable("TONNEL_LIVE") == "1")
{
    // Проверка запущена как версия 0.1.0: обновлений быть не должно, а лента должна читаться.
    try
    {
        var upd = await Updater.Check();
        Check(upd == null, $"лента vpn.maxsim.space читается, для версии {Updater.Current.ToString(3)} обновлений нет");
    }
    catch (Exception ex) { Check(false, "лента обновлений: " + ex.Message); }
}

// ---------- Проверка конфигов самими ядрами ----------
var coreDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tonnel", "core");
string RunCore(string exe, params string[] args)
{
    var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(coreDir, exe)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var a in args) psi.ArgumentList.Add(a);
    using var p = System.Diagnostics.Process.Start(psi)!;
    var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
    p.WaitForExit();
    return (p.ExitCode == 0 ? "OK" : "FAIL") + " " + System.Text.RegularExpressions.Regex.Replace(output, @"\x1B\[[0-9;]*m", "").Trim();
}
if (File.Exists(Path.Combine(coreDir, "sing-box.exe")))
{
    foreach (var name in new[] { "config.json", "config-proxy.json" })
    {
        var r = RunCore("sing-box.exe", "check", "-c", Path.Combine(outDir, name));
        Check(r.StartsWith("OK"), $"sing-box принял {name}" + (r.StartsWith("OK") ? "" : ": " + r[5..]));
    }
}
else Console.WriteLine("пропуск: sing-box.exe не скачан");
if (File.Exists(Path.Combine(coreDir, "xray.exe")))
{
    var r = RunCore("xray.exe", "run", "-test", "-c", Path.Combine(outDir, "xray.json"));
    Check(r.StartsWith("OK"), "Xray принял xray.json" + (r.StartsWith("OK") ? "" : ": " + r.Split('\n').Last()));
}
else Console.WriteLine("пропуск: xray.exe не скачан");

Console.WriteLine(fails == 0 ? "\nВсе проверки пройдены." : $"\nОшибок: {fails}");
return fails == 0 ? 0 : 1;
