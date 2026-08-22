using System.Reflection;

namespace VideoKontrolcuSetup;

public sealed class SetupForm : Form
{
    private readonly CheckBox _startup = new()
    {
        Text = "Windows ile birlikte başlat", Checked = true, AutoSize = true
    };
    private readonly CheckBox _desktop = new()
    {
        Text = "Masaüstüne kısayol ekle", Checked = true, AutoSize = true
    };
    private readonly CheckBox _launch = new()
    {
        Text = "Kurulum bitince programı çalıştır", Checked = true, AutoSize = true
    };
    private readonly CheckBox _openSettings = new()
    {
        Text = "Kurulum bitince ayarlar penceresini aç", Checked = true, AutoSize = true
    };

    private readonly Label _status = new()
    {
        Text = "", AutoSize = false, Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText
    };

    private readonly Button _install = new() { Text = "Kur", Width = 120, Height = 32 };
    private readonly Button _close = new() { Text = "Kapat", Width = 120, Height = 32 };

    private bool _finished;

    public SetupForm()
    {
        Text = Installer.ProductName + " — Kurulum";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(500, 412);
        BackColor = Color.White;

        try { Icon = LoadIcon(); } catch { }

        BuildLayout();

        if (Installer.IsInstalled)
        {
            _install.Text = "Güncelle";
            _status.Text = "Mevcut kurulum bulundu, üzerine yazılacak.";
        }
    }

    private static Icon LoadIcon()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Setup.app.ico");
        if (stream is null) return SystemIcons.Application;
        using (stream) return new Icon(stream);
    }

    private void BuildLayout()
    {
        Controls.Add(BuildBody());
        Controls.Add(BuildFooter());
        Controls.Add(BuildHeader());
    }

    private Control BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Color.FromArgb(24, 84, 214) };

        var icon = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(52, 52),
            Location = new Point(22, 20),
            BackColor = Color.Transparent
        };
        try { icon.Image = LoadIcon().ToBitmap(); } catch { }

        var title = new Label
        {
            Text = Installer.ProductName,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 15f),
            AutoSize = true,
            Location = new Point(88, 24),
            BackColor = Color.Transparent
        };

        var subtitle = new Label
        {
            Text = "Sürüm " + Installer.Version + "  •  Windows video oynatıcı kısayolları",
            ForeColor = Color.FromArgb(210, 226, 255),
            AutoSize = true,
            Location = new Point(90, 54),
            BackColor = Color.Transparent
        };

        header.Controls.Add(icon);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        return header;
    }

    private Control BuildBody()
    {
        // Baslik zaten Dock.Top ile yerini aldigi icin ust dolgu kucuk kalmali.
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 10) };

        var description = new Label
        {
            Text = "Ok tuşlarıyla videoyu ileri/geri sarmanızı ve sesi ayarlamanızı sağlar; "
                 + "bunu yaparken oynatma çubuğu ekranda belirmez.",
            AutoSize = false,
            Height = 42,
            Dock = DockStyle.Top,
            ForeColor = Color.FromArgb(60, 60, 60)
        };

        var location = new Label
        {
            Text = "Kurulum klasörü:  " + Installer.InstallDirectory,
            AutoSize = false,
            Height = 38,
            Dock = DockStyle.Top,
            ForeColor = SystemColors.GrayText
        };

        var options = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            Dock = DockStyle.Top,
            Height = 112,
            WrapContents = false
        };
        _startup.Margin = _desktop.Margin = _launch.Margin = _openSettings.Margin = new Padding(0, 0, 0, 8);
        _openSettings.CheckedChanged += (_, _) =>
        {
            if (_openSettings.Checked) _launch.Checked = true;
        };
        _launch.CheckedChanged += (_, _) =>
        {
            if (!_launch.Checked) _openSettings.Checked = false;
        };
        options.Controls.Add(_startup);
        options.Controls.Add(_desktop);
        options.Controls.Add(_launch);
        options.Controls.Add(_openSettings);

        var statusHost = new Panel { Dock = DockStyle.Top, Height = 30 };
        statusHost.Controls.Add(_status);

        // Dock.Top sirasi: son eklenen en ustte yer alir.
        body.Controls.Add(statusHost);
        body.Controls.Add(options);
        body.Controls.Add(location);
        body.Controls.Add(description);
        return body;
    }

    private Control BuildFooter()
    {
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.FromArgb(246, 247, 249),
            Padding = new Padding(24, 13, 24, 13)
        };

        _install.Margin = new Padding(8, 0, 0, 0);
        _close.Margin = new Padding(0);

        _install.Click += OnInstallClick;
        _close.Click += (_, _) => Close();

        footer.Controls.Add(_close);
        footer.Controls.Add(_install);
        AcceptButton = _install;
        return footer;
    }

    private async void OnInstallClick(object? sender, EventArgs e)
    {
        if (_finished)
        {
            Close();
            return;
        }

        _install.Enabled = false;
        _close.Enabled = false;
        _startup.Enabled = _desktop.Enabled = _launch.Enabled = _openSettings.Enabled = false;
        _status.ForeColor = SystemColors.GrayText;

        bool startup = _startup.Checked;
        bool desktop = _desktop.Checked;
        var progress = new Progress<string>(text => _status.Text = text);

        try
        {
            await Task.Run(() => Installer.Install(startup, desktop, progress));

            _finished = true;
            _status.ForeColor = Color.FromArgb(20, 120, 60);
            _status.Text = "Kurulum tamamlandı.";
            _install.Text = "Bitir";
            _install.Enabled = true;
            _close.Enabled = false;

            if (_openSettings.Checked)
                Installer.LaunchApp(showOptions: true);
            else if (_launch.Checked)
                Installer.LaunchApp();
        }
        catch (Exception ex)
        {
            _status.ForeColor = Color.FromArgb(180, 40, 40);
            _status.Text = "Kurulum başarısız.";
            MessageBox.Show(this,
                "Kurulum sırasında bir hata oluştu:\r\n\r\n" + ex.Message,
                Installer.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);

            _install.Enabled = true;
            _close.Enabled = true;
            _startup.Enabled = _desktop.Enabled = _launch.Enabled = _openSettings.Enabled = true;
        }
    }
}
