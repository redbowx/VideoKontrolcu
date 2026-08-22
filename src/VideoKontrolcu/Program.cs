using VideoKontrolcu.Core;
using VideoKontrolcu.UI;

namespace VideoKontrolcu;

internal static class Program
{
    private static Mutex? _instanceMutex;

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // Kaldirma modu: Ayarlar > Uygulamalar listesindeki "Kaldir" buradan gecer.
        if (args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)
                       || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            Uninstaller.Run();
            return;
        }

        // Tek ornek: ikinci kez calistirilirsa sessizce cik.
        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstance.MutexName, out bool isNew);
        if (!isNew)
        {
            // Sessizce kapanmak yerine calisan ornegin Ayarlar penceresini ac.
            Log.Write("Zaten calisan bir ornek var; ona yonlendiriliyor.");
            SingleInstance.RequestExistingInstanceToShowOptions();
            _instanceMutex.Dispose();
            return;
        }

        Application.ThreadException += (_, e) =>
            Log.Write("Yakalanmamis UI hatasi: " + e.Exception);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Write("Yakalanmamis hata: " + e.ExceptionObject);

        bool showOptions = args.Any(a => a.Equals("--options", StringComparison.OrdinalIgnoreCase)
                                      || a.Equals("/options", StringComparison.OrdinalIgnoreCase));

        try
        {
            // Pencere acilmaz; uygulama dogrudan bildirim alaninda baslar.
            Application.Run(new TrayApplicationContext(showOptions));
        }
        finally
        {
            _instanceMutex.Dispose();
        }
    }
}
