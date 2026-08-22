using System.Reflection;

namespace VideoKontrolcu.UI;

public static class TrayIcon
{
    private const string ResourceName = "VideoKontrolcu.app.ico";

    public static Icon LoadAppIcon()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream is not null)
        {
            using (stream)
                return new Icon(stream);
        }

        // Kaynak bulunamazsa calistirilabilir dosyanin ikonuna dus.
        var path = Environment.ProcessPath;
        if (path is not null)
        {
            var extracted = Icon.ExtractAssociatedIcon(path);
            if (extracted is not null) return extracted;
        }
        return SystemIcons.Application;
    }

    public static Icon LoadTrayIcon()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream is not null)
        {
            using (stream)
                return new Icon(stream, SystemInformation.SmallIconSize);
        }
        return LoadAppIcon();
    }
}
