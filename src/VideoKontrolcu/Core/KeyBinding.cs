using System.Text;
using System.Text.Json.Serialization;

namespace VideoKontrolcu.Core;

/// <summary>Tek bir kisayol tanimi: tus kodu + degistirici tuslar.</summary>
public sealed class KeyBinding
{
    public bool Enabled { get; set; } = true;

    /// <summary>System.Windows.Forms.Keys degeri (sanal tus kodu ile ayni).</summary>
    public int Key { get; set; }

    public bool Ctrl { get; set; }
    public bool Shift { get; set; }
    public bool Alt { get; set; }

    public KeyBinding() { }

    public KeyBinding(Keys key, bool ctrl = false, bool shift = false, bool alt = false, bool enabled = true)
    {
        Key = (int)key;
        Ctrl = ctrl;
        Shift = shift;
        Alt = alt;
        Enabled = enabled;
    }

    [JsonIgnore]
    public Keys KeyCode => (Keys)Key;

    [JsonIgnore]
    public bool IsAssigned => Enabled && Key != 0;

    public bool Matches(int virtualKey, bool ctrl, bool shift, bool alt)
        => IsAssigned && Key == virtualKey && Ctrl == ctrl && Shift == shift && Alt == alt;

    public KeyBinding Clone() => new()
    {
        Enabled = Enabled, Key = Key, Ctrl = Ctrl, Shift = Shift, Alt = Alt
    };

    public override string ToString() => Describe();

    public string Describe()
    {
        if (!IsAssigned) return "(atanmadı)";
        var sb = new StringBuilder();
        if (Ctrl) sb.Append("Ctrl + ");
        if (Alt) sb.Append("Alt + ");
        if (Shift) sb.Append("Shift + ");
        sb.Append(FriendlyName(KeyCode));
        return sb.ToString();
    }

    public static string FriendlyName(Keys key) => key switch
    {
        Keys.Left => "Sol Ok",
        Keys.Right => "Sağ Ok",
        Keys.Up => "Yukarı Ok",
        Keys.Down => "Aşağı Ok",
        Keys.Space => "Boşluk",
        Keys.Escape => "Esc",
        Keys.Return => "Enter",
        Keys.Back => "Backspace",
        Keys.PageUp => "Page Up",
        Keys.PageDown => "Page Down",
        Keys.Oemcomma => ",",
        Keys.OemPeriod => ".",
        Keys.OemMinus => "-",
        Keys.Oemplus => "+",
        Keys.OemQuestion => "/",
        Keys.OemOpenBrackets => "[",
        Keys.Oem6 => "]",
        Keys.Oem1 => ";",
        Keys.Oem7 => "'",
        Keys.Oemtilde => "`",
        Keys.OemBackslash or Keys.Oem5 => "\\",
        Keys.MediaPlayPause => "Medya Oynat/Duraklat",
        Keys.MediaNextTrack => "Medya İleri",
        Keys.MediaPreviousTrack => "Medya Geri",
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (key - Keys.D0))).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Num " + (key - Keys.NumPad0),
        _ => key.ToString()
    };

    /// <summary>Sadece degistirici tuslardan mi ibaret (tek basina kisayol olamaz).</summary>
    public static bool IsModifierOnly(Keys key) => key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu
        or Keys.LControlKey or Keys.RControlKey or Keys.LShiftKey or Keys.RShiftKey
        or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin or Keys.None;
}
