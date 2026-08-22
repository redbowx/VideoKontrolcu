using System.Runtime.InteropServices;
using System.Text;

namespace VideoKontrolcu.Core;

/// <summary>
/// Odakta yazı kutusu var mı. Kanca yolunda yalnızca GetGUIThreadInfo / sınıf adı;
/// UI Automation kullanılmaz (300 ms kanca limiti).
/// </summary>
public static class TextFocus
{
    private const int GUI_CARETBLINKING = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO pgui);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    private static IntPtr _cachedHwnd;
    private static bool _cached;
    private static long _cachedAt;

    public static bool IsTextInput(IntPtr foregroundHwnd)
    {
        if (foregroundHwnd == IntPtr.Zero) return false;

        long now = Environment.TickCount64;
        if (foregroundHwnd == _cachedHwnd && now - _cachedAt < 80)
            return _cached;

        bool result = Probe(foregroundHwnd);
        _cachedHwnd = foregroundHwnd;
        _cached = result;
        _cachedAt = now;
        return result;
    }

    private static bool Probe(IntPtr hwnd)
    {
        uint tid = GetWindowThreadProcessId(hwnd, out _);
        if (tid == 0) return false;

        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(tid, ref info)) return false;

        if ((info.flags & GUI_CARETBLINKING) != 0) return true;
        if (info.hwndCaret != IntPtr.Zero) return true;

        return IsEditClass(info.hwndFocus);
    }

    private static bool IsEditClass(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var sb = new StringBuilder(64);
        if (GetClassName(hwnd, sb, sb.Capacity) <= 0) return false;
        string cls = sb.ToString();
        if (cls.Equals("Edit", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Equals("ComboBox", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Equals("RICHEDIT", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Contains("Scintilla", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Contains("TextBox", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Contains("PasswordBox", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Contains("SearchBox", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
