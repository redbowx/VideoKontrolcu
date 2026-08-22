using VideoKontrolcu.Core;

namespace VideoKontrolcu.UI;

public sealed class OptionsForm : Form
{
    private readonly AppConfig _config;
    private readonly ControlService _service;

    private readonly HotkeyBox _seekBack = new();
    private readonly HotkeyBox _seekFwd = new();
    private readonly HotkeyBox _playPause = new();
    private readonly HotkeyBox _volUp = new();
    private readonly HotkeyBox _volDown = new();
    private readonly HotkeyBox _mute = new();

    private readonly NumericUpDown _seekBackSec = SecondsBox();
    private readonly NumericUpDown _seekFwdSec = SecondsBox();
    private readonly NumericUpDown _volUpStep = NumBox(1m, 50m, 1m, 0);
    private readonly NumericUpDown _volDownStep = NumBox(1m, 50m, 1m, 0);

    private readonly ComboBox _seekMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _volumeTarget = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _pauseMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    private readonly CheckBox _active = new() { Text = "Program etkin (kısayollar çalışsın)", AutoSize = true };
    private readonly CheckBox _startup = new() { Text = "Windows ile birlikte başlat", AutoSize = true };
    private readonly CheckBox _notify = new() { Text = "Sorun oluştuğunda bildirim göster", AutoSize = true };
    private readonly CheckBox _verbose = new() { Text = "Ayrıntılı günlük tut (sorun giderme)", AutoSize = true };
    private readonly CheckBox _checkUpdates = new()
    {
        Text = "Açılışta GitHub'dan yeni sürüm denetle (günde en fazla bir kez)",
        AutoSize = true
    };
    private readonly Button _checkNow = new()
    {
        Text = "Şimdi denetle",
        Width = 140,
        Height = 26,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 0, 0, 0)
    };
    private readonly CheckBox _preferVideo = new()
    {
        Text = "Spotify açıkken sarmayı filme / videoya uygula (tepside hangi oturum yazılır)",
        AutoSize = true
    };
    private readonly CheckBox _ignoreGames = new()
    {
        Text = "Oyun ekranında (tam ekran / Steam-Epic-Xbox-Riot) kısayolları durdur",
        AutoSize = true
    };
    private readonly CheckBox _controlBrowser = new()
    {
        Text = "Tam ekran tarayıcıda (YouTube vb.) kendi sarma süremizi ve sesi kullan",
        AutoSize = true
    };
    private readonly CheckBox _passText = new()
    {
        Text = "Yazı kutusundayken kısayolları yutma (Space ve oklar yazıya gitsin)",
        AutoSize = true
    };
    private readonly CheckBox _volumeEverywhere = new()
    {
        Text = "Ses kısayolları her uygulamada çalışsın (oynatıcı ön planda olmasa da)",
        AutoSize = true
    };
    private readonly CheckBox _showVolumeOsd = new()
    {
        Text = "Windows ses göstergesini göster (yalnızca sistem sesi değişince)",
        AutoSize = true
    };
    private readonly NumericUpDown _osdSeconds = OsdSecondsBox();
    private readonly CheckBox _onlyTargets = new()
    {
        Text = "Yalnızca aşağıdaki uygulamalar ön plandayken çalış",
        AutoSize = true
    };
    private readonly TextBox _processes = new()
    {
        Multiline = true,
        ScrollBars = ScrollBars.Vertical,
        Height = 84,
        Dock = DockStyle.Fill
    };

    /// <summary>Kaydedilmis yeni ayarlar (Kaydet'e basildiysa dolu).</summary>
    public AppConfig? Result { get; private set; }

    /// <summary>Kullanici programi kaldirdi; ana dongu cikmali.</summary>
    public bool UninstallRequested { get; private set; }

    /// <summary>Guncelleme kurulumu baslatildi; uygulama cikmali.</summary>
    public bool RestartForUpdate { get; private set; }

    public OptionsForm(AppConfig config, ControlService service)
    {
        _config = config.Clone();
        _service = service;

        Text = "Video Kontrolcü — Ayarlar";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(584, 1140);
        AutoScroll = false;
        KeyPreview = false;

        try { Icon = TrayIcon.LoadAppIcon(); } catch { }

        BuildLayout();
        LoadFromConfig();
        Load += (_, _) => FitToWorkingArea();
    }

    /// <summary>
    /// Pencereyi gorev cubugunun ustundeki calisma alanina sigdirir; tasiyorsa icerik kayar,
    /// Kaydet/Iptal cubugu her zaman gorunur kalir.
    /// </summary>
    private void FitToWorkingArea()
    {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        const int margin = 16;

        int maxW = Math.Max(480, wa.Width - margin * 2);
        int maxH = Math.Max(420, wa.Height - margin * 2);

        int w = Math.Min(Width, maxW);
        int h = Math.Min(Height, maxH);
        Size = new Size(w, h);
        MaximumSize = new Size(maxW, maxH);

        StartPosition = FormStartPosition.Manual;
        Left = wa.Left + Math.Max(0, (wa.Width - Width) / 2);
        Top = wa.Top + Math.Max(0, (wa.Height - Height) / 2);
    }

    private static NumericUpDown NumBox(decimal min, decimal max, decimal step, int decimals) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = step,
        DecimalPlaces = decimals,
        Width = 70,
        TextAlign = HorizontalAlignment.Center
    };

    /// <summary>Saniye kutusu: yarim saniyelik adim, tam sayilarda ",0" gostermez.</summary>
    private static NumericUpDown SecondsBox() => new DecimalBox
    {
        Minimum = 0.5m,
        Maximum = 600m,
        Increment = 0.5m,
        Width = 70,
        TextAlign = HorizontalAlignment.Center
    };

    private static NumericUpDown OsdSecondsBox() => new DecimalBox
    {
        Minimum = 0.5m,
        Maximum = 10m,
        Increment = 0.5m,
        Width = 70,
        TextAlign = HorizontalAlignment.Center
    };

    private void BuildLayout()
    {
        var root = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(14, 12, 14, 12)
        };

        root.Controls.Add(BuildSeekGroup());
        root.Controls.Add(BuildPlaybackGroup());
        root.Controls.Add(BuildVolumeGroup());
        root.Controls.Add(BuildAppGroup());
        root.Controls.Add(BuildHint());

        // Dock sirasi onemli: alt cubuk once eklenmeli ki Fill panel altina yerlessin.
        Controls.Add(BuildButtonBar());
        Controls.Add(root);
        root.BringToFront();

        // Bos bir alana tiklandiginda odagi birak; boylece kisayol kutusu
        // klavyeyi dinlemeyi keser.
        AttachFocusRelease(this);
    }

    private const int GroupWidth = 536;

    private static GroupBox Group(string title, Control content, int height)
    {
        content.Dock = DockStyle.Fill;
        var box = new GroupBox
        {
            Text = title,
            Width = GroupWidth,
            Height = height,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 10)
        };
        box.Controls.Add(content);
        return box;
    }

    private static TableLayoutPanel Rows(int columns)
    {
        var t = new TableLayoutPanel
        {
            ColumnCount = columns,
            Dock = DockStyle.Fill,
            AutoSize = false
        };
        return t;
    }

    private static Label Lbl(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 3, 6, 3)
    };

    private Control BuildSeekGroup()
    {
        var t = Rows(4);
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowCount = 4;
        for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        _seekBack.Width = 160;
        _seekFwd.Width = 160;

        t.Controls.Add(Lbl("Geri sarma tuşu"), 0, 0);
        t.Controls.Add(_seekBack, 1, 0);
        t.Controls.Add(Lbl("Süre"), 2, 0);
        t.Controls.Add(WithSuffix(_seekBackSec, "saniye"), 3, 0);

        t.Controls.Add(Lbl("İleri sarma tuşu"), 0, 1);
        t.Controls.Add(_seekFwd, 1, 1);
        t.Controls.Add(Lbl("Süre"), 2, 1);
        t.Controls.Add(WithSuffix(_seekFwdSec, "saniye"), 3, 1);

        _seekMode.Width = 352;
        _seekMode.Anchor = AnchorStyles.Left;
        _seekMode.Items.Add("Medya oturumu — oynatma çubuğu belirmez (önerilen)");
        _seekMode.Items.Add("Uyumluluk — tuşu oynatıcıya ilet");
        t.Controls.Add(Lbl("Sarma yöntemi"), 0, 2);
        t.SetColumnSpan(_seekMode, 3);
        t.Controls.Add(_seekMode, 1, 2);

        var test = new Button
        {
            Text = "Medya oturumunu incele / test et",
            Width = 240,
            Height = 26,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 2, 0, 0)
        };
        test.Click += (_, _) => ShowDiagnostics();
        t.Controls.Add(new Label { Text = "", AutoSize = true }, 0, 3);
        t.SetColumnSpan(test, 3);
        t.Controls.Add(test, 1, 3);

        return Group("İleri / Geri Sarma", t, 168);
    }

    private Control BuildPlaybackGroup()
    {
        var t = Rows(2);
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowCount = 2;
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        _playPause.Width = 160;
        t.Controls.Add(Lbl("Duraklat / Devam"), 0, 0);
        t.Controls.Add(_playPause, 1, 0);

        _pauseMode.Width = 352;
        _pauseMode.Anchor = AnchorStyles.Left;
        _pauseMode.Items.Add("Sessiz — oynatma çubuğu belirmez (önerilen)");
        _pauseMode.Items.Add("Normal duraklatma — oynatıcı çubuğu açabilir");
        t.Controls.Add(Lbl("Duraklatma yöntemi"), 0, 1);
        t.Controls.Add(_pauseMode, 1, 1);

        return Group("Oynatma", t, 110);
    }

    private Control BuildVolumeGroup()
    {
        var t = Rows(4);
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowCount = 7;
        for (int i = 0; i < 4; i++) t.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        _volUp.Width = 160;
        _volDown.Width = 160;
        _mute.Width = 160;

        t.Controls.Add(Lbl("Sesi arttır"), 0, 0);
        t.Controls.Add(_volUp, 1, 0);
        t.Controls.Add(Lbl("Adım"), 2, 0);
        t.Controls.Add(WithSuffix(_volUpStep, "%"), 3, 0);

        t.Controls.Add(Lbl("Sesi azalt"), 0, 1);
        t.Controls.Add(_volDown, 1, 1);
        t.Controls.Add(Lbl("Adım"), 2, 1);
        t.Controls.Add(WithSuffix(_volDownStep, "%"), 3, 1);

        t.Controls.Add(Lbl("Sessize al"), 0, 2);
        t.Controls.Add(_mute, 1, 2);

        _volumeTarget.Width = 352;
        _volumeTarget.Anchor = AnchorStyles.Left;
        _volumeTarget.Items.Add("Sadece oynatıcı uygulamanın sesi (önerilen)");
        _volumeTarget.Items.Add("Sistem ana ses seviyesi");
        _volumeTarget.Items.Add("Her ikisi de (oynatıcı + sistem)");
        t.Controls.Add(Lbl("Ses hedefi"), 0, 3);
        t.SetColumnSpan(_volumeTarget, 3);
        t.Controls.Add(_volumeTarget, 1, 3);

        t.SetColumnSpan(_volumeEverywhere, 4);
        t.Controls.Add(_volumeEverywhere, 0, 4);

        t.SetColumnSpan(_showVolumeOsd, 4);
        t.Controls.Add(_showVolumeOsd, 0, 5);

        var osdDuration = WithSuffix(_osdSeconds, "saniye");
        t.Controls.Add(Lbl("Gösterge süresi"), 0, 6);
        t.Controls.Add(osdDuration, 1, 6);
        t.SetColumnSpan(osdDuration, 3);

        _showVolumeOsd.CheckedChanged += (_, _) => _osdSeconds.Enabled = _showVolumeOsd.Checked;

        return Group("Ses", t, 256);
    }

    private Control BuildAppGroup()
    {
        var t = Rows(1);
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowCount = 13;
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        t.Controls.Add(_active, 0, 0);
        t.Controls.Add(_startup, 0, 1);
        t.Controls.Add(_notify, 0, 2);
        t.Controls.Add(_verbose, 0, 3);
        t.Controls.Add(_checkUpdates, 0, 4);

        var checkRow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0),
            Anchor = AnchorStyles.Left
        };
        _checkNow.Click += OnCheckNowClick;
        checkRow.Controls.Add(_checkNow);
        checkRow.Controls.Add(new Label
        {
            Text = "Kurulu sürüm: " + UpdateChecker.CurrentVersionString,
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(10, 6, 0, 0)
        });
        t.Controls.Add(checkRow, 0, 5);
        t.Controls.Add(_preferVideo, 0, 6);
        t.Controls.Add(_ignoreGames, 0, 7);
        t.Controls.Add(_controlBrowser, 0, 8);
        t.Controls.Add(_passText, 0, 9);
        t.Controls.Add(_onlyTargets, 0, 10);
        t.Controls.Add(new Label
        {
            Text = "Uygulama listesi (her satıra bir süreç adı):",
            AutoSize = true,
            ForeColor = SystemColors.GrayText
        }, 0, 11);
        t.Controls.Add(_processes, 0, 12);

        _onlyTargets.CheckedChanged += (_, _) => _processes.Enabled = _onlyTargets.Checked;

        return Group("Uygulama", t, 470);
    }

    private static Control BuildHint()
    {
        return new Label
        {
            Width = GroupWidth,
            Height = 86,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(2, 0, 0, 6),
            Text = "İpucu: Bir kısayol kutusuna tıklayıp istediğiniz tuşa basın. "
                 + "Atamayı kaldırmak için Delete tuşunu kullanın.\r\n"
                 + "Duraklatma (boşluk) ve sarma, üstteki kutu kapalı olsa bile yalnızca "
                 + "listedeki oynatıcılarda yutulur; başka yerde yazı yazabilirsiniz.\r\n"
                 + "Kutu kapalıysa ses kısayolları her uygulamada çalışır. "
                 + "Çakışmaması için değiştiricili bir kısayol seçin (ör. Ctrl + Yukarı Ok)."
        };
    }

    private Control BuildButtonBar()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 52
        };

        var uninstall = new Button
        {
            Text = "Programı kaldır...",
            Width = 148,
            Height = 30,
            Location = new Point(14, 10)
        };
        uninstall.Click += OnUninstallClick;

        var cancel = new Button
        {
            Text = "İptal",
            Width = 110,
            Height = 30,
            DialogResult = DialogResult.Cancel,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        var save = new Button
        {
            Text = "Kaydet",
            Width = 110,
            Height = 30,
            DialogResult = DialogResult.OK,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        void LayoutButtons()
        {
            cancel.Location = new Point(panel.ClientSize.Width - 14 - cancel.Width, 10);
            save.Location = new Point(cancel.Left - 8 - save.Width, 10);
        }

        panel.Resize += (_, _) => LayoutButtons();
        panel.Controls.Add(uninstall);
        panel.Controls.Add(save);
        panel.Controls.Add(cancel);
        LayoutButtons();

        save.Click += (_, _) =>
        {
            SaveToConfig();
            if (!ConfirmGlobalVolumeKeys())
            {
                DialogResult = DialogResult.None;
                return;
            }
            Result = _config;
        };

        AcceptButton = save;
        CancelButton = cancel;
        return panel;
    }

    private void OnUninstallClick(object? sender, EventArgs e)
    {
        if (!Uninstaller.Run(this)) return;
        UninstallRequested = true;
        DialogResult = DialogResult.Abort;
        Close();
    }

    /// <summary>Tiklanan bos alanlarda odagi temizler (kapsayicilara ozyinelemeli baglanir).</summary>
    private void AttachFocusRelease(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is GroupBox or Panel or TableLayoutPanel or FlowLayoutPanel or Label)
            {
                child.MouseDown += (_, _) => ActiveControl = null;
                AttachFocusRelease(child);
            }
        }
    }

    private static Control WithSuffix(Control control, string suffix)
    {
        var p = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            WrapContents = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 0, 0)
        };
        control.Margin = new Padding(0, 0, 5, 0);
        p.Controls.Add(control);
        p.Controls.Add(new Label { Text = suffix, AutoSize = true, Margin = new Padding(0, 4, 0, 0) });
        return p;
    }

    // ------------------------------------------------------------ veri akisi

    private void LoadFromConfig()
    {
        _seekBack.Binding = _config.SeekBackwardKey;
        _seekFwd.Binding = _config.SeekForwardKey;
        _playPause.Binding = _config.PlayPauseKey;
        _volUp.Binding = _config.VolumeUpKey;
        _volDown.Binding = _config.VolumeDownKey;
        _mute.Binding = _config.MuteKey;

        _seekBackSec.Value = (decimal)_config.SeekBackwardSeconds;
        _seekFwdSec.Value = (decimal)_config.SeekForwardSeconds;
        _volUpStep.Value = _config.VolumeUpStep;
        _volDownStep.Value = _config.VolumeDownStep;

        _seekMode.SelectedIndex = _config.SeekMode == SeekMode.MediaSession ? 0 : 1;
        _pauseMode.SelectedIndex = _config.PauseMode == PauseMode.SilentRate ? 0 : 1;
        _volumeEverywhere.Checked = _config.VolumeKeysEverywhere;
        _preferVideo.Checked = _config.PreferVideoSession;
        _ignoreGames.Checked = _config.IgnoreGames;
        _controlBrowser.Checked = _config.ControlBrowserMedia;
        _passText.Checked = _config.PassThroughWhenTextFocused;
        _showVolumeOsd.Checked = _config.ShowVolumeOsd;
        _osdSeconds.Value = (decimal)_config.VolumeOsdSeconds;
        _osdSeconds.Enabled = _showVolumeOsd.Checked;
        _volumeTarget.SelectedIndex = _config.VolumeTarget switch
        {
            VolumeTargetMode.Player => 0,
            VolumeTargetMode.System => 1,
            _ => 2
        };

        _active.Checked = _config.Active;
        _startup.Checked = _config.RunAtStartup;
        _notify.Checked = _config.ShowNotifications;
        _verbose.Checked = _config.VerboseLog;
        _checkUpdates.Checked = _config.CheckForUpdates;
        _onlyTargets.Checked = _config.OnlyInTargetApps;
        _processes.Lines = _config.TargetProcesses.ToArray();
        _processes.Enabled = _onlyTargets.Checked;
    }

    private void SaveToConfig()
    {
        _config.SeekBackwardKey = _seekBack.Binding;
        _config.SeekForwardKey = _seekFwd.Binding;
        _config.PlayPauseKey = _playPause.Binding;
        _config.VolumeUpKey = _volUp.Binding;
        _config.VolumeDownKey = _volDown.Binding;
        _config.MuteKey = _mute.Binding;

        _config.SeekBackwardSeconds = (double)_seekBackSec.Value;
        _config.SeekForwardSeconds = (double)_seekFwdSec.Value;
        _config.VolumeUpStep = (int)_volUpStep.Value;
        _config.VolumeDownStep = (int)_volDownStep.Value;

        _config.SeekMode = _seekMode.SelectedIndex == 0 ? SeekMode.MediaSession : SeekMode.Passthrough;
        _config.PauseMode = _pauseMode.SelectedIndex == 0 ? PauseMode.SilentRate : PauseMode.MediaSession;
        _config.VolumeKeysEverywhere = _volumeEverywhere.Checked;
        _config.PreferVideoSession = _preferVideo.Checked;
        _config.IgnoreGames = _ignoreGames.Checked;
        _config.ControlBrowserMedia = _controlBrowser.Checked;
        _config.PassThroughWhenTextFocused = _passText.Checked;
        _config.ShowVolumeOsd = _showVolumeOsd.Checked;
        _config.VolumeOsdSeconds = (double)_osdSeconds.Value;
        _config.VolumeTarget = _volumeTarget.SelectedIndex switch
        {
            0 => VolumeTargetMode.Player,
            1 => VolumeTargetMode.System,
            _ => VolumeTargetMode.Both
        };

        _config.Active = _active.Checked;
        _config.RunAtStartup = _startup.Checked;
        _config.ShowNotifications = _notify.Checked;
        _config.VerboseLog = _verbose.Checked;
        _config.CheckForUpdates = _checkUpdates.Checked;
        _config.OnlyInTargetApps = _onlyTargets.Checked;

        _config.TargetProcesses = _processes.Lines
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Ses kisayollari her uygulamada calisacaksa ve kisayol degistiricisiz duz bir tussa
    /// (ör. Yukari Ok), o tus artik hicbir uygulamaya ulasmaz. Kullaniciyi uyar.
    /// </summary>
    private bool ConfirmGlobalVolumeKeys()
    {
        if (!_config.VolumeKeysEverywhere && _config.OnlyInTargetApps) return true;

        var plain = new List<string>();
        void Check(KeyBinding b)
        {
            if (b.IsAssigned && !b.Ctrl && !b.Shift && !b.Alt) plain.Add(b.Describe());
        }
        Check(_config.VolumeUpKey);
        Check(_config.VolumeDownKey);
        Check(_config.MuteKey);

        if (plain.Count == 0) return true;

        var answer = MessageBox.Show(this,
            "Ses kısayolları her uygulamada çalışacak, ama şu tuşlar değiştiricisiz:\r\n\r\n"
            + "    " + string.Join(", ", plain) + "\r\n\r\n"
            + "Bu haliyle o tuşlar hiçbir uygulamaya ulaşmaz — örneğin listelerde ok "
            + "tuşlarıyla gezemezsiniz.\r\n\r\n"
            + "Ctrl veya Alt eklenmiş bir kısayol seçmeniz önerilir.\r\n\r\n"
            + "Yine de bu şekilde kaydedilsin mi?",
            "Video Kontrolcü", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        return answer == DialogResult.Yes;
    }

    private void ShowDiagnostics()
    {
        string info = _service.Media.DescribeCurrentSession();
        using var dialog = new Form
        {
            Text = "Medya oturumu bilgisi",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(560, 380),
            MinimizeBox = false,
            MaximizeBox = false,
            FormBorderStyle = FormBorderStyle.SizableToolWindow,
            Font = new Font("Consolas", 9f)
        };
        var text = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Text = info + "\r\n\r\nGünlük dosyası: " + Log.LogPath
        };
        dialog.Controls.Add(text);
        dialog.ShowDialog(this);
    }

    private async void OnCheckNowClick(object? sender, EventArgs e)
    {
        _checkNow.Enabled = false;
        try
        {
            var result = await UpdateChecker.CheckAsync();
            ShowUpdateDialog(result);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Güncelleme denetlenemedi:\r\n" + ex.Message,
                "Video Kontrolcü", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _checkNow.Enabled = true;
        }
    }

    private void ShowUpdateDialog(UpdateCheckResult result)
    {
        if (!result.Succeeded)
        {
            MessageBox.Show(this,
                "GitHub'a ulaşılamadı:\r\n" + (result.Error ?? "Bilinmeyen hata."),
                "Video Kontrolcü", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (result.UpdateAvailable)
        {
            var answer = MessageBox.Show(this,
                $"Yeni sürüm var: {result.Latest}\r\n"
                + $"Kurulu sürüm: {result.Current}\r\n\r\n"
                + "Şimdi indirilip kurulsun mu? Tarayıcı açılmaz.",
                "Video Kontrolcü", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer == DialogResult.Yes)
            {
                if (UpdateDownloadForm.Run(this, result))
                {
                    RestartForUpdate = true;
                    DialogResult = DialogResult.Abort;
                    Close();
                }
            }
            return;
        }

        MessageBox.Show(this,
            $"Kurulu sürüm güncel ({result.Current})."
            + (result.Latest is null
                ? ""
                : $"\r\nGitHub'daki son sürüm: {result.Latest}"),
            "Video Kontrolcü", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
