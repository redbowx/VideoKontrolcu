namespace VideoKontrolcuSetup;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // /update : uygulama ici guncelleme (kisayollari koru, arayuz yok).
        if (args.Any(a => a.Equals("/update", StringComparison.OrdinalIgnoreCase)
                       || a.Equals("--update", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                Installer.InstallUpdate(progress: new Progress<string>(_ => { }));
                Installer.LaunchApp();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Güncelleme başarısız: " + ex.Message,
                    Installer.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return;
        }

        // /silent : arayuz gostermeden varsayilan seceneklerle kur.
        if (args.Any(a => a.Equals("/silent", StringComparison.OrdinalIgnoreCase)
                       || a.Equals("--silent", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                Installer.Install(startWithWindows: true, desktopShortcut: false,
                    progress: new Progress<string>(_ => { }));
                Installer.LaunchApp();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Kurulum başarısız: " + ex.Message,
                    Installer.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return;
        }

        Application.Run(new SetupForm());
    }
}
