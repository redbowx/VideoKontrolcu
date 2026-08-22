using System.Text.Json;
using System.Text.Json.Serialization;

namespace VideoKontrolcu.Core;

public enum VolumeTargetMode
{
    /// <summary>Sadece oynatici uygulamanin sesini degistir (sistem ses gostergesi cikmaz).</summary>
    Player = 0,
    /// <summary>Sistem ana ses seviyesini degistir.</summary>
    System = 1,
    /// <summary>Hem oynaticinin hem de sistemin ses seviyesini birlikte degistir.</summary>
    Both = 2
}

public enum SeekMode
{
    /// <summary>Windows medya oturumu uzerinden sar. Tus oynaticiya ulasmaz, oynatma cubugu belirmez.</summary>
    MediaSession = 0,
    /// <summary>Tusu oynaticiya oldugu gibi ilet (uyumluluk modu; oynatma cubugu belirebilir).</summary>
    Passthrough = 1
}

public enum PauseMode
{
    /// <summary>
    /// Oynatma hizini 0 yapar. Oynatici kendini hala "oynatiyor" saydigi icin kontrol
    /// katmanini (oynatma cubugunu) ekrana getirmez.
    /// </summary>
    SilentRate = 0,
    /// <summary>
    /// Medya oturumuna normal duraklat komutu gonderir. Cogu oynatici duraklatilinca
    /// oynatma cubugunu kendisi acar.
    /// </summary>
    MediaSession = 1
}

public sealed class AppConfig
{
    // --- Genel ---
    public bool Active { get; set; } = true;
    public bool RunAtStartup { get; set; }
    public bool ShowNotifications { get; set; } = true;

    /// <summary>Sorun giderme icin her tus olayini gunluge yazar.</summary>
    public bool VerboseLog { get; set; }

    /// <summary>
    /// Acilista GitHub Releases'ten yeni surum olup olmadigina bak.
    /// Kapaliysa program disari cikis yapmaz; tepsi menusunden elle denetlenebilir.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Son basarili/denenen otomatik denetimin UTC zamani.</summary>
    public DateTime? LastUpdateCheckUtc { get; set; }

    // --- Sarma ---
    public KeyBinding SeekBackwardKey { get; set; } = new(Keys.Left);
    public double SeekBackwardSeconds { get; set; } = 5;

    public KeyBinding SeekForwardKey { get; set; } = new(Keys.Right);
    public double SeekForwardSeconds { get; set; } = 10;

    public SeekMode SeekMode { get; set; } = SeekMode.MediaSession;

    // --- Oynatma ---
    public KeyBinding PlayPauseKey { get; set; } = new(Keys.Space);

    public PauseMode PauseMode { get; set; } = PauseMode.SilentRate;

    // --- Ses ---
    public KeyBinding VolumeUpKey { get; set; } = new(Keys.Up);
    public int VolumeUpStep { get; set; } = 5;

    public KeyBinding VolumeDownKey { get; set; } = new(Keys.Down);
    public int VolumeDownStep { get; set; } = 5;

    public KeyBinding MuteKey { get; set; } = new(Keys.M, enabled: false);

    public VolumeTargetMode VolumeTarget { get; set; } = VolumeTargetMode.Player;

    /// <summary>
    /// Ses kisayollari, listedeki oynaticilar on planda olmasa da calissin. Oynatici on
    /// planda degilken ses her zaman sistem ana seviyesine uygulanir (hangi uygulamanin
    /// sesi kastedildigi belirsiz oldugu icin).
    /// </summary>
    public bool VolumeKeysEverywhere { get; set; }

    /// <summary>
    /// Spotify gibi müzik oturumu ile video aynı anda açıkken sarmayı videoya uygula.
    /// </summary>
    public bool PreferVideoSession { get; set; } = true;

    /// <summary>Tam ekran / Steam-Epic oyunlarında kısayolları yutma.</summary>
    public bool IgnoreGames { get; set; } = true;

    /// <summary>
    /// Tam ekran tarayıcıda (YouTube vb.) Windows medya oturumu varsa kendi sürelerimizle sar.
    /// Pencereli sitede tuş yutulmaz (Gmail yazmayı bozmamak için).
    /// </summary>
    public bool ControlBrowserMedia { get; set; } = true;

