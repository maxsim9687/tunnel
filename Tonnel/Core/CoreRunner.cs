using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Tonnel.Core;

/// <summary>Запускает и останавливает sing-box, собирает его журнал.</summary>
public sealed class CoreRunner
{
    Process? _p;
    volatile bool _stopping;

    public event Action<string>? Line;
    /// <summary>Ядро завершилось само, без нашей команды.</summary>
    public event Action? Died;
    public string? LastError { get; private set; }
    public bool Running => _p is { HasExited: false };

    public static string? FindCore(string exeName = "sing-box.exe")
    {
        foreach (var dir in AppPaths.CoreDirs())
        {
            var f = Path.Combine(dir, exeName);
            if (File.Exists(f)) return f;
        }
        return null;
    }

    public static async Task<string?> Version(string exe)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, "version")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi)!;
            var first = await p.StandardOutput.ReadLineAsync();
            await p.WaitForExitAsync();
            var m = Regex.Match(first ?? "", @"(\d+\.\d+\.\d+[\w.\-]*)");
            return m.Success ? m.Groups[1].Value : first?.Trim();
        }
        catch { return null; }
    }

    /// <summary>Гасит ядро, оставшееся от прошлого запуска (например, после сбоя).</summary>
    public static void KillStale()
    {
        foreach (var p in Process.GetProcessesByName("sing-box").Concat(Process.GetProcessesByName("xray")))
        {
            try
            {
                var path = p.MainModule?.FileName ?? "";
                if (AppPaths.CoreDirs().Any(d => path.StartsWith(d, StringComparison.OrdinalIgnoreCase)))
                    p.Kill(true);
            }
            catch { }
            finally { p.Dispose(); }
        }
    }

    public void Start(string exe, IEnumerable<string> args, string workDir)
    {
        Stop();
        _stopping = false;
        LastError = null;
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = workDir,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => OnLine(e.Data);
        p.ErrorDataReceived += (_, e) => OnLine(e.Data);
        p.Exited += (_, _) => { if (!_stopping) Died?.Invoke(); };
        p.Start();
        Job.Assign(p);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        _p = p;
    }

    static readonly Regex Ansi = new(@"\x1B\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);

    void OnLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        line = Ansi.Replace(line, "");
        if (line.Contains("FATAL") || line.Contains("ERROR")) LastError = line;
        Line?.Invoke(line);
    }

    public void Stop()
    {
        _stopping = true;
        var p = _p;
        _p = null;
        if (p == null) return;
        try
        {
            if (!p.HasExited)
            {
                p.Kill(true);
                p.WaitForExit(3000);
            }
        }
        catch { }
        p.Dispose();
    }

    /// <summary>Job-объект: если «Тоннель» упадёт, Windows сама завершит ядро и уберёт TUN.</summary>
    static class Job
    {
        static readonly IntPtr Handle = Create();

        public static void Assign(Process p)
        {
            try { if (Handle != IntPtr.Zero) AssignProcessToJobObject(Handle, p.Handle); } catch { }
        }

        static IntPtr Create()
        {
            var h = CreateJobObject(IntPtr.Zero, null);
            if (h == IntPtr.Zero) return h;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            int len = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            var ptr = Marshal.AllocHGlobal(len);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                SetInformationJobObject(h, 9, ptr, (uint)len); // JobObjectExtendedLimitInformation
            }
            finally { Marshal.FreeHGlobal(ptr); }
            return h;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateJobObject(IntPtr attrs, string? name);

        [DllImport("kernel32.dll")]
        static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

        [DllImport("kernel32.dll")]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }
    }
}
