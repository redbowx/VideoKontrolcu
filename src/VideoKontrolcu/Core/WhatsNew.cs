namespace VideoKontrolcu.Core;

public static class WhatsNew
{
    public static string Title => "Video Kontrolcü " + UpdateChecker.CurrentVersionString;

    public static string Body =>
        "Bu sürümde:\r\n\r\n"
        + "• Spotify açıkken sarma artık filmi (veya videoyu) hedefler; tepside hangi oturumun "
        + "kontrol edildiği görünür.\r\n"
        + "• Tam ekran oyunlarda (ve Steam/Epic/Xbox/Riot klasöründeki oyunlarda) kısayollar "
        + "durur — ses tuşları dahil.\r\n"
        + "• Tam ekran tarayıcıda (YouTube vb.) Windows medya oturumu varsa kendi sarma "
        + "süreniz ve ses kısayollarınız çalışır. Pencereli sitede yazı yazmayı bozmamak "
        + "için tuşlar yutulmaz.\r\n"
        + "• Yazı kutusundayken (arama, yorum) Space ve oklar yutulmaz; yazıya gider.\r\n"
        + "• Güncellemeden sonra yenilikler kendiliğinden açılmaz; bildirimden bakabilirsiniz.\r\n";
}