    /// <summary>
    /// Odakta yazı kutusu varken kısayolları yutma; tuş uygulamaya gider.
    /// </summary>
    public bool PassThroughWhenTextFocused { get; set; } = true;

    /// <summary>Yenilik bildiriminin son gösterildiği sürüm (otomatik pencere açılmaz).</summary>
    public string? LastAnnouncedVersion { get; set; }

    /// <summary>
    /// Sistem sesi degisince Windows'un yerlesik ses gostergesini (hoparlor cubugu) ac.
    /// Oynatici-oturum sesinde gostergesi yoktur; o yuzden yalnizca sistem seviyesi
    /// gercekten yazildiginda tetiklenir. Tus oynaticiya gonderilmez.
    /// </summary>
    public bool ShowVolumeOsd { get; set; } = true;

    /// <summary>
    /// Programin actigi ses gostergesinin ekranda kalma suresi (saniye).
    /// </summary>
    public double VolumeOsdSeconds { get; set; } = 3;

    // --- Hedef uygulamalar ---
    /// <summary>
    /// Sarma ve duraklatma her zaman yalnizca listedeki oynaticilarda yutulur
    /// (yazarken bosluk/oklar calissin diye). Bu kutu kapaliysa ses kisayollari
    /// her uygulamada da calisir.
    /// </summary>
    public bool OnlyInTargetApps { get; set; } = true;

    public List<string> TargetProcesses { get; set; } = new()
    {
        "Video.UI.exe",              // Filmler ve TV (Windows 10/11)
        "Microsoft.Media.Player.exe",// Media Player (Windows 11)
        "wmplayer.exe",              // Windows Media Player Legacy
        "Microsoft.Photos.exe"       // Fotograflar (video oynatir)
    };

    // ------------------------------------------------------------------

    [JsonIgnore]
    public static string ConfigDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VideoKontrolcu");

    [JsonIgnore]
    public static string ConfigPath { get; } = Path.Combine(ConfigDirectory, "config.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (cfg is not null)
                {
                    cfg.Normalize();
                    return cfg;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("Ayarlar okunamadi: " + ex.Message);
        }
        return new AppConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex)
        {
            Log.Write("Ayarlar kaydedilemedi: " + ex.Message);
        }
    }

    private void Normalize()
    {
        SeekBackwardKey ??= new KeyBinding(Keys.Left);
        SeekForwardKey ??= new KeyBinding(Keys.Right);
        VolumeUpKey ??= new KeyBinding(Keys.Up);
        VolumeDownKey ??= new KeyBinding(Keys.Down);
        PlayPauseKey ??= new KeyBinding(Keys.Space);
        MuteKey ??= new KeyBinding(Keys.M, enabled: false);
        TargetProcesses ??= new List<string>();

        SeekBackwardSeconds = Math.Clamp(SeekBackwardSeconds, 0.5, 600);
        SeekForwardSeconds = Math.Clamp(SeekForwardSeconds, 0.5, 600);
        VolumeUpStep = Math.Clamp(VolumeUpStep, 1, 50);
        VolumeDownStep = Math.Clamp(VolumeDownStep, 1, 50);
        VolumeOsdSeconds = Math.Clamp(VolumeOsdSeconds, 0.5, 10);
    }

    public AppConfig Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonOptions);
        var copy = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions)!;
        copy.Normalize();
        return copy;
    }

    /// <summary>
    /// Surec adi oynatici listesinde mi. OnlyInTargetApps kapali olsa da listeye bakar;
    /// duraklatma/sarma tuslari listedekilerin disinda asla yutulmaz.
    /// </summary>
    public bool IsListedTarget(string processName)
    {
        if (string.IsNullOrEmpty(processName)) return false;

        var bare = Path.GetFileNameWithoutExtension(processName);
        foreach (var t in TargetProcesses)
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            var candidate = t.Trim();
            if (candidate.Equals(processName, StringComparison.OrdinalIgnoreCase)) return true;
            if (Path.GetFileNameWithoutExtension(candidate).Equals(bare, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Listedeki oynatici mi. Eski cagri adi; her zaman listeye bakar.</summary>
    public bool IsTargetProcess(string processName) => IsListedTarget(processName);
}
