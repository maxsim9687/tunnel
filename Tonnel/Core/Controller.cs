using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Tonnel.Core;

/// <summary>
/// Мозг приложения: принимает команды интерфейса, запускает ядра, обновляет подписки,
/// меряет пинг и шлёт интерфейсу состояние.
/// </summary>
public sealed class Controller
{
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    static readonly string[] Themes = { "terminal", "route", "glass", "oled", "tiles" };

    readonly Action<string> _post;
    readonly CoreRunner _sing = new(), _xray = new();
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly ConcurrentDictionary<string, int> _pings = new();
    readonly List<string> _logs = new(), _pendingLogs = new();
    readonly object _logGate = new();
    readonly System.Threading.Timer _autoUpdate, _logFlush;

    ClashApi? _api;
    CancellationTokenSource? _statsCts;
    string _status = "off";
    object? _error;
    DateTime? _since;
    string _runMode = "tun";
    int _mixedPort;
    string? _autoNow, _singVer, _xrayVer, _pendingImport;
    bool _busy, _pinging, _uiReady;
    long _up, _down, _totUp, _totDown;

    public AppState State { get; }
    public bool IsActive => _status is "on" or "connecting";

    public Action<string>? WindowCommand;
    public Action<bool>? StatusChanged;
    public Action? ElevateRequested;
    public Action? AttentionNeeded;
    public Func<string>? ReadClipboard;
    public Action<string>? ThemeBackground;
    /// <summary>Обновление скачано и проверено: программа должна закрыться и запустить установщик.</summary>
    public Action<string>? UpdateReady;

    // ---------- обновления программы ----------

    UpdateInfo? _update;
    double? _updProgress;
    bool _updChecking;
    string? _updError;
    DateTime _updCheckedAt = DateTime.MinValue;
    System.Threading.Timer? _updTimer;

    void StartUpdateChecks()
    {
        // Первая проверка через 15 секунд после запуска, дальше раз в 6 часов.
        _updTimer = new System.Threading.Timer(_ => { if (State.Settings.AutoCheckUpdates) _ = CheckUpdate(false); },
            null, TimeSpan.FromSeconds(15), TimeSpan.FromHours(6));
    }

    async Task CheckUpdate(bool manual)
    {
        if (_updChecking || _updProgress != null) return;
        _updChecking = true;
        _updError = null;
        if (manual) PushState();
        try
        {
            _update = await Updater.Check();
            _updCheckedAt = DateTime.Now;
            if (_update != null) AppLog.Write($"доступно обновление {_update.Version}");
            if (manual) Toast(_update == null ? $"Установлена последняя версия {Updater.Current.ToString(3)}." : $"Доступна версия {_update.Version.ToString(3)}.", "ok");
        }
        catch (Exception ex)
        {
            _updError = Friendly(ex);
            if (manual) Toast("Не удалось проверить обновления: " + _updError, "error");
        }
        finally
        {
            _updChecking = false;
            PushState();
        }
    }

    async Task InstallUpdate()
    {
        var u = _update;
        if (u == null || _updProgress != null) return;
        if (!Updater.IsInstalled)
        {
            // Запущено не из установленной копии (например, из папки сборки) — отправим на сайт.
            Platform.OpenUrl(Updater.Page);
            Toast("Эта копия не установлена — скачайте установщик на сайте.");
            return;
        }
        _updProgress = 0;
        PushState();
        double last = 0;
        try
        {
            var file = await Updater.Download(u, p =>
            {
                _updProgress = p;
                if (p - last >= 0.02 || p >= 1) { last = p; Post(new { type = "updProgress", p }); }
            }, CancellationToken.None);
            AppLog.Write($"обновление {u.Version} скачано и проверено, запускаю установку");
            Toast("Устанавливаю обновление, программа перезапустится…", "ok");
            await Task.Delay(800);
            UpdateReady?.Invoke(file);
        }
        catch (Exception ex)
        {
            _updProgress = null;
            _updError = Friendly(ex);
            Toast("Обновление не удалось: " + _updError, "error");
            PushState();
        }
    }

    public Controller(AppState state, Action<string> post)
    {
        State = state;
        _post = post;
        _sing.Line += l => Log(l);
        _xray.Line += l => Log("xray: " + l);
        _sing.Died += () => _ = OnCoreDied("sing-box", _sing.LastError);
        _xray.Died += () => _ = OnCoreDied("Xray", _xray.LastError);
        // Первая проверка через 8 с после запуска (обновление при старте), дальше каждые 10 минут.
        _autoUpdate = new System.Threading.Timer(_ => _ = AutoUpdate(), null, TimeSpan.FromSeconds(8), TimeSpan.FromMinutes(10));
        _logFlush = new System.Threading.Timer(_ => FlushLogs(), null, 500, 500);
        _ = DetectCores();
        _ = RefreshService();
        Updater.Cleanup();
        StartUpdateChecks();
    }

