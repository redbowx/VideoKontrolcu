using VideoKontrolcu.Core;

namespace VideoKontrolcu.UI;

/// <summary>
/// Pencere acmadan, yalnizca bildirim alaninda calisan uygulama baglami.
/// </summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _activeItem;
    private readonly ControlService _service;

    /// <summary>Gorunmez ust duzey pencere: UI koprusu + ikinci ornek mesaji.</summary>
    private readonly HiddenWindow _marshaler = new();

    private AppConfig _config;
    private OptionsForm? _optionsForm;
    private readonly CancellationTokenSource _lifetime = new();
    private UpdateCheckResult? _pendingUpdate;
    private BalloonKind _balloonKind;
    private readonly System.Windows.Forms.Timer _tooltipTimer;

    private enum BalloonKind { None, Update, WhatsNew }

    public TrayApplicationContext(bool showOptions = false)
    {
        // Ayar dosyasi henuz yoksa bu ilk calistirma demektir.
        bool firstRun = !File.Exists(AppConfig.ConfigPath);

        _config = AppConfig.Load();

        // Ikinci kez baslatilan ornek Ayarlar penceresini acmamizi ister.
        _marshaler.ShowOptionsRequested += ShowOptions;
        VolumeOsd.BindUi(_marshaler);

        // Kayit defteri gercegi ile ayar dosyasini eslestir ve diske yaz.
        SyncStartupFromRegistry();
        _config.Save();

        _service = new ControlService(_config);
        _service.Warning += OnServiceWarning;

        _activeItem = new ToolStripMenuItem("Etkin")
        {
            CheckOnClick = true,
            Checked = _config.Active
        };
        _activeItem.CheckedChanged += (_, _) => SetActive(_activeItem.Checked);

        var settingsItem = new ToolStripMenuItem("Ayarlar", null, (_, _) => ShowOptions())
        {
            Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold)
        };
        var updateItem = new ToolStripMenuItem("Güncelleme denetle", null, (_, _) => CheckForUpdate(manual: true));
        var whatsNewItem = new ToolStripMenuItem("Bu sürümde neler var", null, (_, _) => ShowWhatsNew());
        var exitItem = new ToolStripMenuItem("Kapat", null, (_, _) => ExitApplication());

        var menu = new ContextMenuStrip();
        menu.Items.Add(settingsItem);
        menu.Items.Add(_activeItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(updateItem);
        menu.Items.Add(whatsNewItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = TrayIcon.LoadTrayIcon(),
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowOptions();
        _notifyIcon.BalloonTipClicked += (_, _) =>
        {
            if (_balloonKind == BalloonKind.WhatsNew)
            {
                _balloonKind = BalloonKind.None;
                ShowWhatsNew();
                return;
            }
            if (_balloonKind == BalloonKind.Update
                && _pendingUpdate is { UpdateAvailable: true, Succeeded: true })
            {
                _balloonKind = BalloonKind.None;
                BeginApplyUpdate(_pendingUpdate);
            }
        };
        UpdateTooltip();

        _tooltipTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        _tooltipTimer.Tick += (_, _) => UpdateTooltip();
        _tooltipTimer.Start();

        _service.Start();
        Log.Write($"Uygulama basladi. Etkin={_config.Active}, ilkCalistirma={firstRun}, ayarlar={showOptions}");

        if (showOptions)
            _marshaler.BeginInvoke(ShowOptions);
        else if (firstRun)
            ShowStartupHint();
        else
            MaybeOfferWhatsNew();

        CheckForUpdate(manual: false);
    }

    /// <summary>
    /// Ilk calistirmada tepsi simgesini isaret eden kisa bir bildirim. Program hicbir
    /// pencere acmadigi icin, aksi halde "calismadi" izlenimi veriyor.
    /// </summary>
    private void ShowStartupHint()
    {
        try
        {
            _pendingUpdate = null;
            _balloonKind = BalloonKind.None;
            _notifyIcon.BalloonTipTitle = "Video Kontrolcü çalışıyor";
            _notifyIcon.BalloonTipText =
                "Program bildirim alanına yerleşti. Ayarlar için simgeye sağ tıklayın.";
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(6000);
        }
        catch (Exception ex)
        {
            Log.Write("Baslangic bildirimi gosterilemedi: " + ex.Message);
        }
    }

    private async void CheckForUpdate(bool manual)
    {
        if (!manual && !_config.CheckForUpdates) return;
        if (!manual && !UpdateChecker.IsDue(_config.LastUpdateCheckUtc)) return;

        try
        {
            if (!manual)
                await Task.Delay(TimeSpan.FromSeconds(8), _lifetime.Token);

            var result = await UpdateChecker.CheckAsync(_lifetime.Token);
            _config.LastUpdateCheckUtc = DateTime.UtcNow;
            _config.Save();

            void Show() => ShowUpdateResult(result, manual);
            if (_marshaler.IsHandleCreated && _marshaler.InvokeRequired)
                _marshaler.BeginInvoke(Show);
            else
                Show();
        }
        catch (OperationCanceledException)
        {
            // kapanis
        }
        catch (Exception ex)
        {
            Log.Write("Guncelleme denetimi basarisiz: " + ex.Message);
            if (manual)
                OnServiceWarning("Güncelleme denetlenemedi: " + ex.Message);
        }
    }

    private void ShowUpdateResult(UpdateCheckResult result, bool manual)
    {
        if (!result.Succeeded)
        {
            Log.Write("Guncelleme denetimi: " + result.Error);
            if (manual)
                ShowBalloon("Güncelleme denetlenemedi", result.Error ?? "Bilinmeyen hata.", BalloonKind.None);
            return;
        }

        if (result.UpdateAvailable)
        {
            _pendingUpdate = result;
            string latest = result.Latest ?? "?";
            ShowBalloon(
                "Yeni sürüm var",
                $"Video Kontrolcü {latest} yayında (kurulu: {result.Current}). Yüklemek için bu bildirime tıklayın.",
                BalloonKind.Update);
            return;
        }

        Log.Write($"Guncelleme yok. Kurulu={result.Current}, GitHub={result.Latest ?? "(yok)"}");
        if (manual)
        {
            ShowBalloon(
                "Güncelsiniz",
                $"Kurulu sürüm {result.Current}"
                + (result.Latest is null ? "." : $"; GitHub'daki son sürüm {result.Latest}."),
                BalloonKind.None);
        }
    }

    private void ShowBalloon(string title, string text, BalloonKind kind)
    {
        try
        {
            _balloonKind = kind;
            if (kind != BalloonKind.Update) _pendingUpdate = null;
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(8000);
        }
        catch (Exception ex)
        {
            Log.Write("Bildirim gosterilemedi: " + ex.Message);
        }
    }

    private void MaybeOfferWhatsNew()
    {
        string current = UpdateChecker.CurrentVersionString;
        if (string.Equals(_config.LastAnnouncedVersion, current, StringComparison.Ordinal))
            return;

        _config.LastAnnouncedVersion = current;
        _config.Save();
        ShowBalloon(
            "Video Kontrolcü " + current,
            "Yeniliklere bakmak ister misin? Bu bildirime tıkla — pencere kendiliğinden açılmaz.",
            BalloonKind.WhatsNew);
    }

    private void ShowWhatsNew()
    {
        using var form = new WhatsNewForm();
        form.ShowDialog();
    }

    private void BeginApplyUpdate(UpdateCheckResult result)
    {
        _pendingUpdate = null;
        if (UpdateDownloadForm.Run(_optionsForm is { IsDisposed: false } ? _optionsForm : null, result))
            ExitApplication();
    }

    private void SetActive(bool active)
    {
        if (_config.Active == active) return;
        _config.Active = active;
        _config.Save();
        _service.ApplyConfig(_config);
        UpdateTooltip();
    }

    private void UpdateTooltip()
    {
        // NotifyIcon.Text 63 karakter ile sinirlidir.
        string state = _config.Active ? "etkin" : "duraklatıldı";
        string label = _service.Media.LastSessionLabel;
        string text = string.IsNullOrEmpty(label)
            ? "Video Kontrolcü — " + state
            : "VK " + state + " · " + label;
        if (text.Length > 63) text = text[..63];
        try { _notifyIcon.Text = text; } catch { }
    }

    /// <summary>
    /// Otomatik baslatmanin tek dogru kaynagi kayit defteridir; kurulum programi veya
    /// kullanici bunu disaridan degistirmis olabilir.
    /// </summary>
    private void SyncStartupFromRegistry() => _config.RunAtStartup = StartupManager.IsEnabled();

    private void ShowOptions()
    {
        if (_optionsForm is { IsDisposed: false })
        {
            if (_optionsForm.WindowState == FormWindowState.Minimized)
                _optionsForm.WindowState = FormWindowState.Normal;
            _optionsForm.Activate();
            return;
        }

        // Pencere her acildiginda kayit defterinden tazele.
        SyncStartupFromRegistry();

        _optionsForm = new OptionsForm(_config, _service);
        var result = _optionsForm.ShowDialog();

        if (_optionsForm.UninstallRequested || _optionsForm.RestartForUpdate || result == DialogResult.Abort)
        {
            _optionsForm.Dispose();
            _optionsForm = null;
            ExitApplication();
            return;
        }

        if (result == DialogResult.OK && _optionsForm.Result is { } updated)
        {
            _config = updated;
            _config.Save();

            StartupManager.SetEnabled(_config.RunAtStartup);
            _service.ApplyConfig(_config);

            _activeItem.Checked = _config.Active;
            UpdateTooltip();
            Log.Write("Ayarlar guncellendi.");
        }

        _optionsForm.Dispose();
        _optionsForm = null;
    }

    private void OnServiceWarning(string message)
    {
        if (!_config.ShowNotifications) return;

        // Bildirim UI is parcaciginda gosterilmeli.
        void Show() => ShowBalloon("Video Kontrolcü", message, BalloonKind.None);

        try
        {
            if (_marshaler.InvokeRequired)
                _marshaler.BeginInvoke(Show);
            else
                Show();
        }
        catch (Exception ex)
        {
            Log.Write("Bildirim UI'ya aktarilamadi: " + ex.Message);
        }
    }

    private void ExitApplication()
    {
        Log.Write("Uygulama kapatiliyor.");
        _lifetime.Cancel();
        _tooltipTimer.Stop();
        _service.Stop();
        _service.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tooltipTimer.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
            _service.Dispose();
            _notifyIcon.Dispose();
            _marshaler.Dispose();
        }
        base.Dispose(disposing);
    }
}
