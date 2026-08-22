using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace VideoKontrolcu.Core;

/// <summary>
/// Windows'un yerlesik ses gostergesini acar (cakma cizim yok).
/// Tusu oynaticiya gondermeyiz; kabuga APPCOMMAND / SHELLHOOK gider.
///
/// Kabuk komutu sesi ~%2 kaydirir — cagiran hedefi hemen geri yazmalidir.
/// Bu metot uyumaz: pencere arama ve gizleme arka planda yapilir.
///
/// Win11 24H2/25H2 gostergesi EnumWindows listesinde yoktur; FindWindowEx
/// (XamlExplorerHostIslandWindow) ve gorev cubugu ustundeki WindowFromPoint
/// ile bulunur. Gizleme: asil HWND yerinde cloak edilir; kayma animasyonu
/// odak almayan bir ekran kopyasi uzerinde oynar.
/// </summary>
internal static class VolumeOsd
{
    public enum Kind { Up, Down, Mute }

    private const uint WM_APPCOMMAND = 0x0319;
    private const int HSHELL_APPCOMMAND = 12;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint TimeoutMs = 80;
    private const int SW_HIDE = 0;
    private const int SW_SHOWNONACTIVATE = 4;
    private const int DWMWA_CLOAK = 13;
    private const int DWMWA_CLOAKED = 14;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const uint GA_ROOT = 2;
    private const int WindowsOwnMs = 3500;

    private const int APPCOMMAND_VOLUME_MUTE = 8;
    private const int APPCOMMAND_VOLUME_DOWN = 9;
    private const int APPCOMMAND_VOLUME_UP = 10;

    private static readonly uint ShellHookMsg = Native.RegisterWindowMessage("SHELLHOOK");
    private static readonly object Gate = new();
    private static readonly string[] HostClasses =
    {
        "XamlExplorerHostIslandWindow",
        "NativeHWNDHost",
        "WinUIDesktopWin32WindowClass",
        "Xaml_WindowedPopupClass"
    };

    private static System.Threading.Timer? _tick;
    private static List<IntPtr> _osdWindows = new();
    private static readonly Dictionary<IntPtr, Saved> _saved = new();
    private static int _generation;
    private static int _hidePhase;
    private static long _hideAtMs;
    private static long _stopAtMs;

    private readonly record struct Saved(int Left, int Top, int Width, int Height, nint ExStyle);

    public static void BindUi(Control marshaler) => VolumeOsdGhost.BindUi(marshaler);

    public static void Show(Kind kind, double hideAfterSeconds)
    {
        int gen = Interlocked.Increment(ref _generation);
        Interlocked.Exchange(ref _hidePhase, 0);
        StopTick();
        VolumeOsdGhost.Cancel();
        RevealPrevious();

        int cmd = kind switch
        {
            Kind.Up => APPCOMMAND_VOLUME_UP,
            Kind.Down => APPCOMMAND_VOLUME_DOWN,
            _ => APPCOMMAND_VOLUME_MUTE
        };
        IntPtr packed = (IntPtr)(cmd << 16);

        SendShellCommand(packed);

        int hideMs = (int)Math.Clamp(hideAfterSeconds * 1000.0, 200, 15_000);
        long started = Environment.TickCount64;
        ThreadPool.QueueUserWorkItem(_ => Watch(hideMs, gen, started));
    }

    private static void RevealPrevious()
    {
        List<IntPtr> prev;
        lock (Gate) prev = new List<IntPtr>(_osdWindows);
        foreach (var hwnd in prev)
            SetHidden(hwnd, hidden: false);
    }

    private static void SendShellCommand(IntPtr packed)
    {
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero)
        {
            IntPtr taskSw = FindTaskSwitch(tray);
            if (taskSw != IntPtr.Zero && ShellHookMsg != 0
                && Send(taskSw, ShellHookMsg, (IntPtr)HSHELL_APPCOMMAND, packed))
                return;

            if (ShellHookMsg != 0
                && Send(tray, ShellHookMsg, (IntPtr)HSHELL_APPCOMMAND, packed))
                return;

            if (Send(tray, WM_APPCOMMAND, tray, packed))
                return;
        }

