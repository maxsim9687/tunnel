namespace Tonnel.Core;

/// <summary>Журнал программы в %AppData%\Tonnel\logs\tonnel.log — чтобы любую поломку можно было разобрать.</summary>
public static class AppLog
{
    static readonly object Gate = new();
    public static readonly string Dir = Path.Combine(AppPaths.Data, "logs");
    public static readonly string File = Path.Combine(Dir, "tonnel.log");

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(File);
                if (fi.Exists && fi.Length > 1_000_000)
                    System.IO.File.Move(File, Path.Combine(Dir, "tonnel.old.log"), true);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch { /* журнал не должен ронять программу */ }
    }

    public static void Error(string where, Exception ex) => Write($"ОШИБКА [{where}] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
}
