using System.Text.Json;

namespace Tonnel.Core;

public static class AppPaths
{
    // Папка данных осталась «Tonnel» со времён старого имени — так у пользователей сохраняются подписки.
    // TUNNEL_DATA — отдельная папка для проверок, чтобы не трогать настоящие данные.
    public static readonly string Data = Environment.GetEnvironmentVariable("TUNNEL_DATA") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tonnel");
    public static readonly string Work = Path.Combine(Data, "work");
    public static readonly string Config = Path.Combine(Work, "config.json");
    public static readonly string StateFile = Path.Combine(Data, "state.json");
    public static readonly string WebData =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tonnel", "WebView2");

    /// <summary>Папки, где ищем sing-box.exe: рядом с программой и в данных пользователя.</summary>
    public static IEnumerable<string> CoreDirs()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "core");
        yield return Path.Combine(Data, "core");
    }
}

public static class Store
{
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };
    static readonly object Gate = new();

    public static AppState Load()
    {
        try
        {
            if (File.Exists(AppPaths.StateFile))
                return JsonSerializer.Deserialize<AppState>(File.ReadAllText(AppPaths.StateFile), Opts) ?? new AppState();
        }
        catch
        {
            // Повреждённый файл не должен ломать запуск: сохраним копию и начнём заново.
            try { File.Copy(AppPaths.StateFile, AppPaths.StateFile + ".bad", true); } catch { }
        }
        return new AppState();
    }

    public static void Save(AppState state)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(AppPaths.Data);
            var tmp = AppPaths.StateFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, Opts));
            File.Move(tmp, AppPaths.StateFile, true);
        }
    }
}
