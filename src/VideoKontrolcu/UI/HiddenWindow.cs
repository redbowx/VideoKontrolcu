using VideoKontrolcu.Core;

namespace VideoKontrolcu.UI;

/// <summary>
/// Hicbir zaman gosterilmeyen ust duzey pencere. Iki isi var:
///   1. Arka plan is parcacigindan UI'ya Invoke koprusu kurmak,
///   2. Ikinci ornekten gelen yayin mesajini yakalamak.
///
/// Ust duzey olmasi sart: yayin (HWND_BROADCAST) mesajlari alt pencerelere gitmez,
/// bu yuzden sade bir Control yeterli olmaz.
/// </summary>
internal sealed class HiddenWindow : Form
{
    public event Action? ShowOptionsRequested;

    public HiddenWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        Size = new Size(1, 1);
        Opacity = 0;
        Text = SingleInstance.HiddenWindowTitle;

        // Mesaj alabilmek ve Invoke edebilmek icin pencere tanitici simdi olusmali.
        _ = Handle;
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

    protected override void WndProc(ref Message m)
    {
        if (SingleInstance.ShowOptionsMessage != 0 &&
            m.Msg == (int)SingleInstance.ShowOptionsMessage)
        {
            Log.Write($"Ikinci ornek mesaji alindi (msg=0x{m.Msg:X}). Ayarlar aciliyor.");
            ShowOptionsRequested?.Invoke();
            return;
        }
        base.WndProc(ref m);
    }
}
