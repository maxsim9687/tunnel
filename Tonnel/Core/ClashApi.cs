using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Tonnel.Core;

/// <summary>Управление работающим ядром через его локальный API (совместим с Clash).</summary>
public sealed class ClashApi : IDisposable
{
    readonly HttpClient _http;

    public ClashApi(int port, string secret)
    {
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
    }

    public async Task<bool> Alive()
    {
        try
        {
            using var cts = new CancellationTokenSource(1000);
            using var r = await _http.GetAsync("version", cts.Token);
            return r.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<bool> Select(string tag)
    {
        try
        {
            using var cts = new CancellationTokenSource(3000);
            using var body = new StringContent(JsonSerializer.Serialize(new { name = tag }), Encoding.UTF8, "application/json");
            using var r = await _http.PutAsync("proxies/proxy", body, cts.Token);
            return r.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Задержка через сервер в мс, -1 если сервер не ответил.</summary>
    public async Task<int> Delay(string tag)
    {
        try
        {
            using var cts = new CancellationTokenSource(7000);
            var url = $"proxies/{Uri.EscapeDataString(tag)}/delay?timeout=5000&url={Uri.EscapeDataString(ConfigBuilder.TestUrl)}";
            using var r = await _http.GetAsync(url, cts.Token);
            if (!r.IsSuccessStatusCode) return -1;
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(cts.Token));
            return doc.RootElement.TryGetProperty("delay", out var d) ? d.GetInt32() : -1;
        }
        catch { return -1; }
    }

    /// <summary>Какой сервер сейчас выбран внутри группы (для «Авто»).</summary>
    public async Task<string?> Now(string group)
    {
        try
        {
            using var cts = new CancellationTokenSource(2000);
            using var r = await _http.GetAsync($"proxies/{Uri.EscapeDataString(group)}", cts.Token);
            if (!r.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(cts.Token));
            return doc.RootElement.TryGetProperty("now", out var n) ? n.GetString() : null;
        }
        catch { return null; }
    }

    public async Task<(long up, long down)?> Totals()
    {
        try
        {
            using var cts = new CancellationTokenSource(2000);
            using var r = await _http.GetAsync("connections", cts.Token);
            if (!r.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(cts.Token));
            var root = doc.RootElement;
            return (root.GetProperty("uploadTotal").GetInt64(), root.GetProperty("downloadTotal").GetInt64());
        }
        catch { return null; }
    }

    /// <summary>Поток скорости: ядро раз в секунду присылает {"up":…, "down":…} в байтах.</summary>
    public async Task StreamTraffic(Action<long, long> onSample, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var stream = await _http.GetStreamAsync("traffic", ct);
                using var reader = new StreamReader(stream);
                while (!ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct);
                    if (line == null) break;
                    if (line.Length == 0) continue;
                    using var doc = JsonDocument.Parse(line);
                    onSample(doc.RootElement.GetProperty("up").GetInt64(), doc.RootElement.GetProperty("down").GetInt64());
                }
            }
            catch (OperationCanceledException) { return; }
            catch { }
            try { await Task.Delay(1000, ct); } catch { return; }
        }
    }

    public void Dispose() => _http.Dispose();
}
