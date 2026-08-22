using System.ComponentModel;
using VideoKontrolcu.Core;

namespace VideoKontrolcu.UI;

/// <summary>
/// Kisayol yakalama kutusu.
///
/// Yakalama yalnizca kutuya tiklandiginda (veya Tab ile gelindiginde) baslar ve
/// bir tus atandigi anda kendiliginden biter. Boylece atama yaptiktan sonra kutu
/// klavyeyi dinlemeye devam etmez.
/// </summary>
public sealed class HotkeyBox : TextBox
{
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;

    private static readonly Color CapturingBackColor = Color.FromArgb(232, 243, 255);

    private KeyBinding _binding = new();
    private bool _capturing;

    public event EventHandler? BindingChanged;

    public HotkeyBox()
    {
        ReadOnly = true;
        TextAlign = HorizontalAlignment.Center;
        Cursor = Cursors.Hand;
        BackColor = SystemColors.Window;
        ShortcutsEnabled = false;
        Anchor = AnchorStyles.Left;
        UpdateText();
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public KeyBinding Binding
    {
        get => _binding;
        set
        {
            _binding = value?.Clone() ?? new KeyBinding();
            UpdateText();
        }
    }

    private void StartCapture()
    {
        if (_capturing) return;
        _capturing = true;
        BackColor = CapturingBackColor;
        UpdateText();
    }

    private void StopCapture()
    {
        if (!_capturing) return;
        _capturing = false;
        BackColor = SystemColors.Window;
        UpdateText();
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        StartCapture();
    }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        StopCapture();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        StartCapture(); // atama sonrasi tekrar tiklayinca yeniden dinlemeye basla
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!_capturing || !Focused)
            return base.ProcessCmdKey(ref msg, keyData);

        if (msg.Msg != WM_KEYDOWN && msg.Msg != WM_SYSKEYDOWN)
            return base.ProcessCmdKey(ref msg, keyData);

        Keys key = keyData & Keys.KeyCode;
        bool ctrl = (keyData & Keys.Control) == Keys.Control;
        bool shift = (keyData & Keys.Shift) == Keys.Shift;
        bool alt = (keyData & Keys.Alt) == Keys.Alt;

        // Degistiricisiz Tab ile alanlar arasinda gezinmeye izin ver.
        if (key == Keys.Tab && !ctrl && !alt)
        {
            StopCapture();
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Esc: atamayi degistirmeden dinlemeyi birak.
        if (key == Keys.Escape)
        {
            StopCapture();
            return true;
        }

        if (key is Keys.Delete or Keys.Back)
        {
            _binding = new KeyBinding { Enabled = false, Key = 0 };
            StopCapture();
            BindingChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (KeyBinding.IsModifierOnly(key))
            return true; // sadece degistirici basildi, asil tusu bekle

        _binding = new KeyBinding(key, ctrl, shift, alt);
        StopCapture(); // atama tamam - artik klavyeyi dinleme
        BindingChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void UpdateText()
    {
        Text = _capturing ? "Bir tuşa basın..." : _binding.Describe();
    }
}
