using System.Runtime.InteropServices;
using System.Text;

namespace VideoKontrolcu.Core;

/// <summary>
/// Oyun ve tarayici yuzeyi. Kanca yolunda hafif kalmalidir.
/// </summary>
public static class GameSurface
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint flags, StringBuilder name, ref int size);

    public static bool IsBrowser(string processName)
    {
        var n = Path.GetFileNameWithoutExtension(processName).ToLowerInvariant();
        return n is "chrome" or "msedge" or "firefox" or "brave" or "opera" or "vivaldi" or "chromium";
    }

    public static bool IsFullscreen(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        if (!GetWindowRect(hwnd, out var wr)) return false;
        var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (mon == IntPtr.Zero) return false;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref mi)) return false;
        const int slack = 24;
        return Math.Abs(wr.Left - mi.rcMonitor.Left) <= slack
            && Math.Abs(wr.Top - mi.rcMonitor.Top) <= slack
            && Math.Abs(wr.Right - mi.rcMonitor.Right) <= slack
            && Math.Abs(wr.Bottom - mi.rcMonitor.Bottom) <= slack;
    }

    /// <summary>
    /// Listedeki oynatici degilse ve (Direct3D tam ekran veya oyun klasoru) ise
    /// kisa yollar durmali.
    /// </summary>
    public static bool IsLikelyGame(ForegroundInfo fg, bool isListedPlayer)
    {
        if (!fg.IsValid || isListedPlayer) return false;
        if (IsBrowser(fg.ProcessName)) return false;

        if (SHQueryUserNotificationState(out int state) == 0
            && state == QUNS_RUNNING_D3D_FULL_SCREEN)
            return true;

        string path = GetProcessPath(fg.ProcessId);
        if (path.Length == 0) return false;
        return path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\Epic Games\", StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\XboxGames\", StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\Riot Games\", StringComparison.OrdinalIgnoreCase);
    }

    private static uint _pathPid;
    private static string _pathCache = string.Empty;
    private static long _pathTicks;

    private static string GetProcessPath(uint pid)
    {
        if (pid == 0) return string.Empty;
        long now = Environment.TickCount64;
        if (pid == _pathPid && now - _pathTicks < 1000)
            return _pathCache;

        _pathPid = pid;
        _pathTicks = now;
        _pathCache = QueryProcessPath(pid);
        return _pathCache;
    }

    private static string QueryProcessPath(uint pid)
    {
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return string.Empty;
        try
        {
            int size = 1024;
            var sb = new StringBuilder(size);
            if (QueryFullProcessImageName(h, 0, sb, ref size))
                return sb.ToString();
        }
        catch { }
        finally { CloseHandle(h); }
        return string.Empty;
    }
}
