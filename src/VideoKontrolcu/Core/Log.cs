namespace VideoKontrolcu.Core;

/// <summary>Sorun giderme icin basit dosya gunlugu (%APPDATA%\VideoKontrolcu\log.txt).</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static readonly string Path0 =
        System.IO.Path.Combine(AppConfig.ConfigDirectory, "log.txt");

    public static bool Enabled { get; set; } = true;

    /// <summary>Acikken tus tus ayrinti yazilir; yalnizca sorun giderme icindir.</summary>
    public static bool Verbose { get; set; }

    /// <summary>Yalnizca ayrintili gunluk acikken yazar.</summary>
    public static void Debug(string message)
    {
        if (Verbose) Write(message);
    }

    public static void Write(string message)
    {
        if (!Enabled) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppConfig.ConfigDirectory);
                var fi = new FileInfo(Path0);
                if (fi.Exists && fi.Length > 512 * 1024)
                    File.WriteAllText(Path0, string.Empty);

                File.AppendAllText(Path0,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // gunluk yazilamiyorsa sessizce gec
        }
    }

    public static string LogPath => Path0;
}
