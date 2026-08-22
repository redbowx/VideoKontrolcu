using Windows.Foundation;
using Windows.Media.Control;

namespace VideoKontrolcu.Core;

public enum MediaResult
{
    Ok,
    NoSession,
    NotSupported,
    Failed
}

/// <summary>
/// Windows "System Media Transport Controls" oturumu uzerinden oynatma denetimi.
/// Tus oynaticiya gonderilmedigi icin oynatici kendi kontrol katmanini (oynatma cubugu) acmaz.
/// </summary>
public sealed class MediaController
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    // Hizli ard arda basislarda konumu yerelde biriktir; her basista SMTC uzerinden
    // okumak gecikmeli deger dondurdugu icin sarma miktari sasar.
    private GlobalSystemMediaTransportControlsSession? _seekSession;
    private TimeSpan _virtualPosition;
    private long _lastSeekTicks;
    private bool _lastSeekWasPlaying;

    // Sessiz duraklatma: oynatma hizini 0 yapip beklettigimiz oturum ve eski hizi.
    private GlobalSystemMediaTransportControlsSession? _silentSession;
    private double _silentRate = 1.0;

    private static readonly TimeSpan AccumulateWindow = TimeSpan.FromMilliseconds(1200);

    /// <summary>
    /// WinRT cagrilari yanit vermezse is parcacigi sonsuza kadar beklememeli; aksi halde
    /// kuyruktaki butun eylemler (ses dahil) kilitlenir.
    /// </summary>
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Tepside gösterilecek son seçilen oturum (ör. Filmler ve TV).</summary>
    public string LastSessionLabel { get; private set; } = "";

    /// <summary>Surec adindan medya oturumu kimligi (AUMID) icin ipucu.</summary>
    private static string? AumidHint(string processName) =>
        Path.GetFileNameWithoutExtension(processName).ToLowerInvariant() switch
        {
            "video.ui" => "ZuneVideo",
            "microsoft.media.player" => "ZuneMusic",
            "microsoft.photos" => "Photos",
            "wmplayer" => "wmplayer",
            _ => null
        };

    public bool IsReady => _manager is not null;

    /// <summary>Bekleyen WinRT cagrisi; zaman asiminda false doner (cagri arka planda birakilir).</summary>
    private static bool Wait(IAsyncOperation<bool> operation, string what)
    {
        try
        {
            var task = operation.AsTask();
            if (!task.Wait(CallTimeout))
            {
                Log.Write("Medya cagrisi zaman asimina ugradi: " + what);
                return false;
            }
            return task.Result;
        }
        catch (Exception ex)
        {
            Log.Write("Medya cagrisi basarisiz (" + what + "): " + ex.Message);
            return false;
        }
    }

    public void EnsureInitialized()
    {
        if (_manager is not null) return;
        try
        {
            var task = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
            if (!task.Wait(CallTimeout))
            {
                Log.Write("Medya oturum yoneticisi zaman asimina ugradi.");
                return;
            }
            _manager = task.Result;
            Log.Write("Medya oturum yoneticisi hazir.");
        }
        catch (Exception ex)
        {
            Log.Write("Medya oturum yoneticisi baslatilamadi: " + ex.Message);
        }
    }

    private GlobalSystemMediaTransportControlsSession? PickSession(string processName, bool preferVideo)
    {
        EnsureInitialized();
        if (_manager is null) return null;

        try
        {
            var sessions = _manager.GetSessions();
            var hint = AumidHint(processName);
            GlobalSystemMediaTransportControlsSession? picked = null;

            if (hint is not null)
            {
                foreach (var s in sessions)
                {
                    if (s.SourceAppUserModelId?.Contains(hint, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        picked = s;
                        break;
                    }
                }
            }

            if (picked is null && preferVideo)
            {
                picked = FirstMatching(sessions, playing: true, videoOnly: true)
                      ?? FirstMatching(sessions, playing: false, videoOnly: true)
                      ?? FirstMatching(sessions, playing: true, videoOnly: false);
            }

            picked ??= FirstMatching(sessions, playing: true, videoOnly: false);
            picked ??= _manager.GetCurrentSession();
            picked ??= sessions.Count > 0 ? sessions[0] : null;

            if (picked is not null)
                LastSessionLabel = FriendlyAumid(picked.SourceAppUserModelId);
            return picked;
        }
        catch (Exception ex)
        {
            Log.Write("Oturum secilemedi: " + ex.Message);
            _manager = null;
            return null;
        }
    }

    private GlobalSystemMediaTransportControlsSession? FirstMatching(
        IEnumerable<GlobalSystemMediaTransportControlsSession> sessions, bool playing, bool videoOnly)
    {
        foreach (var s in sessions)
        {
            if (playing && s.GetPlaybackInfo().PlaybackStatus !=
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                continue;
            if (videoOnly && LooksLikeMusicAumid(s.SourceAppUserModelId)) continue;
            return s;
        }
        return null;
    }

    private static bool LooksLikeMusicAumid(string? id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        return id.Contains("Spotify", StringComparison.OrdinalIgnoreCase)
            || id.Contains("iTunes", StringComparison.OrdinalIgnoreCase)
            || id.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase)
            || id.Contains("AmazonMusic", StringComparison.OrdinalIgnoreCase)
            || id.Contains("Deezer", StringComparison.OrdinalIgnoreCase)
            || id.Contains("TIDAL", StringComparison.OrdinalIgnoreCase)
            || id.Contains("SoundCloud", StringComparison.OrdinalIgnoreCase)
            || id.Contains("Yandex.Music", StringComparison.OrdinalIgnoreCase);
    }

    public static string FriendlyAumid(string? aumid)
    {
        if (string.IsNullOrEmpty(aumid)) return "medya";
        if (aumid.Contains("ZuneVideo", StringComparison.OrdinalIgnoreCase)
            || aumid.Contains("Video.UI", StringComparison.OrdinalIgnoreCase))
            return "Filmler ve TV";
        if (aumid.Contains("ZuneMusic", StringComparison.OrdinalIgnoreCase))
            return "Media Player";
        if (aumid.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (aumid.Contains("Photos", StringComparison.OrdinalIgnoreCase)) return "Fotoğraflar";
        if (aumid.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (aumid.Contains("MSEdge", StringComparison.OrdinalIgnoreCase)
            || aumid.Contains("MicrosoftEdge", StringComparison.OrdinalIgnoreCase))
            return "Edge";
        if (aumid.Contains("Firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";

        int bang = aumid.LastIndexOf('!');
        string tail = bang >= 0 && bang < aumid.Length - 1 ? aumid[(bang + 1)..] : aumid;
        int lastDot = tail.LastIndexOf('.');
        if (lastDot >= 0 && lastDot < tail.Length - 1) tail = tail[(lastDot + 1)..];
        return tail.Length > 24 ? tail[..24] : tail;
    }

    /// <summary>Oynatma hizi sifir mi (yani bizim sessiz duraklatmamiz veya benzeri).</summary>
    private static bool IsFrozen(GlobalSystemMediaTransportControlsSessionPlaybackInfo info)
    {
        double rate = info.PlaybackRate ?? 1.0;
        return Math.Abs(rate) < 0.0001;
    }

    public MediaResult Seek(string processName, TimeSpan delta, bool preferVideo = true)
    {
        var session = PickSession(processName, preferVideo);
        if (session is null) return MediaResult.NoSession;

        try
        {
            var info = session.GetPlaybackInfo();
            if (info.Controls.IsPlaybackPositionEnabled != true)
                return MediaResult.NotSupported;

            var timeline = session.GetTimelineProperties();

            // Hizi sifirlanmis (sessizce duraklatilmis) oturumda konum ilerlemez.
            bool playing = info.PlaybackStatus ==
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && !IsFrozen(info);

            TimeSpan basePosition;
            long now = Environment.TickCount64;
            var sinceLast = TimeSpan.FromMilliseconds(now - _lastSeekTicks);

            if (ReferenceEquals(session, _seekSession) && sinceLast < AccumulateWindow)
            {
                // Onceki hedeften devam et; oynatiliyorsa arada gecen sureyi de ekle.
                basePosition = _virtualPosition + (_lastSeekWasPlaying ? sinceLast : TimeSpan.Zero);
            }
            else
            {
                basePosition = timeline.Position;
            }

            var start = timeline.StartTime;
            var end = timeline.EndTime;
            var target = basePosition + delta;

            if (target < start) target = start;
            if (end > start)
            {
                var limit = end - TimeSpan.FromMilliseconds(600);
                if (limit < start) limit = start;
                if (target > limit) target = limit;
            }

            _seekSession = session;
            _virtualPosition = target;
            _lastSeekTicks = now;
            _lastSeekWasPlaying = playing;

            if (!Wait(session.TryChangePlaybackPositionAsync(target.Ticks), "sarma"))
            {
                Log.Write("Sarma reddedildi. Hedef=" + target + ", oynatici=" + processName);
                return MediaResult.Failed;
            }
            return MediaResult.Ok;
        }
        catch (Exception ex)
        {
            Log.Write("Sarma hatasi: " + ex.Message);
            return MediaResult.Failed;
        }
    }

    /// <summary>
    /// Duraklat / devam et. <see cref="PauseMode.SilentRate"/> modunda oynatici gercekte
    /// "duraklatildi" durumuna gecmez; oynatma hizi 0 yapilir. Oynatici kendini hala
    /// "oynatiyor" saydigi icin oynatma cubugunu ekrana getirmez.
    /// </summary>
    public MediaResult TogglePlayPause(string processName, PauseMode mode, bool preferVideo = true)
    {
        var session = PickSession(processName, preferVideo);
        if (session is null) return MediaResult.NoSession;

        try
        {
            var info = session.GetPlaybackInfo();
            var status = info.PlaybackStatus;
            bool rateSupported = info.Controls.IsPlaybackRateEnabled == true;

            Log.Debug($"oturum={session.SourceAppUserModelId} durum={status} "
                    + $"hiz={info.PlaybackRate?.ToString() ?? "yok"} hizDestegi={rateSupported}");

            // Duraklatma sonrasi biriktirilmis konum gecersizdir.
            _seekSession = null;

            // 1) Hizi sifirlanmis oturum: eski hizina dondur.
            if (IsFrozen(info))
            {
                double back = _silentRate > 0 ? _silentRate : 1.0;
                bool resumed = Wait(session.TryChangePlaybackRateAsync(back), "hiz geri alma");
                if (status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                    resumed &= Wait(session.TryPlayAsync(), "oynat");
                _silentSession = null;
                return resumed ? MediaResult.Ok : MediaResult.Failed;
            }

            // 2) Gercekten duraklatilmis oturum: oynat.
            if (status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                return Wait(session.TryPlayAsync(), "oynat") ? MediaResult.Ok : MediaResult.Failed;

            // 3) Oynuyor: once sessiz duraklatmayi dene.
            if (mode == PauseMode.SilentRate && rateSupported)
            {
                double current = info.PlaybackRate ?? 1.0;
                _silentRate = current > 0 ? current : 1.0;
                if (Wait(session.TryChangePlaybackRateAsync(0.0), "sessiz duraklatma"))
                {
                    _silentSession = session;
                    return MediaResult.Ok;
                }
                Log.Write("Sessiz duraklatma reddedildi; normal duraklatmaya dusuluyor.");
            }

            if (info.Controls.IsPlayPauseToggleEnabled == true)
                return Wait(session.TryTogglePlayPauseAsync(), "duraklat/devam") ? MediaResult.Ok : MediaResult.Failed;

            return Wait(session.TryPauseAsync(), "duraklat") ? MediaResult.Ok : MediaResult.Failed;
        }
        catch (Exception ex)
        {
            Log.Write("Oynat/duraklat hatasi: " + ex.Message);
            return MediaResult.Failed;
        }
    }

    /// <summary>
    /// Program kapanirken veya devre disi birakilirken sessizce dondurulmus oturumu
    /// serbest birakir; aksi halde video kullanici mudahale edene kadar donuk kalir.
    /// </summary>
    public void ReleaseSilentPause()
    {
        var session = _silentSession;
        if (session is null) return;
        _silentSession = null;
        try
        {
            double back = _silentRate > 0 ? _silentRate : 1.0;
            Wait(session.TryChangePlaybackRateAsync(back), "cikista hiz geri alma");
        }
        catch (Exception ex)
        {
            Log.Write("Sessiz duraklatma geri alinamadi: " + ex.Message);
        }
    }

    /// <summary>Ayarlar penceresindeki tani islevi icin oturum ozeti.</summary>
    public string DescribeCurrentSession()
    {
        EnsureInitialized();
        if (_manager is null) return "Windows medya oturum servisine bağlanılamadı.";

        try
        {
            var sessions = _manager.GetSessions();
            if (sessions.Count == 0)
                return "Şu anda etkin bir medya oturumu yok.\r\n\r\nBir video başlatıp tekrar deneyin.";

            var lines = new List<string>();
            foreach (var s in sessions)
            {
                var info = s.GetPlaybackInfo();
                var tl = s.GetTimelineProperties();
                lines.Add("Uygulama : " + s.SourceAppUserModelId);
                lines.Add("Durum    : " + info.PlaybackStatus + "  (hız " + (info.PlaybackRate ?? 1.0) + ")");
                lines.Add("Konum    : " + Fmt(tl.Position) + " / " + Fmt(tl.EndTime));
                lines.Add("Sarma    : " + (info.Controls.IsPlaybackPositionEnabled == true ? "DESTEKLENİYOR" : "desteklenmiyor"));
                lines.Add("Duraklat : " + (info.Controls.IsPauseEnabled == true ? "DESTEKLENİYOR" : "desteklenmiyor"));
                lines.Add("Sessiz duraklatma : " + (info.Controls.IsPlaybackRateEnabled == true ? "DESTEKLENİYOR" : "desteklenmiyor"));
                lines.Add(new string('-', 46));
            }
            return string.Join("\r\n", lines);
        }
        catch (Exception ex)
        {
            return "Oturum bilgisi alınamadı: " + ex.Message;
        }
    }

    private static string Fmt(TimeSpan t) =>
        ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
}
