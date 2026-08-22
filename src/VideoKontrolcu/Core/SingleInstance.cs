using System.Runtime.InteropServices;

namespace VideoKontrolcu.Core;

/// <summary>
/// Tek ornek yonetimi.
///
/// Program zaten calisiyorken ikinci kez baslatilirsa (ornegin tasinabilir exe'ye
/// cift tiklandiginda) yeni surec sessizce kapanmak yerine calisan ornege haber
/// verir ve o da Ayarlar penceresini acar. Aksi halde "cift tikladim, hicbir sey
/// olmadi" gibi gorunur.
///
/// Mesaj, yayin (HWND_BROADCAST) yerine dogrudan hedef pencereye gonderilir:
/// yayin mesajlari UIPI tarafindan suzuluyor ve butun sisteme gereksiz yuk biniyor.
/// </summary>
public static class SingleInstance
{
    public const string MutexName = @"Local\VideoKontrolcu.SingleInstance";

    /// <summary>Calisan ornegin gizli penceresinin basligi; bulmak icin kullanilir.</summary>
    public const string HiddenWindowTitle = "VideoKontrolcu.Hidden.Message.Window.v1";

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Sisteme kayitli benzersiz pencere mesaji.</summary>
    public static uint ShowOptionsMessage { get; } =
        RegisterWindowMessage("VideoKontrolcu.ShowOptions.v1");

    /// <summary>Calisan ornekten Ayarlar penceresini acmasini ister.</summary>
    public static void RequestExistingInstanceToShowOptions()
    {
        if (ShowOptionsMessage == 0)
        {
            Log.Write("Pencere mesaji kaydedilemedi; calisan ornege ulasilamiyor.");
            return;
        }

        IntPtr target = FindWindow(null, HiddenWindowTitle);
        if (target == IntPtr.Zero)
        {
            Log.Write("Calisan ornegin penceresi bulunamadi.");
            return;
        }

        bool ok = PostMessage(target, ShowOptionsMessage, IntPtr.Zero, IntPtr.Zero);
        Log.Write($"Ayarlar acma istegi gonderildi. hwnd=0x{target:X} sonuc={ok}");
    }
}
