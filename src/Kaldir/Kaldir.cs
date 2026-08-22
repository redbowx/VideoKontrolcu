using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// Kurulum klasorune konan kucuk kaldirma programi. Windows'un kendi .NET
/// Framework'u ile derlenir (ek calisma zamani tasimaz). Asil isi
/// VideoKontrolcu.exe --uninstall yapar; diyaloglar orada.
/// C# 5 ile yazilidir: Framework csc.exe C# 6 bilmez.
/// </summary>
internal static class Program
{
    private const uint MbOkError = 0x10;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    [STAThread]
    private static void Main()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string exe = Path.Combine(dir, "VideoKontrolcu.exe");
        if (!File.Exists(exe))
        {
            MessageBox(IntPtr.Zero,
                "VideoKontrolcu.exe bulunamadı. Program zaten kaldırılmış olabilir.",
                "Video Kontrolcü — Kaldır", MbOkError);
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = "--uninstall",
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = true
        });
    }
}
