using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace VideoKontrolcu.Core;

/// <summary>
/// Yerlesik gostergeyi tasimadan kayarak gizler: ekran goruntusu alip
/// odak almayan bir kopya uzerinde kaydirir, asil HWND yerinde cloak edilir.
/// </summary>
internal static class VolumeOsdGhost
{
    private const int SlideMs = 280;
    private const int WsExTopmost = 0x00000008;
    private const int WsExToolwindow = 0x00000080;
    private const int WsExNoactivate = 0x08000000;
    private static readonly IntPtr HwndTopmost = new(-1);

    private static Control? _ui;
    private static GhostForm? _live;

    public static void BindUi(Control marshaler) => _ui = marshaler;

    public static void Cancel()
    {
        RunUi(() =>
        {
            var g = _live;
            _live = null;
            if (g is { IsDisposed: false })
            {
                try { g.Close(); g.Dispose(); } catch { }
            }
        });
    }

    public static void Play(IntPtr hwnd, int generation, Func<int> currentGeneration, Action afterShown)
    {
        if (!Native.GetWindowRect(hwnd, out var rc))
        {
            afterShown();
            return;
        }
        int w = rc.Right - rc.Left;
        int h = rc.Bottom - rc.Top;
        if (w < 8 || h < 8)
        {
            afterShown();
            return;
        }

        Bitmap? bmp = Capture(rc.Left, rc.Top, w, h);

        RunUi(() =>
        {
            if (generation != currentGeneration())
            {
                bmp?.Dispose();
                return;
            }

            CancelOnUi();
            if (bmp is not null)
            {
                var ghost = new GhostForm(bmp, rc.Left, rc.Top, w, h);
                _live = ghost;
                ghost.Play(() =>
                {
                    if (ReferenceEquals(_live, ghost))
                        _live = null;
                });
            }
            afterShown();
        });
    }

    private static void CancelOnUi()
    {
        var g = _live;
        _live = null;
        if (g is { IsDisposed: false })
        {
            try { g.Close(); g.Dispose(); } catch { }
        }
    }

    private static void RunUi(Action action)
    {
        var ui = _ui;
        if (ui is { IsHandleCreated: true, IsDisposed: false })
        {
            try
            {
                if (ui.InvokeRequired) { ui.BeginInvoke(action); return; }
            }
            catch { }
        }
        action();
    }

    private static Bitmap? Capture(int x, int y, int w, int h)
    {
        try
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(x, y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private sealed class GhostForm : Form
    {
        private readonly Bitmap _bmp;
        private readonly int _x, _startY, _endY, _w, _h;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private long _started;
        private Action? _onClosed;

        public GhostForm(Bitmap bmp, int x, int y, int w, int h)
        {
            _bmp = bmp;
            _x = x;
            _startY = y;
            _w = w;
            _h = h;
            _endY = y + h + 20;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Size = new Size(w, h);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer, true);

            using var path = Pill(w, h);
            Region = new Region(path);
            _timer.Tick += OnTick;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WsExTopmost | WsExToolwindow | WsExNoactivate;
                return cp;
            }
        }

        public void Play(Action onClosed)
        {
            _onClosed = onClosed;
            Native.SetWindowPos(
                Handle, HwndTopmost, _x, _startY, _w, _h,
                Native.SwpNoactivate | Native.SwpNoownerzorder | Native.SwpShowwindow);
            Show();
            _started = Environment.TickCount64;
            _timer.Start();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            double t = (Environment.TickCount64 - _started) / (double)SlideMs;
            if (t >= 1)
            {
                Finish();
                return;
            }

            t = Math.Clamp(t, 0, 1);
            double eased = t * t * t;
            int y = _startY + (int)Math.Round((_endY - _startY) * eased);
            Opacity = Math.Max(0, 1.0 - eased);
            Native.SetWindowPos(
                Handle, HwndTopmost, _x, y, _w, _h,
                Native.SwpNoactivate | Native.SwpNosize | Native.SwpNoownerzorder);
        }

        private void Finish()
        {
            _timer.Stop();
            try { Close(); } catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(_bmp, 0, 0, _w, _h);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            _bmp.Dispose();
            try { _onClosed?.Invoke(); } catch { }
            base.OnFormClosed(e);
        }

        private static GraphicsPath Pill(int w, int h)
        {
            var path = new GraphicsPath();
            path.AddArc(0, 0, h, h, 90, 180);
            path.AddArc(w - h, 0, h, h, 270, 180);
            path.CloseFigure();
            return path;
        }
    }

    private static class Native
    {
        public const uint SwpNosize = 0x0001;
        public const uint SwpNoactivate = 0x0010;
        public const uint SwpShowwindow = 0x0040;
        public const uint SwpNoownerzorder = 0x0200;

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }
    }
}
