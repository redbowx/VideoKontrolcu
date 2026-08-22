namespace VideoKontrolcu.Core;

/// <summary>
/// Tus yakalama ile medya/ses eylemlerini birbirine baglayan ana servis.
/// </summary>
public sealed class ControlService : IDisposable
{
    private readonly KeyboardHook _hook = new();
    private readonly MediaController _media = new();
    private readonly AudioController _audio = new();
    private readonly ActionWorker _worker = new();

    /// <summary>Kancayi Windows sessizce dusurmus olabilir; duzenli olarak yoklanir.</summary>
    private readonly System.Threading.Timer _watchdog;
    private static readonly TimeSpan WatchdogInterval = TimeSpan.FromSeconds(10);

    private AppConfig _config;
    private long _lastWarningTicks;
    private string _lastNotedForeground = string.Empty;
    private bool _disposed;

    /// <summary>Kullaniciya gosterilecek uyari (bildirim balonu).</summary>
    public event Action<string>? Warning;

    public ControlService(AppConfig config)
    {
        _config = config;
        Log.Verbose = config.VerboseLog;
        _hook.OnKeyDown = HandleKeyDown;
        _watchdog = new System.Threading.Timer(_ => RunWatchdog(), null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public MediaController Media => _media;

    public void Start()
    {
        _hook.Install();
        VolumeOsd.RepairShellWindows();
        _worker.Post(() => _media.EnsureInitialized());
        _watchdog.Change(WatchdogInterval, WatchdogInterval);
    }

    public void Stop()
    {
        _watchdog.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _hook.Uninstall();
        // Sessizce dondurulmus video kullaniciyi mahsur birakmasin.
        _worker.Post(() => _media.ReleaseSilentPause());
    }

    public void ApplyConfig(AppConfig config)
    {
        _config = config;
        Log.Verbose = config.VerboseLog;

        if (config.Active && !_hook.IsInstalled)
        {
            _hook.Install();
            _watchdog.Change(WatchdogInterval, WatchdogInterval);
        }
        else if (!config.Active && _hook.IsInstalled)
        {
            Stop();
        }
    }

    private void RunWatchdog()
    {
        if (_disposed || !_config.Active) return;
        try
        {
            _hook.Watchdog();
        }
        catch (Exception ex)
        {
            Log.Write("Kanca yoklamasinda hata: " + ex.Message);
        }
    }

    /// <summary>Ayarlar penceresindeki test dugmesi icin.</summary>
    public void PostTestSeek(double seconds)
    {
        var fg = ForegroundApp.Get();
        string proc = fg.IsValid ? fg.ProcessName : string.Empty;
        _worker.Post(() => _media.Seek(proc, TimeSpan.FromSeconds(seconds), _config.PreferVideoSession));
    }

    // --------------------------------------------------------------- tus akisi

    private bool HandleKeyDown(KeyEventInfo e)
    {
        var cfg = _config;
        if (!cfg.Active) return false;

        var fg = ForegroundApp.Get();
        bool isListed = fg.IsValid && cfg.IsListedTarget(fg.ProcessName);

        if (cfg.IgnoreGames && GameSurface.IsLikelyGame(fg, isListed))
        {
            NoteForeground(fg.IsValid ? fg.ProcessName : "(cozulemedi)");
            return false;
        }

        bool browserFullscreen = cfg.ControlBrowserMedia
            && fg.IsValid
            && GameSurface.IsBrowser(fg.ProcessName)
            && GameSurface.IsFullscreen(fg.Handle);

        if (!isListed && !browserFullscreen)
        {
            // Gunluge tus kodu yazilmaz: hedef disi uygulamalarda kullanici metin yaziyor
            // olabilir. Yalnizca on plandaki uygulamanin degistigi bir kez not edilir.
            NoteForeground(fg.IsValid ? fg.ProcessName : "(cozulemedi)");

            // Sarma ve duraklatma (bosluk) listedekilerin disinda asla yutulmaz.
            // Ses, kutu kapaliysa veya VolumeKeysEverywhere aciksa her yerde calisir.
            bool volumeEverywhere = cfg.VolumeKeysEverywhere || !cfg.OnlyInTargetApps;
            if (volumeEverywhere && HandleVolumeKeys(cfg, e, processId: 0))
                return true;

            return false;
        }

        string proc = fg.ProcessName;
        uint pid = fg.ProcessId;

        // Yazı kutusunda Space/oklar yazıya gitsin; tuş yutulmaz.
        if (cfg.PassThroughWhenTextFocused && TextFocus.IsTextInput(fg.Handle))
            return false;

        // --- geri sarma ---
        if (cfg.SeekBackwardKey.Matches(e.VirtualKey, e.Ctrl, e.Shift, e.Alt))
        {
            if (cfg.SeekMode == SeekMode.Passthrough) return false;
            double sec = cfg.SeekBackwardSeconds;
            Log.Debug($"geri sarma {sec}s ({proc})");
            _worker.Post(() => RunSeek(proc, TimeSpan.FromSeconds(-sec), cfg.PreferVideoSession));
            return true;
        }

        // --- ileri sarma ---
        if (cfg.SeekForwardKey.Matches(e.VirtualKey, e.Ctrl, e.Shift, e.Alt))
        {
            if (cfg.SeekMode == SeekMode.Passthrough) return false;
            double sec = cfg.SeekForwardSeconds;
            Log.Debug($"ileri sarma {sec}s ({proc})");
            _worker.Post(() => RunSeek(proc, TimeSpan.FromSeconds(sec), cfg.PreferVideoSession));
            return true;
        }

        // --- oynat / duraklat ---
        if (cfg.PlayPauseKey.Matches(e.VirtualKey, e.Ctrl, e.Shift, e.Alt))
        {
            if (e.IsRepeat) return true; // basili tutmada tekrar tetikleme
            var mode = cfg.PauseMode;
            Log.Debug($"duraklat/devam ({proc}, yontem={mode})");
            _worker.Post(() => RunPlayPause(proc, mode, cfg.PreferVideoSession));
            return true;
        }

        if (HandleVolumeKeys(cfg, e, pid)) return true;

        Log.Debug($"tus 0x{e.VirtualKey:X2}: eslesen kisayol yok ({proc}).");
        return false;
    }

    /// <summary>
    /// Ses kisayollari. <paramref name="processId"/> sifirsa ses dogrudan sistem ana
    /// seviyesine uygulanir (oynatici on planda degil).
    /// </summary>
    private bool HandleVolumeKeys(AppConfig cfg, KeyEventInfo e, uint processId)
    {
        var target = cfg.VolumeTarget;

        bool showOsd = cfg.ShowVolumeOsd;
        double osdSeconds = cfg.VolumeOsdSeconds;

        if (cfg.VolumeUpKey.Matches(e.VirtualKey, e.Ctrl, e.Shift, e.Alt))
        {
            int step = cfg.VolumeUpStep;
            _worker.Post(() => RunVolume(processId, step, target, showOsd, osdSeconds));
            return true;
        }

        if (cfg.VolumeDownKey.Matches(e.VirtualKey, e.Ctrl, e.Shift, e.Alt))
        {
            int step = cfg.VolumeDownStep;
            _worker.Post(() => RunVolume(processId, -step, target, showOsd, osdSeconds));
            return true;
        }

        if (cfg.MuteKey.Matches(e.VirtualKey, e.Ctrl, e.Shift, e.Alt))
        {
            if (e.IsRepeat) return true;
            _worker.Post(() =>
            {
                var result = _audio.ToggleMute(processId, target, showOsd, osdSeconds);
                Log.Debug($"sessiz kapsam={result.Scope} seviye={result.Percent}% muted={result.Muted}");
            });
            return true;
        }

        return false;
    }

    /// <summary>Hedef disi bir uygulama on plana geldiginde bunu bir kez gunluge yazar.</summary>
    private void NoteForeground(string processName)
    {
        if (!Log.Verbose) return;
        if (string.Equals(processName, _lastNotedForeground, StringComparison.OrdinalIgnoreCase)) return;
        _lastNotedForeground = processName;
        Log.Write($"on planda {processName} var; hedef listesinde degil, kisayollar islenmiyor.");
    }

    // ------------------------------------------------------------- eylemler

    private void RunSeek(string processName, TimeSpan delta, bool preferVideo)
    {
        var result = _media.Seek(processName, delta, preferVideo);
        Log.Debug("sarma sonucu: " + result);
        switch (result)
        {
            case MediaResult.NoSession:
                Warn("Etkin medya oturumu bulunamadı. Video oynatılıyor mu?");
                break;
            case MediaResult.NotSupported:
                Warn("Bu oynatıcı konum değiştirmeyi desteklemiyor. Ayarlardan "
                   + "sarma yöntemini \"Uyumluluk\" olarak seçebilirsiniz.");
                break;
        }
    }

    private void RunPlayPause(string processName, PauseMode mode, bool preferVideo)
    {
        var result = _media.TogglePlayPause(processName, mode, preferVideo);
        Log.Debug("duraklat/devam sonucu: " + result);
        if (result == MediaResult.NoSession)
            Warn("Etkin medya oturumu bulunamadı. Video oynatılıyor mu?");
    }

    private void RunVolume(uint processId, int step, VolumeTargetMode target, bool showOsd, double osdSeconds)
    {
        var result = _audio.AdjustVolume(processId, step, target, showOsd, osdSeconds);
        Log.Debug($"ses {step:+#;-#;0}% hedef={target} -> kapsam={result.Scope} seviye={result.Percent}%");
        if (!result.Success)
            Warn("Ses seviyesi değiştirilemedi.");
    }

    /// <summary>Ayni uyariyi saniyede bir defadan fazla gostermemek icin kisitla.</summary>
    private void Warn(string message)
    {
        long now = Environment.TickCount64;
        if (now - _lastWarningTicks < 8000) return;
        _lastWarningTicks = now;
        Warning?.Invoke(message);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watchdog.Dispose();
        _hook.Dispose();
        _media.ReleaseSilentPause();
        _worker.Dispose();
    }
}
