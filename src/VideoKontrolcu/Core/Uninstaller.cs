using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VideoKontrolcu.Core;

/// <summary>
/// Kaldirma islemi. Ayarlar > Uygulamalar, kurulum klasorundeki Kaldır.exe,
/// Ayarlar penceresindeki dugme ve "VideoKontrolcu.exe --uninstall" buradan gecer.
/// </summary>
public static class Uninstaller
{
    /// <summary>
    /// Onay kutularini gosterir ve kaldirir.
    /// true donerse cagiran surec cikmalidir (klasor silinmesi icin kilit kalksin).
    /// </summary>
    public static bool Run(IWin32Window? owner = null)
    {
        var answer = Show(owner,
            InstallPaths.ProductName + " bilgisayarınızdan kaldırılsın mı?",
            InstallPaths.ProductName + " — Kaldır",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);

        if (answer != DialogResult.Yes) return false;

        bool removeSettings = Show(owner,
            "Kişisel ayarlarınız da silinsin mi?\r\n\r\n" +
            "Hayır derseniz tuş atamalarınız korunur ve programı tekrar kurduğunuzda geri gelir.",
            InstallPaths.ProductName + " — Ayarlar",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

        try
        {
            // Silinecek klasorde calismaya devam etmeyelim; cmd de oradan baslamasin.
            try { Environment.CurrentDirectory = Path.GetTempPath(); } catch { }

            StopOtherInstances();
            RemoveRegistry();
            RemoveShortcuts();
            if (removeSettings) RemoveSettings();

            Show(owner,
                InstallPaths.ProductName + " kaldırıldı.",
                InstallPaths.ProductName,
                MessageBoxButtons.OK, MessageBoxIcon.Information);

            ScheduleDirectoryDeletion(InstallPaths.InstallDirectory);
            return true;
        }
        catch (Exception ex)
        {
            Show(owner,
                "Kaldırma sırasında bir sorun oluştu:\r\n\r\n" + ex.Message,
                InstallPaths.ProductName,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private static DialogResult Show(
        IWin32Window? owner, string text, string caption,
        MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        return owner is null
            ? MessageBox.Show(text, caption, buttons, icon)
            : MessageBox.Show(owner, text, caption, buttons, icon);
    }

    private static void StopOtherInstances()
    {
        int self = Environment.ProcessId;
        foreach (var name in new[]
        {
            Path.GetFileNameWithoutExtension(InstallPaths.ExeName),
            Path.GetFileNameWithoutExtension(InstallPaths.UninstallExeName),
            "Kaldir"
        })
        {
            Process[]? list = null;
            try { list = Process.GetProcessesByName(name); }
            catch { continue; }

            foreach (var p in list)
            {
                try
                {
                    if (p.Id == self) continue;
                    p.Kill();
                    p.WaitForExit(4000);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
    }

    private static void RemoveRegistry()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(InstallPaths.RunKey, writable: true);
            run?.DeleteValue(InstallPaths.AppKeyName, throwOnMissingValue: false);
        }
        catch { }

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(InstallPaths.UninstallKey, throwOnMissingSubKey: false);
        }
        catch { }
    }

    private static void RemoveShortcuts()
    {
        try
        {
            foreach (var path in InstallPaths.AllShortcutPaths())
                TryDeleteFile(path);
        }
        catch (Exception ex)
        {
            Log.Write("Kısayollar silinirken hata: " + ex.Message);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
        catch { }
    }

    private static void RemoveSettings()
    {
        try
        {
            if (Directory.Exists(AppConfig.ConfigDirectory))
                Directory.Delete(AppConfig.ConfigDirectory, recursive: true);
        }
        catch { }
    }

    /// <summary>
    /// Calistirilabilir dosya kendi klasorunu silemez. Windows, o anki calisma
    /// dizini olan klasoru de silemez; silme isi System32'den baslayan ayri bir
    /// cmd'ye birakilir ve birkac kez denenir.
    /// </summary>
    private static void ScheduleDirectoryDeletion(string directory)
    {
        if (!Directory.Exists(directory)) return;

        string quoted = "\"" + directory + "\"";
        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c cd /d \"%SystemRoot%\\System32\" "
                      + "& ping 127.0.0.1 -n 4 > nul "
                      + "& rmdir /s /q " + quoted + " "
                      + "& ping 127.0.0.1 -n 4 > nul "
                      + "& rmdir /s /q " + quoted + " "
                      + "& ping 127.0.0.1 -n 6 > nul "
                      + "& rmdir /s /q " + quoted,
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32")
        };
        Process.Start(psi);
    }
}

internal static class KnownFolders
{
    // FOLDERID_Desktop / FOLDERID_PublicDesktop (knownfolders.h)
    private static readonly Guid DesktopId = new("B4BFCC3A-46E9-46EE-B64F-B8106142DEE1");
    private static readonly Guid PublicDesktopId = new("C4AA340D-D3B3-4B84-B14B-7FA4565CACC0");

    public static IEnumerable<string> DesktopFolders()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
                seen.Add(Path.GetFullPath(dir));
            }
            catch { }
        }

        try
        {
            Add(TryKnown(DesktopId));
            Add(TryKnown(PublicDesktopId));
            Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            Add(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));

            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Add(Path.Combine(user, "Desktop"));
            Add(Path.Combine(user, "Masaüstü"));
            Add(Path.Combine(user, "OneDrive", "Desktop"));
            Add(Path.Combine(user, "OneDrive", "Masaüstü"));
        }
        catch { }

        return seen;
    }

    private static string? TryKnown(Guid id)
    {
        IntPtr p = IntPtr.Zero;
        try
        {
            Guid g = id;
            if (Native.SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out p) != 0 || p == IntPtr.Zero)
                return null;
            return Marshal.PtrToStringUni(p);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
        }
    }

    private static class Native
    {
        [DllImport("shell32.dll")]
        public static extern int SHGetKnownFolderPath(
            ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);
    }
}