        IntPtr shell = Native.GetShellWindow();
        if (shell != IntPtr.Zero)
            Send(shell, WM_APPCOMMAND, shell, packed);
    }

    private static void Watch(int hideMs, int gen, long started)
    {
        try
        {
            var found = Locate(gen);
            if (gen != Volatile.Read(ref _generation)) return;

            if (found.Count == 0)
                Log.Write("Yerlesik ses gostergesi penceresi bulunamadi; Windows suresi gecerli olur.");
            else
                Log.Write($"Yerlesik ses gostergesi {found.Count} pencere, gizleme={hideMs}ms");

            lock (Gate)
            {
                if (gen != _generation) return;
                _osdWindows = found;
                Remember(found);
                Interlocked.Exchange(ref _hidePhase, 0);
                _hideAtMs = started + hideMs;
                _stopAtMs = started + Math.Max(hideMs, WindowsOwnMs) + 800;
                _tick?.Change(Timeout.Infinite, Timeout.Infinite);
                _tick?.Dispose();
                _tick = new System.Threading.Timer(static _ => Tick(), null, 0, 40);
            }
        }
        catch (Exception ex)
        {
            Log.Write("Ses gostergesi izlenemedi: " + ex.Message);
        }
    }

    private static List<IntPtr> Locate(int gen)
    {
        var found = new List<IntPtr>();
        for (int attempt = 0; attempt < 25; attempt++)
        {
            if (gen != Volatile.Read(ref _generation)) return found;
            if (attempt > 0) Thread.Sleep(40);

            found = CollectOsdWindows();
            if (found.Count > 0) return found;
        }
        return found;
    }

    private static List<IntPtr> CollectOsdWindows()
    {
        var seen = new HashSet<IntPtr>();
        var list = new List<IntPtr>();

        void Consider(IntPtr hwnd)
        {
            hwnd = Native.GetAncestor(hwnd, GA_ROOT);
            if (hwnd == IntPtr.Zero || !seen.Add(hwnd)) return;
            if (!IsOsdCandidate(hwnd)) return;
            list.Add(hwnd);
        }

        foreach (var cls in HostClasses)
        {
            IntPtr h = IntPtr.Zero;
            while ((h = Native.FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                Consider(h);
        }

        foreach (var pt in ProbePoints())
            Consider(Native.WindowFromPoint(pt));

        return list;
    }

    private static bool IsOsdCandidate(IntPtr hwnd)
    {
        if (!Native.IsWindow(hwnd)) return false;
        if (!Native.GetWindowRect(hwnd, out var rc)) return false;
        int w = rc.Right - rc.Left;
        int h = rc.Bottom - rc.Top;
        if (!IsPill(w, h)) return false;

        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        string proc = ProcessName(pid);
        if (proc is not ("explorer" or "ShellHost" or "ShellExperienceHost" or "StartMenuExperienceHost"))
            return false;

        string cls = ClassName(hwnd);
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "CabinetWClass")
            return false;

        if (HasOsdChildren(hwnd) || IsLikelyOsdClass(cls))
            return true;

        return IsOsdPlacement(rc);
    }

    private static bool HasOsdChildren(IntPtr hwnd)
    {
        IntPtr bridge = Native.FindWindowEx(
            hwnd, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null);
        if (bridge == IntPtr.Zero)
            bridge = Native.FindWindowEx(hwnd, IntPtr.Zero, "DirectUIHWND", null);
        if (bridge == IntPtr.Zero) return false;

        IntPtr input = Native.FindWindowEx(
            bridge, IntPtr.Zero, "Windows.UI.Input.InputSite.WindowClass", null);
        return input != IntPtr.Zero || ClassName(hwnd) is "NativeHWNDHost";
    }

    private static bool IsPill(int w, int h) =>
        w >= 140 && w <= 1400 && h >= 28 && h <= 320 && w >= h * 1.15;

    private static bool IsLikelyOsdClass(string cls) =>
        cls is "XamlExplorerHostIslandWindow"
            or "NativeHWNDHost"
            or "WinUIDesktopWin32WindowClass"
            or "Xaml_WindowedPopupClass";

    private static bool IsOsdPlacement(Native.RECT rc)
    {
        IntPtr mon = Native.MonitorFromRect(ref rc, 2);
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (mon == IntPtr.Zero || !Native.GetMonitorInfo(mon, ref info)) return false;

        var area = info.rcWork;
        int midX = (area.Left + area.Right) / 2;
        int cx = (rc.Left + rc.Right) / 2;
        int cy = (rc.Top + rc.Bottom) / 2;
        int width = Math.Max(1, area.Right - area.Left);
        int height = Math.Max(1, area.Bottom - area.Top);
        bool centerish = Math.Abs(cx - midX) < width * 0.42;
        bool lower = cy > area.Top + height * 0.40;
        bool upper = cy < area.Top + height * 0.32;
        return centerish && (lower || upper);
    }

    private static IEnumerable<Native.POINT> ProbePoints()
    {
        var points = new List<Native.POINT>();
        Native.MonitorEnumProc proc = (hMon, hdc, lprc, data) =>
        {
            var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(hMon, ref info)) return true;
            var a = info.rcWork;
            int cx = (a.Left + a.Right) / 2;
            foreach (int dy in new[] { 36, 52, 70, 90, 120 })
                points.Add(new Native.POINT { X = cx, Y = a.Bottom - dy });
            foreach (int dy in new[] { 40, 80 })
                points.Add(new Native.POINT { X = cx, Y = a.Top + dy });
            return true;
        };
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
        GC.KeepAlive(proc);
        return points;
    }

    private static string ClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        Native.GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string ProcessName(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch
        {
            return "";
        }
    }

    private static void Remember(List<IntPtr> windows)
    {
        foreach (var hwnd in windows)
        {
            if (_saved.ContainsKey(hwnd)) continue;
            if (!Native.GetWindowRect(hwnd, out var rc)) continue;
            nint ex = Native.GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            _saved[hwnd] = new Saved(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top, ex);
        }
    }

    /// <summary>
    /// Onceki surumlerin minimize / ekran-disi / layered yaptigi kabuk
    /// pencerelerini odak calmadan eski haline getirir.
    /// </summary>
    public static void RepairShellWindows()
    {
        try
        {
            foreach (var cls in HostClasses)
            {
                IntPtr h = IntPtr.Zero;
                while ((h = Native.FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero)
                {
                    Native.GetWindowThreadProcessId(h, out uint pid);
                    if (ProcessName(pid) is not ("explorer" or "ShellHost" or "ShellExperienceHost"))
                        continue;

                    bool offscreen = Native.GetWindowRect(h, out var rc) && rc.Left <= -5000;
                    bool cloaked = IsCloaked(h);
                    bool iconic = Native.IsIconic(h);
                    if (!offscreen && !cloaked && !iconic) continue;

                    SetHidden(h, hidden: false);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("Kabuk pencereleri onarilamadi: " + ex.Message);
        }
    }

    private static void Tick()
    {
        int gen;
        List<IntPtr> windows;
        long hideAt, stopAt;
        lock (Gate)
        {
            gen = _generation;
            windows = new List<IntPtr>(_osdWindows);
            hideAt = _hideAtMs;
            stopAt = _stopAtMs;
        }

        long now = Environment.TickCount64;
        if (now >= hideAt)
        {
            int phase = Volatile.Read(ref _hidePhase);
            if (phase == 0)
            {
                if (Interlocked.CompareExchange(ref _hidePhase, 1, 0) == 0)
                    BeginAnimatedHide(windows, gen);
            }
            else if (phase >= 2)
            {
                foreach (var hwnd in windows)
                {
                    if (gen != Volatile.Read(ref _generation)) return;
                    SetHidden(hwnd, hidden: true);
                }
            }
        }

        if (now < stopAt) return;
        StopTick();
    }

    private static void BeginAnimatedHide(List<IntPtr> windows, int gen)
    {
        IntPtr hwnd = windows.Count > 0 ? windows[0] : IntPtr.Zero;
        if (hwnd == IntPtr.Zero)
        {
            Interlocked.Exchange(ref _hidePhase, 2);
            return;
        }

        VolumeOsdGhost.Play(hwnd, gen, () => Volatile.Read(ref _generation), () =>
        {
            Interlocked.Exchange(ref _hidePhase, 2);
            foreach (var h in windows)
                SetHidden(h, hidden: true);
        });
    }

    private static void StopTick()
    {
        lock (Gate)
        {
            _tick?.Change(Timeout.Infinite, Timeout.Infinite);
            _tick?.Dispose();
            _tick = null;
        }
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        int cloaked = 0;
        return Native.DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0
            && cloaked != 0;
    }

    private static void SetHidden(IntPtr hwnd, bool hidden)
    {
        if (!Native.IsWindow(hwnd)) return;
        try
        {
            if (hidden)
            {
                Saved saved;
                lock (Gate)
                {
                    if (!_saved.TryGetValue(hwnd, out saved))
                    {
                        Native.GetWindowRect(hwnd, out var rc);
                        saved = new Saved(
                            rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top,
                            Native.GetWindowLongPtr(hwnd, GWL_EXSTYLE));
                        _saved[hwnd] = saved;
                    }
                }

                // Odak calma: SW_MINIMIZE / SW_RESTORE kullanilmaz.
                SetCloak(hwnd, true);
                Native.ShowWindow(hwnd, SW_HIDE);
            }
            else
            {
                nint ex = Native.GetWindowLongPtr(hwnd, GWL_EXSTYLE);
                Native.SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex & ~(WS_EX_LAYERED | WS_EX_TRANSPARENT));
                SetCloak(hwnd, false);

                Saved saved;
                bool haveSaved;
                lock (Gate) haveSaved = _saved.TryGetValue(hwnd, out saved);

                Native.ShowWindow(hwnd, SW_SHOWNONACTIVATE);
                if (haveSaved && saved.Left > -5000)
                {
                    Native.SetWindowPos(
                        hwnd, IntPtr.Zero, saved.Left, saved.Top, saved.Width, saved.Height,
                        Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                }
            }
        }
        catch { }
    }

    private static void SetCloak(IntPtr hwnd, bool cloak)
    {
        int value = cloak ? 1 : 0;
        Native.DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int));
    }

    private static IntPtr FindTaskSwitch(IntPtr tray)
    {
        IntPtr rebar = Native.FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
        if (rebar == IntPtr.Zero) return IntPtr.Zero;
        return Native.FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null);
    }

    private static bool Send(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (Native.PostMessage(hwnd, msg, wParam, lParam))
            return true;

        IntPtr ok = Native.SendMessageTimeout(
            hwnd, msg, wParam, lParam, SMTO_ABORTIFHUNG, TimeoutMs, out _);
        return ok != IntPtr.Zero;
    }

    private static class Native
    {
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(
            IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpWindowName);

        [DllImport("user32.dll")]
        public static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(
            IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromRect(ref RECT lprc, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern nint GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        public static extern nint SetWindowLongPtr(IntPtr hWnd, int nIndex, nint dwNewLong);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }
    }
}
