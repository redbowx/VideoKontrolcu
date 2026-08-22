using VideoKontrolcu.Core;

namespace VideoKontrolcu.UI;

/// <summary>Tarayici acmadan kurulum dosyasini indirir; ilerleme cubugu gosterir.</summary>
public sealed class UpdateDownloadForm : Form
{
    private readonly UpdateCheckResult _result;
    private readonly Label _status = new();
    private readonly Label _percent = new();
    private readonly ProgressBar _bar = new();
    private readonly Button _cancel = new();
    private readonly CancellationTokenSource _cts = new();
    private bool _startedSetup;

    public bool SetupStarted => _startedSetup;

    public UpdateDownloadForm(UpdateCheckResult result)
    {
        _result = result;

        Text = "Video Kontrolcü — Güncelleme";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(440, 228);
        BackColor = Color.White;

        try { Icon = TrayIcon.LoadAppIcon(); } catch { }

        BuildLayout();
        Shown += async (_, _) => await RunDownloadAsync();
        FormClosing += OnFormClosing;
    }

    /// <returns>Kurulum baslatildiysa true; cagiran uygulama cikmalidir.</returns>
    public static bool Run(IWin32Window? owner, UpdateCheckResult result)
    {
        using var form = new UpdateDownloadForm(result);
        if (owner is null) form.ShowDialog();
        else form.ShowDialog(owner);
        return form.SetupStarted;
    }

    private void BuildLayout()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 72,
            BackColor = Color.FromArgb(24, 84, 214)
        };
        var title = new Label
        {
            Text = "Yeni sürüm indiriliyor",
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 13f),
            AutoSize = true,
            Location = new Point(20, 14),
            BackColor = Color.Transparent
        };
        var subtitle = new Label
        {
            Text = $"Video Kontrolcü {_result.Latest}   •   kurulu {_result.Current}",
            ForeColor = Color.FromArgb(210, 226, 255),
            AutoSize = true,
            Location = new Point(22, 42),
            BackColor = Color.Transparent
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);

        _status.Text = "Bağlanılıyor…";
        _status.AutoSize = false;
        _status.SetBounds(22, 88, 270, 22);
        _status.ForeColor = Color.FromArgb(50, 50, 50);

        _percent.Text = "";
        _percent.AutoSize = false;
        _percent.TextAlign = ContentAlignment.MiddleRight;
        _percent.SetBounds(300, 88, 118, 22);
        _percent.ForeColor = Color.FromArgb(24, 84, 214);
        _percent.Font = new Font("Segoe UI Semibold", 9.5f);

        _bar.SetBounds(22, 118, 396, 22);
        _bar.Minimum = 0;
        _bar.Maximum = 100;
        _bar.Style = ProgressBarStyle.Marquee;
        _bar.MarqueeAnimationSpeed = 25;

        _cancel.Text = "İptal";
        _cancel.SetBounds(328, 168, 90, 32);
        _cancel.Click += (_, _) =>
        {
            _cts.Cancel();
            Close();
        };

        Controls.Add(_cancel);
        Controls.Add(_bar);
        Controls.Add(_percent);
        Controls.Add(_status);
        Controls.Add(header);
    }

    private async Task RunDownloadAsync()
    {
        if (string.IsNullOrEmpty(_result.SetupUrl))
        {
            Fail("Kurulum dosyası bulunamadı.");
            return;
        }

        var progress = new Progress<(long received, long? total)>(p =>
        {
            if (p.total is > 0)
            {
                int pct = (int)Math.Clamp(p.received * 100 / p.total.Value, 0, 100);
                if (_bar.Style != ProgressBarStyle.Continuous)
                {
                    _bar.Style = ProgressBarStyle.Continuous;
                    _bar.MarqueeAnimationSpeed = 0;
                }
                _bar.Value = pct;
                _percent.Text = pct + "%";
                _status.Text = "İndiriliyor…  " + FormatSize(p.received) + " / " + FormatSize(p.total.Value);
            }
            else
            {
                _status.Text = "İndiriliyor…  " + FormatSize(p.received);
            }
        });

        try
        {
            await UpdateInstaller.DownloadAsync(_result.SetupUrl, progress, _cts.Token);
            if (_cts.IsCancellationRequested) return;

            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Value = 100;
            _percent.Text = "100%";
            _status.Text = "Kurulum başlatılıyor…";
            _cancel.Enabled = false;
            await Task.Delay(400, CancellationToken.None);

            if (!UpdateInstaller.LaunchSilentUpdate())
            {
                Fail("Kurulum başlatılamadı.");
                return;
            }

            _startedSetup = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            // iptal
        }
        catch (Exception ex)
        {
            Log.Write("Guncelleme indirme hatasi: " + ex.Message);
            Fail("İndirme başarısız: " + ex.Message);
        }
    }

    private void Fail(string message)
    {
        _bar.Style = ProgressBarStyle.Continuous;
        _bar.Value = 0;
        _percent.Text = "";
        _status.ForeColor = Color.FromArgb(180, 40, 40);
        _status.Text = message;
        _cancel.Text = "Kapat";
        _cancel.Enabled = true;
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_cts.IsCancellationRequested)
            _cts.Cancel();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Dispose();
        base.Dispose(disposing);
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return kb.ToString("0") + " KB";
        return (kb / 1024.0).ToString("0.0") + " MB";
    }
}
