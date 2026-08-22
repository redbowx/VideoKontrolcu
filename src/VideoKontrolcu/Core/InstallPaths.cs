namespace VideoKontrolcu.Core;

/// <summary>
/// Kurulum ile uygulamanin ortak kullandigi yol ve kayit defteri sabitleri.
/// Setup projesinde de ayni degerler tanimlidir; birini degistirirken digerini de guncelleyin.
/// </summary>
public static class InstallPaths
{
    public const string ProductName = "Video Kontrolcü";
    public const string AppKeyName = "VideoKontrolcu";
    public const string ExeName = "VideoKontrolcu.exe";
    public const string UninstallExeName = "Kaldır.exe";

    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VideoKontrolcu";

    public static string InstallDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", AppKeyName);

    public static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        ProductName + ".lnk");

    public static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        ProductName + ".lnk");

    public static string UninstallExe => Path.Combine(InstallDirectory, UninstallExeName);

    public static IEnumerable<string> AllShortcutPaths()
    {
        string name = ProductName + ".lnk";
        yield return StartMenuShortcut;
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", name);

        foreach (var dir in KnownFolders.DesktopFolders())
            yield return Path.Combine(dir, name);
    }
}
