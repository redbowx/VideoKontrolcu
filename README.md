# Video Kontrolcü

Film izlerken süre çubuğu ekrana üşüşmesin diye yapılmış küçük bir Windows programı.

Ok tuşlarıyla ileri-geri sarar, sesi ayarlar, boşlukla duraklatır — **oynatıcının altındaki kontrol katmanı belirmez.** Tuş oynatıcıya hiç gitmez; iş Windows’un medya oturumu ve ses katmanı üzerinden yürür.

[![Windows](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?logo=windows&logoColor=white)](https://github.com/redbowx/VideoKontrolcu/releases/latest)
[![Sürüm](https://img.shields.io/github/v/release/redbowx/VideoKontrolcu)](https://github.com/redbowx/VideoKontrolcu/releases/latest)
[![İndirme](https://img.shields.io/github/downloads/redbowx/VideoKontrolcu/total)](https://github.com/redbowx/VideoKontrolcu/releases/latest)

**[Son sürümü indir](https://github.com/redbowx/VideoKontrolcu/releases/latest)** · yönetici istemez · .NET kurulu olması gerekmez

![Kurulum](docs/screenshots/kurulum.png)

![Ayarlar](docs/screenshots/ayarlar.png)

## Neden başka bir kısayol programı değil

Klasik çözüm tuşu oynatıcıya basmaktır. Oynatıcı da “birisi dokundu” diye oynatma çubuğunu açar. Video Kontrolcü tam tersini yapar:

1. Tuşu sistem genelinde yakalar ve **yutar** — Filmler ve TV, Media Player, Fotoğraflar hiçbir şey görmez.
2. Sarma, Bluetooth kumanda ile aynı yoldan gider: Windows medya oturumu.
3. Ses Core Audio ile yazılır. Sistem sesi değişince Windows’un hoparlör göstergesi çıkabilir; oynatma çubuğu çıkmaz.
4. Duraklatma “duraklat” komutu **değildir**. Oynatma hızı 0 yapılır; oynatıcı kendini hâlâ oynatıyor sandığı için çubuğu açmaz.

Program pencere açmadan bildirim alanına yerleşir. Sağ tık: Ayarlar, Etkin, Güncelleme denetle, Kapat.

## Varsayılan tuşlar

| İşlem | Tuş | Miktar |
|---|---|---|
| Geri sar | Sol ok | 5 sn |
| İleri sar | Sağ ok | 10 sn |
| Ses aç | Yukarı ok | %5 |
| Ses kıs | Aşağı ok | %5 |
| Duraklat / devam | Boşluk | — |

Hepsi Ayarlar’dan değişir. Kutuya tıklayıp tuşa basın; kaldırmak için `Delete`.

Sarma ve duraklatma **yalnızca listedeki oynatıcılarda** yutulur. Notepad’de boşluk yine boşluktur. Ses kısayollarını her uygulamada kullanacaksanız `Ctrl` veya `Alt` ekleyin — düz ok tuşu her yerde yutulursa listelerde gezemezsiniz; program kaydederken uyarır.

Varsayılan liste: Filmler ve TV, Windows 11 Media Player, eski Windows Media Player, Fotoğraflar. VLC veya tarayıcı eklemek için süreç adını (`vlc.exe`, `chrome.exe`) yazmanız yeter.

## Kurulum

[Releases](https://github.com/redbowx/VideoKontrolcu/releases/latest) altındaki `VideoKontrolcu-Kurulum-…exe` dosyasını çalıştırın. `%LOCALAPPDATA%\Programs\VideoKontrolcu` klasörüne kurulur.

Kurmadan denemek için taşınabilir exe’yi açın.

> Çalışınca pencere göremezsiniz — tepsiye iner. Kurulumda **ayarlar penceresini aç** işaretliyse ayarlar hemen gelir.

Kaldırma: Ayarlar → **Programı kaldır…**, kurulum klasöründeki **Kaldır.exe**, veya Windows Uygulamalar listesi.

## “Virüs” uyarısı

Program virüs değildir. Windows SmartScreen veya antivirüs (özellikle Avira / WithSecure tarzı `TR/ATRAPS.Gen`) uyarı verebilir.

Neden: dosya **kod imzalı değil** (ücretli sertifika), kurulum kendi klasörüne exe yazar, film izlerken tuşu sistem genelinde yakalar. Ücretsiz tarayıcılar bunu sık sık “jenerik trojan” diye işaretler. VirusTotal’da 2/60 civarı kırmızı, onlarca motor temiz — bu tablo sahte pozitiftir, bulaşma değildir.

Ne yapın:

- Yalnızca bu deposunun [Releases](https://github.com/redbowx/VideoKontrolcu/releases/latest) sayfasından indirin; başka site / rastgele Telegram dosyası kullanmayın.
- SmartScreen çıkarsa **Ek bilgi → Yine de çalıştır**. Kaynak GitHub’sa bu beklenen adımdır.
- Antivirüs karantinaya alırsa istisna ekleyin: kurulum exe’si ve `%LOCALAPPDATA%\Programs\VideoKontrolcu`.
- Şüphede Release notundaki SHA-256 ile indirdiğiniz dosyayı karşılaştırın; VirusTotal linki orada olur.

Kaynak kod bu repoda açıktır; isterseniz `build.ps1` ile kendiniz derlersiniz.

## Güncelleme

Ayarlarda GitHub denetimi açıksa program günde bir kez bakar. Yeni sürüm varsa onayınızla **tarayıcı açılmaz**: indirme çubuğu çıkar, bitince sessizce üzerine yazar.

Yayında kurulum ve taşınabilir dosya VirusTotal’a gönderilir; tespit sayısı ve rapor linki Release notuna yazılır.

## Gizlilik

Klavye kancası vardır ama bu bir keylogger değildir. Ayrıntılı günlük açıkken bile **hedef listesinde olmayan** uygulamalarda tuş kodu yazılmaz — orada metin yazıyor olabilirsiniz. Yalnızca ön plandaki uygulama değişince bir satır düşer.

## Sorun çıkarsa

Ayarlardaki **Medya oturumunu incele / test et** o an hangi oynatıcının oturum açtığını gösterir.

- Sarma “desteklenmiyor” → yöntemi **Uyumluluk** yapın (çubuk belirebilir).
- Hiç oturum yok → video gerçekten oynuyor mu? Bazı oynatıcılar ancak oynatınca oturum açar.
- Tuşlar ölü → ön plandaki süreç listede mi? **Ayrıntılı günlük** açıp `%APPDATA%\VideoKontrolcu\log.txt` dosyasına bakın.

## Kaynaktan derleme

.NET 10 SDK yeter.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Çıktı `dist\` altındadır. Kurulum ~94 MB çıkar çünkü hem uygulama hem kurulum programı .NET’i kendi içinde taşır; hedefte runtime aranmaz.

GitHub’a yüklemek için `publish.cmd` dosyasına çift tıklayın. Eski Release silinir, yenisi yüklenir. VirusTotal için ücretsiz API anahtarını [buradan](https://www.virustotal.com/gui/my-apikey) alıp proje klasörüne `virustotal.key` diye tek satır kaydedin (GitHub’a gitmez).
