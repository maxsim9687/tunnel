using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tonnel.Core;

/*
 * Служба TUN — как у Amnezia и Happ: права администратора нужны один раз, при установке службы.
 * Служба работает от имени системы, создаёт сетевой адаптер и держит ядра; окно программы
 * работает от обычного пользователя и шлёт службе команды через именованный канал.
 *
 * Безопасность: файлы службы лежат в Program Files (писать туда может только администратор),
 * рабочая папка — в ProgramData с доступом только для системы и администраторов, а присланные
 * настройки ядер проверяются (ConfigGuard): иначе через службу можно было бы заставить систему
 * читать или писать произвольные файлы.
 */

public static class TunServiceInfo
{
    public const string Name = "TunnelService";
    public const string DisplayName = "Tunnel VPN — служба TUN";
    public const string Pipe = "Tunnel.Service";
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tunnel Service");
    public static string WorkDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TunnelService");
}

/// <summary>Проверка настроек ядер, присланных обычным пользователем, перед запуском от имени системы.</summary>
public static class ConfigGuard
{
    static readonly string[] SingRoot = { "log", "dns", "inbounds", "outbounds", "endpoints", "route", "experimental" };
    static readonly string[] XrayRoot = { "log", "inbounds", "outbounds", "routing" };
    static readonly string[] TransportTypes = { "ws", "http", "httpupgrade", "grpc" };

    public static string SingBox(string json)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("пустой конфиг");
        foreach (var k in root.Select(p => p.Key).ToList()) if (!SingRoot.Contains(k)) root.Remove(k);

        root["log"] = new JsonObject { ["level"] = (root["log"]?["level"] as JsonValue)?.ToString() ?? "info", ["timestamp"] = false };

        if (root["inbounds"] is JsonArray ins)
        {
            foreach (var n in ins.ToList())
            {
                var t = n?["type"]?.ToString();
                if (t is not ("tun" or "mixed")) { ins.Remove(n); continue; }
                if (t == "mixed") n!["listen"] = "127.0.0.1";
            }
        }

        if (root["route"]?["rule_set"] is JsonArray sets)
            foreach (var n in sets.ToList())
                if (n?["type"]?.ToString() != "remote" || !(n["url"]?.ToString() ?? "").StartsWith("https://")) sets.Remove(n);

        Sweep(root, null);

        var exp = new JsonObject();
        var api = root["experimental"]?["clash_api"];
        var ctl = api?["external_controller"]?.ToString() ?? "";
        if (!Regex.IsMatch(ctl, @"^127\.0\.0\.1:\d{2,5}$")) throw new InvalidOperationException("адрес управления ядром должен быть 127.0.0.1");
        exp["clash_api"] = new JsonObject { ["external_controller"] = ctl, ["secret"] = api?["secret"]?.ToString() ?? "" };
        exp["cache_file"] = new JsonObject { ["enabled"] = true, ["path"] = "cache.db" };
        root["experimental"] = exp;
        return root.ToJsonString();
    }

    public static string Xray(string json)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new InvalidOperationException("пустой конфиг Xray");
        foreach (var k in root.Select(p => p.Key).ToList()) if (!XrayRoot.Contains(k)) root.Remove(k);
        root["log"] = new JsonObject { ["loglevel"] = "warning" };
        if (root["inbounds"] is JsonArray ins)
            foreach (var n in ins.ToList())
            {
                if (n?["protocol"]?.ToString() != "socks") { ins.Remove(n); continue; }
                n!["listen"] = "127.0.0.1";
            }
        SweepXray(root);
        return root.ToJsonString();
    }

    /// <summary>Убирает всё, что указывает на файлы: *_path, output, external_ui; path — только у транспортов.</summary>
    static void Sweep(JsonNode? node, JsonObject? parent)
    {
        if (node is JsonArray a) { foreach (var x in a) Sweep(x, null); return; }
        if (node is not JsonObject o) return;
        foreach (var key in o.Select(p => p.Key).ToList())
        {
            var lk = key.ToLowerInvariant();
            bool transportPath = lk == "path" && TransportTypes.Contains(o["type"]?.ToString() ?? "");
            if (lk.EndsWith("_path") || lk is "output" or "external_ui" or "external_ui_download_url" || (lk == "path" && !transportPath))
            {
                o.Remove(key);
                continue;
            }
            Sweep(o[key], o);
        }
    }

    static void SweepXray(JsonNode? node)
    {
        if (node is JsonArray a) { foreach (var x in a) SweepXray(x); return; }
        if (node is not JsonObject o) return;
        foreach (var key in o.Select(p => p.Key).ToList())
        {
            var lk = key.ToLowerInvariant();
            if (lk.EndsWith("file") || lk.EndsWith("path") && lk != "path" || lk is "access" or "error" or "certificates")
            {
                o.Remove(key);
                continue;
            }
            SweepXray(o[key]);
        }
    }
}

