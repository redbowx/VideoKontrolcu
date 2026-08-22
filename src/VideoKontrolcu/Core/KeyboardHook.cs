using System.Runtime.InteropServices;

namespace VideoKontrolcu.Core;

public sealed class KeyEventInfo
{
    public int VirtualKey { get; init; }
    public bool Ctrl { get; init; }
    public bool Shift { get; init; }
    public bool Alt { get; init; }
    public bool IsRepeat { get; init; }
}

/// <summary>
/// WH_KEYBOARD_LL global klavye kancasi. Handler true dondururse tus yutulur ve
/// on plandaki uygulamaya hic ulasmaz - oynatma cubugunun belirmemesinin anahtari budur.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;

    /// <summary>Yoklama darbesi icin islevi olmayan tus (VK_NONAME).</summary>
    private const ushort VK_NONAME = 0xFC;

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    // Kendi urettigimiz olaylari ayirt etmek icin imza. Baska uygulamalarin (uzaktan
    // kumanda yazilimlari, AutoHotkey, ekran klavyesi) urettigi tuslar normal islenir.
    private static readonly IntPtr SelfTag = new(0x564B4331);      // "VKC1"
    private static readonly IntPtr HeartbeatTag = new(0x564B4332); // "VKC2"

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint cInputs, INPUT[] pInputs, int cbSize);

    // Delegenin GC tarafindan toplanmamasi icin alanda tutulmali.
    private readonly LowLevelKeyboardProc _proc;
    private IntPtr _hookId = IntPtr.Zero;
    private readonly HashSet<int> _swallowedKeys = new();
    private bool _disposed;

    // Yoklama durumu: darbe gonderildi mi ve kanca onu gordu mu.
    private volatile bool _heartbeatPending;

    /// <summary>true dondurulurse tus yutulur.</summary>
    public Func<KeyEventInfo, bool>? OnKeyDown { get; set; }

    public bool IsInstalled => _hookId != IntPtr.Zero;

    public KeyboardHook()
    {
        _proc = HookCallback;
    }

    public void Install()
    {
        if (_hookId != IntPtr.Zero) return;
        _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        _heartbeatPending = false;
        if (_hookId == IntPtr.Zero)
            Log.Write("Klavye kancasi kurulamadi. Win32 hata kodu: " + Marshal.GetLastWin32Error());
        else
            Log.Write("Klavye kancasi kuruldu.");
    }

    public void Uninstall()
    {
        if (_hookId == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hookId);
        _hookId = IntPtr.Zero;
        _swallowedKeys.Clear();
        _heartbeatPending = false;
        Log.Write("Klavye kancasi kaldirildi.");
    }

    /// <summary>
    /// Windows, geri cagirmasi gec donen dusuk seviyeli kancalari haber vermeden devre
    /// disi birakir; bu durumda uygulama calisir gorunur ama hicbir tus islenmez. Duzenli
    /// araliklarla islevi olmayan bir tus darbesi gonderip kancanin onu gorup gormedigine
    /// bakariz, gormediyse kancayi yeniden kurariz.
    /// </summary>
    public void Watchdog()
    {
        if (_disposed) return;

        if (_hookId == IntPtr.Zero)
        {
            Install();
            return;
        }

        if (_heartbeatPending)
        {
            Log.Write("Klavye kancasi yanit vermiyor; yeniden kuruluyor.");
            Uninstall();
            Install();
            return;
        }

        _heartbeatPending = true;
        SendHeartbeat();
    }

    private static void SendHeartbeat()
    {
        var inputs = new INPUT[2];
        inputs[0].type = INPUT_KEYBOARD;
        inputs[0].u.ki = new KEYBDINPUT { wVk = VK_NONAME, dwExtraInfo = HeartbeatTag };
        inputs[1].type = INPUT_KEYBOARD;
        inputs[1].u.ki = new KEYBDINPUT { wVk = VK_NONAME, dwFlags = KEYEVENTF_KEYUP, dwExtraInfo = HeartbeatTag };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0) return CallNextHookEx(_hookId, nCode, wParam, lParam);

        try
        {
            int msg = (int)wParam;
            bool isDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool isUp = msg == WM_KEYUP || msg == WM_SYSKEYUP;
            if (!isDown && !isUp) return CallNextHookEx(_hookId, nCode, wParam, lParam);

            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

            // Kendi yoklama darbemiz: kancanin yasadigini kanitlar, disari sizmamali.
            if (data.dwExtraInfo == HeartbeatTag)
            {
                _heartbeatPending = false;
                return 1;
            }

            // Kendi urettigimiz diger olaylari tekrar islemeyelim.
            if (data.dwExtraInfo == SelfTag)
                return CallNextHookEx(_hookId, nCode, wParam, lParam);

            int vk = (int)data.vkCode;

            if (isUp)
            {
                // Yuttugumuz tusun birakilmasini da yutalim ki uygulama yarim bir olay gormesin.
                if (_swallowedKeys.Remove(vk)) return 1;
                return CallNextHookEx(_hookId, nCode, wParam, lParam);
            }

            var handler = OnKeyDown;
            if (handler is null) return CallNextHookEx(_hookId, nCode, wParam, lParam);

            var info = new KeyEventInfo
            {
                VirtualKey = vk,
                Ctrl = IsDown(VK_CONTROL),
                Shift = IsDown(VK_SHIFT),
                Alt = IsDown(VK_MENU),
                IsRepeat = _swallowedKeys.Contains(vk)
            };

            // ONEMLI: bu geri cagirma hizli donmeli. Isin kendisi arka plan is parcaciginda yapilir.
            if (handler(info))
            {
                _swallowedKeys.Add(vk);
                return 1; // tusu yut
            }
        }
        catch (Exception ex)
        {
            Log.Write("Kanca geri cagirmasinda hata: " + ex);
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Uninstall();
    }
}
