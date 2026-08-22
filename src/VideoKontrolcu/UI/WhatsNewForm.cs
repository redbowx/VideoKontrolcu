namespace VideoKontrolcu.UI;

public sealed class WhatsNewForm : Form
{
    public WhatsNewForm()
    {
        Text = Core.WhatsNew.Title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        ClientSize = new Size(480, 340);
        Font = new Font("Segoe UI", 9f);
        try { Icon = TrayIcon.LoadAppIcon(); } catch { }

        var text = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            BackColor = SystemColors.Window,
            Text = Core.WhatsNew.Body,
            ScrollBars = ScrollBars.Vertical
        };

        var bar = new Panel { Dock = DockStyle.Bottom, Height = 48 };
        var ok = new Button
        {
            Text = "Tamam",
            DialogResult = DialogResult.OK,
            Width = 110,
            Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        bar.Resize += (_, _) => ok.Location = new Point(bar.ClientSize.Width - 14 - ok.Width, 10);
        bar.Controls.Add(ok);

        var pad = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 8) };
        pad.Controls.Add(text);

        Controls.Add(bar);
        Controls.Add(pad);
        AcceptButton = ok;
    }
}