/// <summary>Сама служба: принимает команды по каналу и держит ядра.</summary>
public sealed class TunServiceHost : IDisposable
{
    readonly CoreRunner _sing = new(), _xray = new();
    readonly List<string> _log = new();
    readonly object _gate = new();
    readonly CancellationTokenSource _cts = new();
    int _logBase;
    string? _lastError;

    public TunServiceHost()
    {
        _sing.Line += l => Add(l);
        _xray.Line += l => Add("xray: " + l);
        _sing.Died += () => { _lastError = _sing.LastError ?? "sing-box завершился"; Add("ядро остановилось: " + _lastError); _xray.Stop(); };
        _xray.Died += () => { _lastError = _xray.LastError ?? "xray завершился"; Add("xray остановился: " + _lastError); };
    }

    void Add(string line)
    {
        lock (_gate)
        {
            _log.Add(DateTime.Now.ToString("HH:mm:ss ") + line);
            if (_log.Count > 1000) { _log.RemoveRange(0, 200); _logBase += 200; }
        }
    }

    public void Start() => Task.Run(() => Loop(_cts.Token));

    async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var sec = new PipeSecurity();
                sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                using (var me = WindowsIdentity.GetCurrent()) // владелец процесса (в службе это система) — чтобы открывать новые слоты канала
                    sec.AddAccessRule(new PipeAccessRule(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
                // Командовать службой может только тот, кто сидит за компьютером (не сетевые и не служебные учётки).
                sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                var server = NamedPipeServerStreamAcl.Create(TunServiceInfo.Pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, sec);
                await server.WaitForConnectionAsync(ct);
                _ = Task.Run(() => Serve(server));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Add("канал: " + ex.Message); await Task.Delay(500); }
        }
    }

    async Task Serve(NamedPipeServerStream pipe)
    {
        await using var _ = pipe;
        try
        {
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
            var line = await reader.ReadLineAsync();
            if (line == null || line.Length > 8 * 1024 * 1024) return;
            object reply;
            try { reply = Handle(JsonNode.Parse(line)!.AsObject()); }
            catch (Exception ex) { reply = new { ok = false, error = ex.Message }; }
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(reply) + "\n");
            await pipe.WriteAsync(bytes);
            await pipe.FlushAsync();
        }
        catch { }
    }

    object Handle(JsonObject req)
    {
        switch (req["cmd"]?.ToString())
        {
            case "status":
                return new { ok = true, version = typeof(TunServiceHost).Assembly.GetName().Version?.ToString(3), running = _sing.Running, lastError = _lastError };
            case "logs":
            {
                int from = req["from"]?.GetValue<int>() ?? 0;
                lock (_gate)
                {
                    int i = Math.Max(0, from - _logBase);
                    var lines = i < _log.Count ? _log.Skip(i).ToArray() : Array.Empty<string>();
                    return new { ok = true, lines, next = _logBase + _log.Count };
                }
            }
            case "stop":
                _xray.Stop();
                _sing.Stop();
                Add("остановлено по команде");
                return new { ok = true };
            case "start":
            {
                var sing = ConfigGuard.SingBox(req["sing"]?.ToString() ?? throw new InvalidOperationException("нет конфига"));
                var xray = req["xray"]?.ToString() is { Length: > 0 } x ? ConfigGuard.Xray(x) : null;
                var dir = TunServiceInfo.WorkDir;
                Directory.CreateDirectory(dir);
                var coreDir = Path.Combine(AppContext.BaseDirectory, "core");
                var singExe = Path.Combine(coreDir, "sing-box.exe");
                var xrayExe = Path.Combine(coreDir, "xray.exe");
                if (!File.Exists(singExe)) throw new InvalidOperationException("в службе нет ядра sing-box — переустановите службу");
                _xray.Stop();
                _sing.Stop();
                _lastError = null;
                var singCfg = Path.Combine(dir, "config.json");
                File.WriteAllText(singCfg, sing);
                if (xray != null)
                {
                    if (!File.Exists(xrayExe)) throw new InvalidOperationException("в службе нет ядра Xray — переустановите службу");
                    var xcfg = Path.Combine(dir, "xray.json");
                    File.WriteAllText(xcfg, xray);
                    _xray.Start(xrayExe, new[] { "run", "-c", xcfg }, dir);
                }
                _sing.Start(singExe, new[] { "run", "-c", singCfg, "-D", dir }, dir);
                Add("запуск по команде");
                return new { ok = true };
            }
            default:
                return new { ok = false, error = "неизвестная команда" };
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _xray.Stop();
        _sing.Stop();
    }
}

