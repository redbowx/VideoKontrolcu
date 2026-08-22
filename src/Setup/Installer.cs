using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace VideoKontrolcuSetup;

/// <summary>Kurulum adimlari. Yonetici yetkisi gerektirmez; kullanici klasorune kurar.</summary>
public static class Installer
{
    public const string ProductName = "Video Kontrolcü";
    public const string AppKeyName = "VideoKontrolcu";
    public const string ExeName = "VideoKontrolcu.exe";
    public const string UninstallExeName = "Kaldır.exe";
    public const string Version = "1.0.19";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VideoKontrolcu";

    public static string InstallDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", AppKeyName);

    public static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), ProductName + ".lnk");

    public static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ProductName + ".lnk");

    public static string TargetExePath => Path.Combine(InstallDirectory, ExeName);
    public static string UninstallExePath => Path.Combine(InstallDirectory, UninstallExeName);

    public static bool IsInstalled => File.Exists(TargetExePath);

    /// <summary>
    /// Uygulama ici guncelleme: mevcut baslangic/masaüstü kisayolunu korur.
    /// Eski surecin dosyayi birakmasi icin kisa bekler, sonra kapatir.
    /// </summary>
    public static void InstallUpdate(IProgress<string> progress)
    {
        Thread.Sleep(800);
        bool startup = IsStartWithWindowsEnabled();
        bool desktop = File.Exists(DesktopShortcut);
        Install(startup, desktop, progress);
    }

    private static bool IsStartWithWindowsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppKeyName) is string value && value.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static void Install(bool startWithWindows, bool desktopShortcut, IProgress<string> progress)
    {
        progress.Report("Çalışan sürüm kapatılıyor...");
        StopRunningApp();

        progress.Report("Dosyalar kopyalanıyor...");
        Directory.CreateDirectory(InstallDirectory);
        ExtractPayload(InstallDirectory);

        progress.Report("Kısayollar oluşturuluyor...");
        CreateShortcut(StartMenuShortcut, TargetExePath, ProductName);
        if (desktopShortcut)
            CreateShortcut(DesktopShortcut, TargetExePath, ProductName);
        else if (File.Exists(DesktopShortcut))
            TryDelete(DesktopShortcut);

        TryDelete(Path.Combine(InstallDirectory, "Kaldır.lnk"));

        progress.Report("Kayıt defteri güncelleniyor...");
        SetStartWithWindows(startWithWindows);
        WriteUninstallEntry();

        progress.Report("Tamamlandı.");
    }

    public static void StopRunningApp()
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
        {
            try
            {
                p.Kill();
                p.WaitForExit(5000);
            }
            catch
            {
                // erisilemeyen surec: atla
            }
            finally
            {
                p.Dispose();
            }
        }
    }

    private static void ExtractPayload(string targetDirectory)
    {
        using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("Setup.payload.zip")
            ?? throw new InvalidOperationException(
                "Kurulum paketi eksik. Lütfen kurulum dosyasını yeniden indirin.");

        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;

            string destination = Path.GetFullPath(Path.Combine(targetDirectory, entry.FullName));
            if (!destination.StartsWith(Path.GetFullPath(targetDirectory), StringComparison.OrdinalIgnoreCase))
                continue; // guvenlik: arsiv disina yazmayi engelle

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    public static void SetStartWithWindows(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key is null) return;

            if (enabled) key.SetValue(AppKeyName, "\"" + TargetExePath + "\"");
            else key.DeleteValue(AppKeyName, throwOnMissingValue: false);
        }
        catch
        {
            // baslangic kaydi yazilamadi; kurulum yine de gecerli
        }
    }

    private static void WriteUninstallEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            if (key is null) return;

            key.SetValue("DisplayName", ProductName);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", ProductName);
            key.SetValue("DisplayIcon", TargetExePath);
            key.SetValue("InstallLocation", InstallDirectory);
            key.SetValue("UninstallString", "\"" + UninstallExePath + "\"");
            key.SetValue("QuietUninstallString", "\"" + UninstallExePath + "\"");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", EstimateSizeKb(), RegistryValueKind.DWord);
        }
        catch
        {
            // kaldirma kaydi yazilamadi; kurulum yine de gecerli
        }
    }

    private static int EstimateSizeKb()
    {
        try
        {
            long total = new DirectoryInfo(InstallDirectory)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Sum(f => f.Length);
            return (int)(total / 1024);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>WScript.Shell uzerinden .lnk olusturur (ek bagimlilik gerekmez).</summary>
    private static void CreateShortcut(string shortcutPath, string targetPath, string description)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;

            object? shell = Activator.CreateInstance(shellType);
            if (shell is null) return;

            object? link = shellType.InvokeMember("CreateShortcut",
                BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            if (link is null) return;

            var linkType = link.GetType();
            linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link,
                new object[] { targetPath });
            linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link,
                new object[] { Path.GetDirectoryName(targetPath)! });
            linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link,
                new object[] { targetPath + ",0" });
            linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link,
                new object[] { description });
            linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
        catch
        {
            // kisayol olusturulamadi; kurulum yine de gecerli
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }

    public static void LaunchApp(bool showOptions = false)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = TargetExePath,
                Arguments = showOptions ? "--options" : "",
                WorkingDirectory = InstallDirectory,
                UseShellExecute = true
            });
        }
        catch
        {
            // baslatilamadi; kullanici kisayoldan acabilir
        }
    }
}
