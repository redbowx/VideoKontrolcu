using System.Diagnostics;
using System.Net.Http.Headers;

namespace VideoKontrolcu.Core;

/// <summary>
/// Kurulum exe'sini GitHub'dan tarayici acmadan indirir ve sessiz guncellemeyi baslatir.
/// </summary>
public static class UpdateInstaller
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("VideoKontrolcu", UpdateChecker.CurrentVersionString));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/octet-stream"));
        return client;
    }

    public static string TempSetupPath { get; } = Path.Combine(
        Path.GetTempPath(), "VideoKontrolcu-Kurulum-update.exe");

    public static async Task DownloadAsync(
        string url,
        IProgress<(long received, long? total)> progress,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        long? total = response.Content.Headers.ContentLength;
        await using var src = await response.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        await using var dst = new FileStream(
            TempSetupPath, FileMode.Create, FileAccess.Write, FileShare.None, 82_000, useAsync: true);

        var buffer = new byte[82_000];
        long received = 0;
        int read;
        while ((read = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                   .ConfigureAwait(false)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            received += read;
            progress.Report((received, total));
        }
    }

    /// <summary>
    /// Indirilen kurulumu /update ile baslatir. Cagiran surec hemen cikmalidir ki
    /// dosyalar kilitli kalmasin; kurulum calisan ornegi kapatip yenisini acar.
    /// </summary>
    public static bool LaunchSilentUpdate()
    {
        if (!File.Exists(TempSetupPath)) return false;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = TempSetupPath,
                Arguments = "/update",
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("Guncelleme kurulumu baslatilamadi: " + ex.Message);
            return false;
        }
    }
}