/// <summary>Обёртка для диспетчера служб Windows.</summary>
public sealed class TunWindowsService : ServiceBase
{
    TunServiceHost? _host;
    public TunWindowsService() { ServiceName = TunServiceInfo.Name; CanStop = true; CanShutdown = true; }
    protected override void OnStart(string[] args) { _host = new TunServiceHost(); _host.Start(); }
    protected override void OnStop() => _host?.Dispose();
    protected override void OnShutdown() => _host?.Dispose();
}

/// <summary>Окно программы → служба.</summary>
public static class TunServiceClient
{
    public static async Task<JsonElement?> Call(object request, int timeoutMs = 3000)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            await using var pipe = new NamedPipeClientStream(".", TunServiceInfo.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(Math.Min(timeoutMs, 1500), cts.Token);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request) + "\n");
            await pipe.WriteAsync(bytes, cts.Token);
            await pipe.FlushAsync(cts.Token);
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            var line = await reader.ReadLineAsync(cts.Token);
            if (line == null) return null;
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.Clone();
        }
        catch { return null; }
    }

    public static bool Installed()
    {
        try { using var sc = new ServiceController(TunServiceInfo.Name); _ = sc.Status; return true; }
        catch { return false; }
    }
}

/// <summary>Установка и удаление службы. Запускается отдельным процессом с правами администратора.</summary>
public static class TunServiceSetup
{
    static int Sc(string args)
    {
        var p = Process.Start(new ProcessStartInfo("sc.exe", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode;
    }

    static void StopIfRunning()
    {
        try
        {
            using var sc = new ServiceController(TunServiceInfo.Name);
            if (sc.Status != ServiceControllerStatus.Stopped) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20)); }
        }
        catch { }
    }

    public static int Install()
    {
        try
        {
            AppLog.Write("установка службы TUN");
            StopIfRunning();
            var dst = TunServiceInfo.InstallDir;
            var src = AppContext.BaseDirectory.TrimEnd('\\');
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(src, f);
                if (rel.StartsWith("wwwroot", StringComparison.OrdinalIgnoreCase)) continue; // интерфейс службе не нужен
                var to = Path.Combine(dst, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(f, to, true);
            }
            // Ядра: из папки программы или из папки данных пользователя (сборка для разработки).
            Directory.CreateDirectory(Path.Combine(dst, "core"));
            foreach (var exe in new[] { "sing-box.exe", "xray.exe" })
            {
                var to = Path.Combine(dst, "core", exe);
                if (!File.Exists(to) && CoreRunner.FindCore(exe) is { } from) File.Copy(from, to, true);
            }

            // Рабочая папка: только система и администраторы (по умолчанию в ProgramData могут писать все).
            var work = Directory.CreateDirectory(TunServiceInfo.WorkDir);
            var ds = new DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            work.SetAccessControl(ds);

            var bin = $"\\\"{Path.Combine(dst, "Tunnel.exe")}\\\" --service";
            int rc = TunServiceClient.Installed()
                ? Sc($"config {TunServiceInfo.Name} binPath= \"{bin}\" start= auto")
                : Sc($"create {TunServiceInfo.Name} binPath= \"{bin}\" start= auto DisplayName= \"{TunServiceInfo.DisplayName}\"");
            if (rc != 0) { AppLog.Write($"sc create/config: код {rc}"); return rc; }
            Sc($"description {TunServiceInfo.Name} \"Держит VPN-туннель Tunnel в режиме TUN, чтобы программе не нужны были права администратора.\"");
            Sc($"failure {TunServiceInfo.Name} reset= 86400 actions= restart/3000/restart/10000//");
            using (var sc = new ServiceController(TunServiceInfo.Name))
            {
                sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
            }
            AppLog.Write("служба TUN установлена и запущена");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("установка службы", ex);
            return 1;
        }
    }

    public static int Uninstall()
    {
        try
        {
            StopIfRunning();
            Sc($"delete {TunServiceInfo.Name}");
            Thread.Sleep(1500);
            try { Directory.Delete(TunServiceInfo.InstallDir, true); } catch { }
            try { Directory.Delete(TunServiceInfo.WorkDir, true); } catch { }
            AppLog.Write("служба TUN удалена");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("удаление службы", ex);
            return 1;
        }
    }
}
