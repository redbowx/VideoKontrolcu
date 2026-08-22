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
        var exitItem = new ToolStripMenuItem("Kapat", null, (_, _) => ExitApplication());

        var menu = new ContextMenuStrip();
        menu.Items.Add(settingsItem);
        menu.Items.Add(_activeItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = TrayIcon.LoadTrayIcon(),
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowOptions();
        UpdateTooltip();

        _service.Start();
        Log.Write($"Uygulama basladi. Etkin={_config.Active}, ilkCalistirma={firstRun}");

        // Program pencere acmadigi icin ilk calistirmada nerede oldugunu soyle.
        if (firstRun) ShowStartupHint();
    }

    /// <summary>
    /// Ilk calistirmada tepsi simgesini isaret eden kisa bir bildirim. Program hicbir
    /// pencere acmadigi icin, aksi halde "calismadi" izlenimi veriyor.
    /// </summary>
    private void ShowStartupHint()
    {
        try
        {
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
        void Show()
        {
            try
            {
                _notifyIcon.BalloonTipTitle = "Video Kontrolcü";
                _notifyIcon.BalloonTipText = message;
                _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
                _notifyIcon.ShowBalloonTip(4000);
            }
            catch (Exception ex)
            {
                Log.Write("Bildirim gosterilemedi: " + ex.Message);
            }
        }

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
            _service.Dispose();
            _notifyIcon.Dispose();
            _marshaler.Dispose();
        }
        base.Dispose(disposing);
    }
}
