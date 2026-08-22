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
    private string? _pendingUpdateUrl;

    public TrayApplicationContext()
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
        var exitItem = new ToolStripMenuItem("Kapat", null, (_, _) => ExitApplication());

        var menu = new ContextMenuStrip();
        menu.Items.Add(settingsItem);
        menu.Items.Add(_activeItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(updateItem);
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
            if (string.IsNullOrEmpty(_pendingUpdateUrl)) return;
            UpdateChecker.OpenUrl(_pendingUpdateUrl);
        };
        UpdateTooltip();

        _service.Start();
        Log.Write($"Uygulama basladi. Etkin={_config.Active}, ilkCalistirma={firstRun}");

        // Program pencere acmadigi icin ilk calistirmada nerede oldugunu soyle.
        if (firstRun) ShowStartupHint();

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
            _pendingUpdateUrl = null;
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
                ShowBalloon("Güncelleme denetlenemedi", result.Error ?? "Bilinmeyen hata.", pendingUrl: null);
            return;
        }

        if (result.UpdateAvailable)
        {
            _pendingUpdateUrl = result.OpenUrl;
            string latest = result.Latest ?? "?";
            ShowBalloon(
                "Yeni sürüm var",
                $"Video Kontrolcü {latest} yayında (kurulu: {result.Current}). İndirmek için bu bildirime tıklayın.",
                pendingUrl: result.OpenUrl);
            return;
        }

        Log.Write($"Guncelleme yok. Kurulu={result.Current}, GitHub={result.Latest ?? "(yok)"}");
        if (manual)
        {
            ShowBalloon(
                "Güncelsiniz",
                $"Kurulu sürüm {result.Current}"
                + (result.Latest is null ? "." : $"; GitHub'daki son sürüm {result.Latest}."),
                pendingUrl: null);
        }
    }

    private void ShowBalloon(string title, string text, string? pendingUrl)
    {
        try
        {
            _pendingUpdateUrl = pendingUrl;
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
        _notifyIcon.Text = "Video Kontrolcü — " + state;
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

        if (_optionsForm.UninstallRequested || result == DialogResult.Abort)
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
        void Show() => ShowBalloon("Video Kontrolcü", message, pendingUrl: null);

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
            _lifetime.Cancel();
            _lifetime.Dispose();
            _service.Dispose();
            _notifyIcon.Dispose();
            _marshaler.Dispose();
        }
        base.Dispose(disposing);
    }
}