    // ---------- команды интерфейса ----------

    public void Handle(string json)
    {
        JsonElement m;
        try { using var doc = JsonDocument.Parse(json); m = doc.RootElement.Clone(); }
        catch { return; }
        string? Str(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        switch (Str("type"))
        {
            case "init":
                _uiReady = true;
                PushState();
                lock (_logGate) Post(new { type = "log", lines = _logs.ToArray(), reset = true });
                if (_pendingImport != null) { Post(new { type = "importAsk", text = _pendingImport }); _pendingImport = null; }
                break;
            case "connect": _ = Connect(); break;
            case "disconnect": _ = Disconnect(); break;
            case "toggle": _ = IsActive ? Disconnect() : Connect(); break;
            case "select": _ = Select(Str("tag") ?? "auto"); break;
            case "mode": _ = SetMode(Str("mode")); break;
            case "addSub": _ = AddFromText(Str("text") ?? ""); break;
            case "updateSub": _ = UpdateSub(Str("id")); break;
            case "updateAll": _ = UpdateAll(false); break;
            case "removeSub": RemoveSub(Str("id")); break;
            case "useSub": _ = UseSub(Str("id")); break;
            case "ping": _ = PingAll(); break;
            case "setting":
                if (m.TryGetProperty("value", out var val)) _ = SetSetting(Str("key"), val);
                break;
            case "win": WindowCommand?.Invoke(Str("a") ?? ""); break;
            case "themeBg":
                var bg = Str("bg") ?? "#000000";
                ThemeBackground?.Invoke(bg);
                if (State.Settings.ThemeBg != bg) { State.Settings.ThemeBg = bg; Store.Save(State); }
                break;
            case "paste": Post(new { type = "clipboard", text = ReadClipboard?.Invoke() ?? "" }); break;
            case "openUrl": Platform.OpenUrl(Str("url") ?? ""); break;
            case "openCoreDir": OpenCoreDir(); break;
            case "elevate": ElevateRequested?.Invoke(); break;
            case "checkUpdate": _ = CheckUpdate(true); break;
            case "installService": _ = ServiceAction(true); break;
            case "removeService": _ = ServiceAction(false); break;
            case "installUpdate": _ = InstallUpdate(); break;
            case "clearError":
                _error = null;
                if (_status == "error") _status = "off";
                PushState();
                break;
        }
    }

    /// <summary>Ссылка пришла снаружи (tonnel://, аргумент запуска) — спросим пользователя, а не добавим молча.</summary>
    public void Import(string text)
    {
        if (_uiReady) Post(new { type = "importAsk", text });
        else _pendingImport = text;
    }

    public void Toast(string text, string kind = "info") => Post(new { type = "toast", text, kind });

    // ---------- подключение ----------

    IEnumerable<Server> AllServers() => State.Subs.SelectMany(s => s.Servers);

    // ---------- несколько подписок ----------

    /// <summary>Подписка, которой пользуются сейчас; если выбранной нет — первая.</summary>
    Subscription? ActiveSub()
    {
        var s = State.Subs.FirstOrDefault(x => x.Id == State.Settings.ActiveSub) ?? State.Subs.FirstOrDefault();
        if (s != null && State.Settings.ActiveSub != s.Id) State.Settings.ActiveSub = s.Id;
        return s;
    }

    IEnumerable<Server> ActiveServers() => ActiveSub()?.Servers ?? Enumerable.Empty<Server>();

    /// <summary>Выбранный сервер, проверенный на принадлежность активной подписке.</summary>
    string SelectedFor(Subscription? sub, string? tag) =>
        tag != null && tag != "auto" && sub != null && sub.Servers.Any(s => s.Tag == tag) ? tag : "auto";

    /// <summary>Переключение подписки: у каждой свои серверы, трафик и срок. Подключение переносится на неё.</summary>
    async Task UseSub(string? id)
    {
        var next = State.Subs.FirstOrDefault(s => s.Id == id);
        var cur = ActiveSub();
        if (next == null || next == cur) { PushState(); return; }
        var st = State.Settings;
        if (cur != null) st.SelectedBySub[cur.Id] = st.Selected;
        st.ActiveSub = next.Id;
        st.Selected = SelectedFor(next, st.SelectedBySub.GetValueOrDefault(next.Id));
        _autoNow = null;
        Store.Save(State);
        Log($"подписка: {next.Name}");
        if (IsActive)
        {
            Toast($"Переключаюсь на «{next.Name}»…");
            await Disconnect();
            await Connect();
        }
        else
        {
            Toast($"Подписка «{next.Name}»: серверов {next.Servers.Count}.", "ok");
            PushState();
        }
        _ = PingAll();
    }

    string? Unusable(Server s, bool xrayFound) =>
        s.Unsupported ?? (s.XrayJson != null && !xrayFound ? "Нужно ядро Xray (xray.exe в папке core)" : null)
        ?? (s.XrayJson == null && s.OutboundJson.Length == 0 ? "Неизвестный формат сервера" : null);

    public async Task Connect()
    {
        await _gate.WaitAsync();
        try
        {
            if (IsActive) return;
            var singExe = CoreRunner.FindCore();
            if (singExe == null)
            {
                Fail("noCore", "Не найдено ядро sing-box. Запустите scripts\\get-cores.ps1 или положите sing-box.exe в папку core.");
                return;
            }
            var xrayExe = CoreRunner.FindCore("xray.exe");
            var active = ActiveSub();
            var servers = ActiveServers().Where(s => Unusable(s, xrayExe != null) == null).ToList();
            if (servers.Count == 0)
            {
                Fail("noServers", ActiveServers().Any()
                    ? "Ни один сервер не подходит: для этой подписки нужно ядро Xray. Запустите scripts\\get-cores.ps1."
                    : active != null ? $"В подписке «{active.Name}» нет серверов. Обновите её или выберите другую."
                    : "Сначала добавьте подписку: ссылку выдаёт Telegram-бот.");
                return;
            }
            var st = State.Settings;
            if (Platform.ProxyOnly) st.Mode = "proxy"; // Tunnel Proxy умеет только системный прокси
            // TUN без прав администратора — через службу (её ставят один раз, как у Amnezia).
            bool viaService = st.Mode == "tun" && !Platform.IsAdmin;
            if (viaService && await TunServiceClient.Call(new { cmd = "status" }) == null)
            {
                if (TunServiceClient.Installed())
                    Fail("serviceDown", "Служба TUN установлена, но не отвечает. Переустановите её в настройках или перезагрузите компьютер.");
                else
                    Fail("needService", "Для режима TUN без прав администратора нужна служба TUN. Её ставят один раз — Windows спросит разрешение.");
                return;
            }

            _status = "connecting";
            _error = null;
            PushState();

            Directory.CreateDirectory(AppPaths.Work);
            var xrayPorts = new Dictionary<string, int>();
            foreach (var s in servers.Where(s => s.XrayJson != null)) xrayPorts[s.Tag] = Platform.FreePort();
            int clashPort = Platform.FreePort();
            var secret = Guid.NewGuid().ToString("N");
            _mixedPort = st.Mode == "proxy" ? (Platform.PortFree(st.MixedPort) ? st.MixedPort : Platform.FreePort()) : 0;

            var singJson = ConfigBuilder.Build(st, servers, clashPort, secret, _mixedPort, xrayPorts);
            var xrayJson = xrayPorts.Count > 0 ? ConfigBuilder.BuildXray(servers, xrayPorts) : null;
            Log($"запуск: режим {(st.Mode == "tun" ? "TUN" : "системный прокси")}{(viaService ? " через службу" : "")}, серверов {servers.Count}" + (xrayPorts.Count > 0 ? $", через Xray {xrayPorts.Count}" : ""));
            _viaService = viaService;
            if (viaService)
            {
                _svcLogFrom = (await TunServiceClient.Call(new { cmd = "logs", from = int.MaxValue }))?.GetProperty("next").GetInt32() ?? 0;
                var r = await TunServiceClient.Call(new { cmd = "start", sing = singJson, xray = xrayJson }, 10000);
                if (r is not { } ok0 || !ok0.GetProperty("ok").GetBoolean())
                {
                    var why = r is { } e && e.TryGetProperty("error", out var er) ? er.GetString() : "служба не ответила";
                    StopCores();
                    Fail("coreExit", "Служба TUN не смогла подключиться: " + why);
                    return;
                }
            }
            else
            {
                await File.WriteAllTextAsync(AppPaths.Config, singJson);
                if (xrayJson != null)
                {
                    var xcfg = Path.Combine(AppPaths.Work, "xray.json");
                    await File.WriteAllTextAsync(xcfg, xrayJson);
                    _xray.Start(xrayExe!, new[] { "run", "-c", xcfg }, AppPaths.Work);
                }
                _sing.Start(singExe, new[] { "run", "-c", AppPaths.Config, "-D", AppPaths.Work }, AppPaths.Work);
            }

            _api?.Dispose();
            _api = new ClashApi(clashPort, secret);
            // Первый запуск качает списки «РФ напрямую», поэтому ждём подольше.
            var deadline = DateTime.UtcNow.AddSeconds(30);
            bool ok = false;
            string? svcErr = null;
            for (int n = 0; DateTime.UtcNow < deadline; n++)
            {
                if (viaService)
                {
                    if (n % 4 == 0 && await TunServiceClient.Call(new { cmd = "status" }) is { } s0 && !s0.GetProperty("running").GetBoolean())
                    {
                        svcErr = s0.TryGetProperty("lastError", out var le) ? le.GetString() : null;
                        break;
                    }
                }
                else if (!_sing.Running) break;
                if (await _api.Alive()) { ok = true; break; }
                await Task.Delay(300);
            }
            if (!ok)
            {
                await PullServiceLogs();
                var err = viaService ? svcErr ?? "ядро не ответило за 30 секунд"
                    : _sing.LastError ?? (_sing.Running ? "ядро не ответило за 30 секунд" : "ядро сразу завершилось");
                StopCores();
                Fail("coreExit", "Не удалось подключиться: " + Short(err));
                return;
            }

            if (st.Mode == "proxy")
            {
                SystemProxy.Enable(_mixedPort, State);
                Store.Save(State);
            }
            _runMode = st.Mode;
            _since = DateTime.UtcNow;
            _status = "on";
            _up = _down = _totUp = _totDown = 0;
            StartStats();
            PushState();
            StatusChanged?.Invoke(true);
            _ = PingAll();
        }
        catch (Exception ex)
        {
            StopCores();
            Fail("coreExit", "Не удалось подключиться: " + ex.Message);
        }
        finally { _gate.Release(); }
    }

    public async Task Disconnect()
    {
        await _gate.WaitAsync();
        try
        {
            StopAll();
            _status = "off";
            _error = null;
            PushState();
            StatusChanged?.Invoke(false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Синхронная остановка при выходе из программы.</summary>
    public void Shutdown()
    {
        StopAll();
        _status = "off";
        try { Store.Save(State); } catch { }
    }

    void StopAll()
    {
        _statsCts?.Cancel();
        _statsCts = null;
        StopCores();
        if (State.ProxyWasSet)
        {
            try { SystemProxy.Restore(State); } catch { }
            try { Store.Save(State); } catch { }
        }
        _since = null;
        _up = _down = 0;
        _autoNow = null;
    }

    bool _viaService;
    int _svcLogFrom;

    /// <summary>Журнал службы — в общий журнал программы (тема «Терминал» его показывает).</summary>
    async Task PullServiceLogs()
    {
        if (!_viaService) return;
        if (await TunServiceClient.Call(new { cmd = "logs", from = _svcLogFrom }) is not { } r) return;
        foreach (var l in r.GetProperty("lines").EnumerateArray()) Log("служба: " + l.GetString());
        _svcLogFrom = r.GetProperty("next").GetInt32();
    }

    void StopCores()
    {
        if (_viaService)
        {
            // Блокирующий вызов из потока окна не должен ждать сам себя — уходим в пул потоков.
            try { Task.Run(() => TunServiceClient.Call(new { cmd = "stop" })).Wait(4000); } catch { }
            _viaService = false;
        }
        _sing.Stop();
        _xray.Stop();
        _api?.Dispose();
        _api = null;
    }

    async Task OnCoreDied(string name, string? lastError) =>
        await Recover($"ядро {name} неожиданно завершилось" + (lastError != null ? ": " + Short(lastError) : ""));

    // ---------- служба TUN ----------

    bool _svcInstalled, _svcBusy;
    string? _svcVersion;

    async Task RefreshService()
    {
        if (Platform.ProxyOnly) return;
        _svcInstalled = TunServiceClient.Installed();
        _svcVersion = _svcInstalled && await TunServiceClient.Call(new { cmd = "status" }) is { } s ? s.GetProperty("version").GetString() : null;
        PushState();
    }

    async Task ServiceAction(bool install)
    {
        if (Platform.ProxyOnly || _svcBusy) return;
        if (!install && _viaService && IsActive) await Disconnect();
        _svcBusy = true;
        PushState();
        int rc = await Platform.RunElevatedAndWait(install ? "--install-service" : "--uninstall-service");
        _svcBusy = false;
        await RefreshService();
        if (rc == -1) { Toast("Windows не дал разрешение — служба не " + (install ? "установлена." : "удалена."), "error"); return; }
        if (rc != 0) { Toast("Не получилось " + (install ? "установить" : "удалить") + " службу. Подробности в журнале программы.", "error"); return; }
        Toast(install ? "Служба TUN установлена: режим TUN работает без прав администратора." : "Служба TUN удалена.", "ok");
        if (install && _error != null && _status == "error") { _error = null; _status = "off"; await Connect(); }
    }

    // ---------- самовосстановление ----------

    int _recoveries;
    DateTime _recoveryWindow = DateTime.MinValue;

    /// <summary>
    /// Связь пропала (ядро упало, перестало отвечать, компьютер проснулся без сети):
    /// тихо переподключаемся до трёх раз за 5 минут, и только потом показываем ошибку.
    /// </summary>
    async Task Recover(string reason)
    {
        await _gate.WaitAsync();
        int attempt;
        try
        {
            if (_status != "on") return; // во время подключения это заметит Connect
            StopAll();
            if (DateTime.UtcNow - _recoveryWindow > TimeSpan.FromMinutes(5)) { _recoveries = 0; _recoveryWindow = DateTime.UtcNow; }
            if (_recoveries >= 3)
            {
                Fail("coreExit", "Связь несколько раз обрывалась, переподключение не помогло: " + reason);
                return;
            }
            attempt = ++_recoveries;
            Log($"восстановление {attempt}/3: {reason}");
            AppLog.Write($"восстановление {attempt}/3: {reason}");
            _status = "connecting";
            PushState();
        }
        finally { _gate.Release(); }

        await Task.Delay(1000 * attempt);
        _status = "off"; // Connect начинает только из выключенного состояния
        await Connect();
        if (_status == "on") Toast("Связь восстановлена.", "ok");
    }

    /// <summary>Компьютер проснулся или сеть вернулась: проверим, что туннель жив.</summary>
    public async Task CheckHealth(string why)
    {
        if (_status != "on" || _api == null) return;
        await Task.Delay(2500);
        if (_status == "on" && _api != null && !await _api.Alive() && !await _api.Alive())
            await Recover(why);
    }

    void Fail(string code, string text)
    {
        _status = "error";
        _error = new { code, text };
        Log("ошибка: " + text);
        AppLog.Write("ошибка: " + text);
        PushState();
        StatusChanged?.Invoke(false);
        AttentionNeeded?.Invoke();
    }

    static string Short(string s)
    {
        s = s.Trim();
        int i = s.IndexOf("FATAL", StringComparison.Ordinal);
        if (i < 0) i = s.IndexOf("ERROR", StringComparison.Ordinal);
        if (i >= 0) s = s[i..];
        return s.Length > 240 ? s[..240] + "…" : s;
    }

    async Task Select(string tag)
    {
        var sub = ActiveSub();
        tag = SelectedFor(sub, tag);
        State.Settings.Selected = tag;
        if (sub != null) State.Settings.SelectedBySub[sub.Id] = tag;
        Store.Save(State);
        if (_status == "on" && _api != null)
        {
            if (await _api.Select(tag)) Log($"выбран сервер: {NameOf(tag)}");
            else Toast("Не удалось переключить сервер на лету, переподключаюсь.");
        }
        PushState();
    }

    async Task SetMode(string? mode)
    {
        if (mode is not ("tun" or "proxy")) return;
        if (Platform.ProxyOnly && mode == "tun") { Toast("Tunnel Proxy работает только как системный прокси. Для TUN скачайте обычную версию Tunnel."); return; }
        State.Settings.Mode = mode;
        Store.Save(State);
        if (IsActive && _runMode != mode) { await Disconnect(); await Connect(); }
        else PushState();
    }

    async Task SetSetting(string? key, JsonElement v)
    {
        var s = State.Settings;
        bool reconnect = false;
        switch (key)
        {
            case "theme" when v.ValueKind == JsonValueKind.String && Themes.Contains(v.GetString()):
                s.Theme = v.GetString()!;
                break;
            case "bypassRu" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.BypassRu = v.GetBoolean();
                reconnect = true;
                break;
            case "autoStart" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.AutoStart = v.GetBoolean();
                try { Platform.SetAutoStart(s.AutoStart); } catch (Exception ex) { Toast("Не удалось изменить автозапуск: " + ex.Message, "error"); }
                break;
            case "autoConnect" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.AutoConnect = v.GetBoolean();
                break;
            case "closeToTray" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.CloseToTray = v.GetBoolean();
                break;
            case "sendHwid" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.SendHwid = v.GetBoolean();
                break;
            case "autoCheckUpdates" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.AutoCheckUpdates = v.GetBoolean();
                break;
            case "autoUpdateSubs" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.AutoUpdateSubs = v.GetBoolean();
                break;
            case "updateOnStart" when v.ValueKind is JsonValueKind.True or JsonValueKind.False:
                s.UpdateOnStart = v.GetBoolean();
                break;
            case "updateIntervalHours" when v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var h) && h is 0 or 1 or 3 or 6 or 12 or 24:
                s.UpdateIntervalHours = h;
                break;
            default:
                return;
        }
        Store.Save(State);
        if (reconnect && _status == "on") { await Disconnect(); await Connect(); }
        else PushState();
    }

    // ---------- подписки ----------

    async Task AddFromText(string text)
    {
        text = text.Trim();
        if (text.Length == 0) { Toast("Вставьте ссылку на подписку или ключ.", "error"); return; }
        _busy = true;
        PushState();
        try
        {
            if (text.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !text.Contains('\n'))
            {
                var existing = State.Subs.FirstOrDefault(s => string.Equals(s.Url, text, StringComparison.OrdinalIgnoreCase));
                var sub = await Subscriptions.Fetch(text, existing, State.Settings.SendHwid);
                if (existing == null)
                {
                    State.Subs.Add(sub);
                    // Новую подписку сразу показываем, если не подключены (иначе не рвём связь).
                    if (!IsActive || State.Subs.Count == 1) { State.Settings.ActiveSub = sub.Id; State.Settings.Selected = "auto"; }
                    else Toast($"«{sub.Name}» добавлена. Переключиться на неё можно в списке подписок.");
                }
                Toast($"Подписка «{sub.Name}» {(existing == null ? "добавлена" : "обновлена")}: серверов {sub.Servers.Count}.", "ok");
            }
            else
            {
                var servers = Subscriptions.ParseBody(text);
                if (servers.Count == 0)
                    throw new InvalidOperationException("Не получилось разобрать ни одной ссылки. Подходят https://-подписки, ключи vless://, vmess://, trojan://, ss://, hysteria://, hysteria2://, tuic://, wireguard://, socks://, anytls:// и файл WireGuard .conf.");
                var manual = State.Subs.FirstOrDefault(s => s.Url == "");
                if (manual == null)
                {
                    manual = new Subscription { Id = "manual", Name = "Мои ключи", UpdatedAt = DateTime.UtcNow };
                    State.Subs.Add(manual);
                    if (!IsActive || State.Subs.Count == 1) { State.Settings.ActiveSub = manual.Id; State.Settings.Selected = "auto"; }
                }
                foreach (var s in servers) s.SubId = manual.Id;
                manual.Servers.AddRange(servers.Where(n => manual.Servers.All(o => o.Tag != n.Tag)));
                Subscriptions.Dedupe(manual.Servers);
                Toast($"Добавлено ключей: {servers.Count}.", "ok");
            }
            Store.Save(State);
            if (_status == "on") Toast("Новые серверы появятся после переподключения.");
        }
        catch (Exception ex) { Toast(Friendly(ex), "error"); }
        finally
        {
            _busy = false;
            PushState();
        }
        _ = PingAll();
    }

    static string Friendly(Exception ex) => ex switch
    {
        TaskCanceledException => "Сервер подписки не ответил вовремя. Проверьте интернет и попробуйте ещё раз.",
        HttpRequestException => "Не удалось загрузить подписку: нет связи с сервером.",
        JsonException => "Подписка пришла в непонятном формате.",
        _ => ex.Message,
    };

    async Task UpdateSub(string? id)
    {
        var sub = State.Subs.FirstOrDefault(s => s.Id == id);
        if (sub == null || sub.Url == "") return;
        _busy = true;
        PushState();
        try
        {
            await Subscriptions.Fetch(sub.Url, sub, State.Settings.SendHwid);
            Toast($"«{sub.Name}» обновлена: серверов {sub.Servers.Count}.", "ok");
        }
        catch (Exception ex)
        {
            sub.LastError = Friendly(ex);
            Toast(sub.LastError, "error");
        }
        finally
        {
            _busy = false;
            Store.Save(State);
            PushState();
        }
    }

    async Task UpdateAll(bool quiet)
    {
        var subs = State.Subs.Where(s => s.Url != "").ToList();
        if (subs.Count == 0) { if (!quiet) Toast("Нет подписок для обновления."); return; }
        _busy = true;
        PushState();
        int ok = 0;
        foreach (var sub in subs)
        {
            try { await Subscriptions.Fetch(sub.Url, sub, State.Settings.SendHwid); ok++; }
            catch (Exception ex) { sub.LastError = Friendly(ex); }
        }
        _busy = false;
        Store.Save(State);
        PushState();
        if (!quiet) Toast(ok == subs.Count ? "Подписки обновлены." : $"Обновлено {ok} из {subs.Count}. Ошибка указана у подписки.", ok == subs.Count ? "ok" : "error");
    }

    /// <summary>Через сколько часов обновлять подписку: выбор в настройках или то, что задала панель.</summary>
    int IntervalFor(Subscription s) =>
        State.Settings.UpdateIntervalHours > 0 ? State.Settings.UpdateIntervalHours : Math.Max(1, s.UpdateHours);

    bool _startUpdateDone;

    async Task AutoUpdate()
    {
        if (_busy) return;
        var st = State.Settings;
        bool onStart = !_startUpdateDone && st.UpdateOnStart;
        _startUpdateDone = true;
        if (onStart) { await UpdateAll(true); return; }
        if (!st.AutoUpdateSubs) return;
        var due = State.Subs.Any(s => s.Url != "" && (s.UpdatedAt == null || DateTime.UtcNow - s.UpdatedAt > TimeSpan.FromHours(IntervalFor(s))));
        if (due) await UpdateAll(true);
    }

    void RemoveSub(string? id)
    {
        var sub = State.Subs.FirstOrDefault(s => s.Id == id);
        if (sub == null) return;
        bool wasActive = ActiveSub() == sub;
        State.Subs.Remove(sub);
        State.Settings.SelectedBySub.Remove(sub.Id);
        if (wasActive)
        {
            var next = State.Subs.FirstOrDefault();
            State.Settings.ActiveSub = next?.Id ?? "";
            State.Settings.Selected = SelectedFor(next, next == null ? null : State.Settings.SelectedBySub.GetValueOrDefault(next.Id));
        }
        Store.Save(State);
        Toast($"«{sub.Name}» удалена.");
        // Удалили подписку, через которую подключены, — переходим на следующую или отключаемся.
        if (wasActive && IsActive)
        {
            _ = Task.Run(async () =>
            {
                await Disconnect();
                if (State.Subs.Count > 0) await Connect();
            });
        }
        else PushState();
    }

    // ---------- пинг и статистика ----------

    async Task PingAll()
    {
        if (_pinging) return;
        var servers = ActiveServers().ToList();
        if (servers.Count == 0) return;
        _pinging = true;
        PushState();
        var api = _status == "on" ? _api : null;
        using var limit = new SemaphoreSlim(6);
        var tasks = servers.Select(async s =>
        {
            await limit.WaitAsync();
            try
            {
                int ms;
                if (api != null) ms = await api.Delay(s.Tag);
                else
                {
                    // Без подключения меряем обычный ping до адреса сервера.
                    try
                    {
                        using var p = new Ping();
                        var r = await p.SendPingAsync(s.Host, 2000);
                        ms = r.Status == IPStatus.Success ? (int)r.RoundtripTime : -1;
                    }
                    catch { ms = -1; }
                }
                _pings[s.Tag] = ms;
                PushState();
            }
            finally { limit.Release(); }
        });
        await Task.WhenAll(tasks);
        _pinging = false;
        PushState();
    }

    void StartStats()
    {
        _statsCts?.Cancel();
        var cts = new CancellationTokenSource();
        _statsCts = cts;
        var api = _api!;
        _ = api.StreamTraffic((u, d) => { _up = u; _down = d; }, cts.Token);
        _ = Task.Run(async () =>
        {
            int n = 0, dead = 0;
            while (!cts.IsCancellationRequested)
            {
                try { await Task.Delay(1000, cts.Token); } catch { break; }
                if (_viaService && n % 2 == 0)
                {
                    await PullServiceLogs();
                    if (n % 4 == 0 && await TunServiceClient.Call(new { cmd = "status" }) is { } ss && !ss.GetProperty("running").GetBoolean() && !cts.IsCancellationRequested)
                    {
                        _ = Recover("служба: ядро остановилось" + (ss.TryGetProperty("lastError", out var le) && le.GetString() is { } e ? ": " + Short(e) : ""));
                        break;
                    }
                }
                if (await api.Totals() is { } t) { _totUp = t.up; _totDown = t.down; dead = 0; }
                else if (++dead >= 6 && !cts.IsCancellationRequested)
                {
                    // Ядро живо, но 6 секунд не отвечает — перезапускаем.
                    _ = Recover("ядро перестало отвечать");
                    break;
                }
                if (n++ % 5 == 0 && State.Settings.Selected == "auto")
                {
                    var now = await api.Now("auto");
                    if (now != _autoNow) { _autoNow = now; PushState(); }
                }
                if (!cts.IsCancellationRequested)
                    Post(new { type = "stats", up = _up, down = _down, totalUp = _totUp, totalDown = _totDown });
            }
        });
    }

    // ---------- журнал ----------

    void Log(string line)
    {
        var l = DateTime.Now.ToString("HH:mm:ss") + " " + line;
        lock (_logGate)
        {
            _logs.Add(l);
            if (_logs.Count > 500) _logs.RemoveRange(0, _logs.Count - 500);
            _pendingLogs.Add(l);
        }
    }

    void FlushLogs()
    {
        string[] lines;
        lock (_logGate)
        {
            if (_pendingLogs.Count == 0) return;
            lines = _pendingLogs.ToArray();
            _pendingLogs.Clear();
        }
        Post(new { type = "log", lines });
    }

    // ---------- состояние для интерфейса ----------

    async Task DetectCores()
    {
        if (CoreRunner.FindCore() is { } s) _singVer = await CoreRunner.Version(s);
        if (CoreRunner.FindCore("xray.exe") is { } x) _xrayVer = await CoreRunner.Version(x);
        PushState();
    }

    void OpenCoreDir()
    {
        var dir = Path.Combine(AppPaths.Data, "core");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    string NameOf(string tag) => AllServers().FirstOrDefault(s => s.Tag == tag)?.Name ?? (tag == "auto" ? "Авто" : tag);

    public void PushState()
    {
        bool xrayFound = CoreRunner.FindCore("xray.exe") != null;
        Countries.Info? home = null;
        try { home = Countries.Get(RegionInfo.CurrentRegion.TwoLetterISORegionName); } catch { }

        Post(new
        {
            type = "state",
            status = _status,
            error = _error,
            since = _since.HasValue ? new DateTimeOffset(_since.Value).ToUnixTimeMilliseconds() : 0,
            isAdmin = Platform.IsAdmin,
            runMode = _runMode,
            mixedPort = _mixedPort,
            busy = _busy,
            pinging = _pinging,
            autoNow = _autoNow,
            cores = new { singBox = _singVer, xray = _xrayVer, singFound = CoreRunner.FindCore() != null, xrayFound },
            coreDir = Path.Combine(AppPaths.Data, "core"),
            proxyOnly = Platform.ProxyOnly,
            service = Platform.ProxyOnly ? null : new { installed = _svcInstalled, version = _svcVersion, busy = _svcBusy },
            app = new
            {
                version = Updater.Current.ToString(3),
                installed = Updater.IsInstalled,
                checking = _updChecking,
                progress = _updProgress,
                error = _updError,
                checkedAt = _updCheckedAt == DateTime.MinValue ? "" : _updCheckedAt.ToString("HH:mm"),
                update = _update == null ? null : new { version = _update.Version.ToString(3), notes = _update.Notes, size = _update.Size, date = _update.Date },
            },
            settings = State.Settings,
            home = home == null ? null : new { cc = home.Code, name = home.Name, lon = home.Lon, lat = home.Lat },
            activeSub = ActiveSub()?.Id ?? "",
            servers = ActiveServers().Select(s =>
            {
                var c = Countries.Get(s.Country);
                return new
                {
                    tag = s.Tag,
                    name = s.Name,
                    cc = s.Country,
                    country = c?.Name ?? "",
                    lon = c?.Lon,
                    lat = c?.Lat,
                    proto = s.Protocol,
                    host = s.Host,
                    port = s.Port,
                    subId = s.SubId,
                    ping = _pings.TryGetValue(s.Tag, out var p) ? p : (int?)null,
                    unsupported = Unusable(s, xrayFound),
                    xray = s.XrayJson != null,
                };
            }),
            subs = State.Subs.Select(s => new
            {
                id = s.Id,
                name = s.Name,
                url = s.Url,
                manual = s.Url == "",
                used = s.Upload + s.Download,
                total = s.Total,
                expire = s.Expire,
                updatedAt = s.UpdatedAt.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(s.UpdatedAt.Value, DateTimeKind.Utc)).ToUnixTimeMilliseconds() : 0,
                panelHours = s.UpdateHours,
                nextAt = s.Url == "" || !State.Settings.AutoUpdateSubs || !s.UpdatedAt.HasValue ? 0
                    : new DateTimeOffset(DateTime.SpecifyKind(s.UpdatedAt.Value, DateTimeKind.Utc).AddHours(IntervalFor(s))).ToUnixTimeMilliseconds(),
                count = s.Servers.Count,
                error = s.LastError,
                support = s.SupportUrl,
                web = s.WebPage,
                announce = s.Announce,
            }),
        });
    }

    void Post(object o)
    {
        try { _post(JsonSerializer.Serialize(o, Json)); } catch { }
    }
}
