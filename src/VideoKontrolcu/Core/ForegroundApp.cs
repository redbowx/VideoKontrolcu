using System.Runtime.InteropServices;
using System.Text;

namespace VideoKontrolcu.Core;

public readonly record struct ForegroundInfo(IntPtr Handle, uint ProcessId, string ProcessName)
{
    public bool IsValid => ProcessId != 0 && !string.IsNullOrEmpty(ProcessName);
}

/// <summary>
/// On plandaki pencerenin gercek sahibini bulur. UWP uygulamalari (Filmler ve TV gibi)
/// ApplicationFrameHost.exe icinde barindigi icin gercek surec alt pencereden cozulur.
/// </summary>
public static class ForegroundApp
{
    private const string AppFrameHost = "ApplicationFrameHost.exe";
    private const string CoreWindowClass = "Windows.UI.Core.CoreWindow";
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    // Kanca yolunda cok sik cagrildigi icin kisa omurlu onbellek.
    private static IntPtr _cachedHandle;
    private static ForegroundInfo _cached;
    private static long _cachedAtTicks;

    public static ForegroundInfo Get()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return default;

        long now = Environment.TickCount64;
        if (hwnd == _cachedHandle && now - _cachedAtTicks < 1000)
            return _cached;

        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return default;

        string name = GetProcessName(pid);

        if (name.Equals(AppFrameHost, StringComparison.OrdinalIgnoreCase))
        {
            uint realPid = FindHostedAppPid(hwnd, pid);
            if (realPid != 0)
            {
                pid = realPid;
                name = GetProcessName(pid);
            }
        }

        var info = new ForegroundInfo(hwnd, pid, name);
        _cachedHandle = hwnd;
        _cached = info;
        _cachedAtTicks = now;
        return info;
    }

    /// <summary>ApplicationFrameHost penceresinin icindeki gercek UWP surecini bulur.</summary>
    private static uint FindHostedAppPid(IntPtr frameHwnd, uint framePid)
    {
        uint found = 0;
        var buffer = new StringBuilder(256);

        EnumChildWindows(frameHwnd, (child, _) =>
        {
            buffer.Clear();
            if (GetClassName(child, buffer, buffer.Capacity) == 0) return true;
            if (!buffer.ToString().Equals(CoreWindowClass, StringComparison.Ordinal)) return true;

            GetWindowThreadProcessId(child, out uint childPid);
            if (childPid != 0 && childPid != framePid)
            {
                found = childPid;
                return false; // aramayi durdur
            }
            return true;
        }, IntPtr.Zero);

        return found;
    }

    public static string GetProcessName(uint pid)
    {
        if (pid == 0) return string.Empty;

        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return string.Empty;
        try
        {
            int size = 1024;
            var sb = new StringBuilder(size);
            if (QueryFullProcessImageName(handle, 0, sb, ref size))
                return Path.GetFileName(sb.ToString());
        }
        catch
        {
            // erisilemeyen surecler icin sessizce gec
        }
        finally
        {
            CloseHandle(handle);
        }
        return string.Empty;
    }
}
