# Video Kontrolcü

Windows 10 ve 11'in yerleşik video oynatıcılarında ok tuşlarıyla ileri/geri sarma ve ses
kontrolü sağlayan arka plan programı. **En önemli özelliği: bunu yaparken alttaki oynatma
süresi çubuğu ekranda belirmez.**

Program açıldığında pencere göstermez; doğrudan bildirim alanına (sistem tepsisi) yerleşir.
Simgeye sağ tıklayınca **Ayarlar**, **Etkin** ve **Kapat** seçenekleri çıkar.

## Nasıl çalışıyor?

Oynatma çubuğunun belirmesinin sebebi basit: oynatıcı bir tuş vuruşu aldığında "kullanıcı
etkileşimi var" diye kendi kontrol katmanını açıyor. Bu yüzden program tuşu oynatıcıya
**hiç ulaştırmıyor**:

1. Düşük seviyeli klavye kancası (`WH_KEYBOARD_LL`) ile tuş sistem genelinde yakalanır.
2. Ön plandaki uygulama hedef bir oynatıcıysa tuş **yutulur** — oynatıcı hiçbir şey görmez.
3. Sarma işlemi Windows'un medya oturumu arayüzü (`GlobalSystemMediaTransportControls`)
   üzerinden yapılır. Bu, bir Bluetooth kumandasından gelen komutla aynı yoldur; oynatıcının
   arayüzünü tetiklemez.
4. Ses, Core Audio ile doğrudan oynatıcı uygulamanın ses oturumuna veya sistem
   ana seviyesine yazılır. Sistem sesi değişince Windows'un hoparlör göstergesi
   açılır; tuş oynatıcıya gitmediği için oynatma çubuğu belirmez. Gösterge
   Ayarlar'dan kapatılabilir; ekranda kalma süresi de oradan kısaltılabilir
   (Windows kendi zamanlayıcısı daha önce kapatırsa uzatılamaz). Yalnızca
   oynatıcı sesi değişiyorsa gösterge çıkmaz.
5. Duraklatma için oynatıcıya "duraklat" komutu **gönderilmez**; oynatma hızı 0 yapılır.
   Ayrıntısı aşağıda.

UWP oynatıcılar (`Filmler ve TV`) `ApplicationFrameHost.exe` içinde barındığından, gerçek
süreç alt penceredeki `Windows.UI.Core.CoreWindow` üzerinden çözülür.

### Duraklatırken çubuk neden belirmiyor?

Duraklatma bu kuralın dışında kalıyordu. Oynatıcılar **duraklatıldıklarında** kontrol
katmanını kendileri açar ve oynatma sürdürülene kadar da kapatmazlar — komutun nereden
geldiği (fare, klavye, Bluetooth kumanda, medya tuşu) hiç fark etmez. Yani tuşu yutmak
tek başına yetmiyordu.

Çözüm, oynatıcıyı "duraklatıldı" durumuna hiç sokmamak: medya oturumu üzerinden
**oynatma hızı 0** yapılır (`TryChangePlaybackRateAsync(0)`). Görüntü ve ses durur, ama
oynatıcı kendini hâlâ "oynatıyor" saydığı için kontrol katmanını açmaz; açıksa da
her zamanki gibi birkaç saniye sonra kendiliğinden gizler. Aynı tuşa tekrar basılınca
hız eski değerine döndürülür.

Oynatıcı hız değiştirmeyi desteklemiyorsa (ör. tarayıcı oturumları) program normal
duraklatma komutuna düşer; o durumda çubuk belirebilir. Ayarlardan **Duraklatma yöntemi**
ile davranış seçilebilir.

## Varsayılan kısayollar

| İşlem | Tuş | Varsayılan miktar |
|---|---|---|
| Geri sarma | Sol Ok | 5 saniye |
| İleri sarma | Sağ Ok | 10 saniye |
| Sesi arttır | Yukarı Ok | %5 |
| Sesi azalt | Aşağı Ok | %5 |
| Duraklat / Devam | Boşluk | — |
| Sessize al | (atanmadı) | — |

Hepsi Ayarlar penceresinden değiştirilebilir. İleri ve geri sarma süreleri **ayrı ayrı**
ayarlanır. Kısayol kutusuna tıklayın, istediğiniz tuşa basın — atama yapılır yapılmaz kutu
klavyeyi dinlemeyi bırakır. Atamayı kaldırmak için `Delete`, vazgeçmek için `Esc`.

**Ses hedefi** üç seçenekli: yalnızca oynatıcı uygulamanın sesi, sistemin ana ses seviyesi,
ya da her ikisi birden. Sistem sesi değişince Windows'un hoparlör göstergesi görünür;
bunu Ayarlar'daki **Windows ses göstergesini göster** kutusundan kapatabilir, kalma
süresini **Gösterge süresi** ile kısaltabilirsiniz.

**Ses kısayolları her uygulamada çalışsın** seçeneği açıldığında ses tuşları oynatıcı ön
planda olmasa da çalışır; bu durumda ses her zaman sistemin ana seviyesine uygulanır.
Bunu kullanacaksanız ses kısayolunu **değiştiricili** seçin (ör. `Ctrl + Yukarı Ok`) —
aksi halde düz ok tuşları hiçbir uygulamaya ulaşmaz ve listelerde/metinde gezemezsiniz.
Program kaydederken bu durumu zaten uyarır.

Duraklatma (boşluk) ve sarma tuşları, “yalnızca listedeki uygulamalar” kutusu kapalı
olsa bile **yalnızca listedeki oynatıcılarda** yutulur; başka yerde yazı yazabilirsiniz.
Kutu kapalıysa (veya **Ses kısayolları her uygulamada çalışsın** açıksa) ses tuşları
oynatıcı dışında da çalışır. Varsayılan liste:

```
Video.UI.exe               Filmler ve TV
Microsoft.Media.Player.exe Media Player (Windows 11)
wmplayer.exe               Windows Media Player Legacy
Microsoft.Photos.exe       Fotoğraflar
```

Başka bir oynatıcı (VLC, MPC-HC vb.) eklemek için süreç adını listeye yazmanız yeterli.

## Kurulum

`dist\VideoKontrolcu-Kurulum-1.0.16.exe` dosyasını çalıştırın. Yönetici yetkisi istemez;
`%LOCALAPPDATA%\Programs\VideoKontrolcu` klasörüne kurar.

Kurmadan denemek isterseniz `dist\VideoKontrolcu-Tasinabilir-1.0.16.exe` dosyasını doğrudan
çalıştırabilirsiniz. Hedef bilgisayarda .NET kurulu olması gerekmez.

> **Program çalıştığında pencere açılmaz** — doğrudan bildirim alanına yerleşir. İlk
> çalıştırmada bunu hatırlatan bir bildirim gösterilir. Zaten çalışırken exe'ye tekrar
> çift tıklarsanız yeni bir kopya açılmaz; çalışan kopyanın Ayarlar penceresi açılır.

Ayarlardaki **Açılışta GitHub'dan yeni sürüm denetle** kutusu açıksa program günde bir
kez `releases/latest` adresine bakar. Daha yeni bir sürüm varsa tepside haber verir;
bildirime tıklayınca indirme sayfası açılır. Tepsi menüsündeki **Güncelleme denetle**
veya Ayarlar'daki **Şimdi denetle** hemen bakar.

Kaldırmak için: Ayarlar penceresindeki **Programı kaldır...**, kurulum klasöründeki
**Kaldır.exe**, veya **Ayarlar > Uygulamalar > Video Kontrolcü > Kaldır**.

## Sorun giderme

Ayarlar penceresindeki **"Medya oturumunu incele / test et"** düğmesi, o an hangi
oynatıcının medya oturumu açtığını ve sarmanın desteklenip desteklenmediğini gösterir.

- **"Sarma: desteklenmiyor" yazıyorsa** — o oynatıcı medya oturumu üzerinden konum
  değiştirmeye izin vermiyor. Ayarlardan sarma yöntemini **"Uyumluluk"** yapın; tuş
  oynatıcıya iletilir (bu durumda oynatma çubuğu belirebilir).
- **Hiç oturum görünmüyorsa** — video gerçekten oynuyor mu? Bazı oynatıcılar yalnızca
  oynatma başladıktan sonra oturum açar.
- **Tuşlar hiç çalışmıyorsa** — kısayollar yalnızca listedeki oynatıcılar ön plandayken
  çalışır. Tarayıcıda (YouTube vb.) izliyorsanız `chrome.exe` gibi süreç adını listeye
  eklemeniz gerekir. Ayarlardaki **Ayrıntılı günlük tut** seçeneğini açıp tuşlara basın;
  günlük dosyası hangi sürecin ön planda olduğunu ve tuşun neden işlenmediğini yazar.
- Windows, yavaş yanıt veren klavye kancalarını haber vermeden devre dışı bırakır. Program
  10 saniyede bir kancayı yoklar ve düşmüşse kendiliğinden yeniden kurar.
- Günlük dosyası: `%APPDATA%\VideoKontrolcu\log.txt`
- Ayarlar dosyası: `%APPDATA%\VideoKontrolcu\config.json`

## Kaynaktan derleme

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Çıktılar `dist\` klasörüne yazılır. Gereken tek şey .NET 10 SDK'sıdır.

### Proje yapısı

```
src/VideoKontrolcu/
  Program.cs                    giriş noktası, tek örnek kontrolü, --uninstall
  Core/KeyboardHook.cs          WH_KEYBOARD_LL kancası, tuş yutma
  Core/ForegroundApp.cs         ön plandaki gerçek sürecin çözümlenmesi (UWP dahil)
  Core/MediaController.cs       medya oturumu üzerinden sarma / duraklatma
  Core/AudioController.cs       Core Audio ile uygulama / sistem sesi
  Core/VolumeOsd.cs             Windows ses gostergesini acma
  Core/CoreAudioInterop.cs      COM arayüz tanımları
  Core/ControlService.cs        tuş -> eylem eşlemesi
  Core/ActionWorker.cs          MTA arka plan iş kuyruğu
  Core/AppConfig.cs             JSON ayarlar
  Core/UpdateChecker.cs         GitHub Releases güncelleme denetimi
  Core/SingleInstance.cs        tek örnek + ikinci örneği yönlendirme
  Core/StartupManager.cs        Windows ile başlatma (HKCU Run)
  Core/Uninstaller.cs           --uninstall ile kaldırma
  UI/TrayApplicationContext.cs  tepsi simgesi ve menü
  UI/OptionsForm.cs             ayarlar penceresi
  UI/HotkeyBox.cs               kısayol yakalama kutusu
  UI/DecimalBox.cs              gereksiz ondalık göstermeyen sayı kutusu
  UI/HiddenWindow.cs            görünmez pencere (UI köprüsü + mesaj alıcı)
src/Kaldir/Kaldir.cs            kurulum klasöründeki Kaldır.exe (küçük kaldırıcı)
src/Setup/                      kurulum programı (payload.zip gömülür)
```

### Neden kurulum dosyası 94 MB?

Uygulama ve kurulum programı ayrı ayrı "kendi kendine yeterli" (self-contained) derleniyor,
yani her ikisi de .NET çalışma zamanını içinde taşıyor. Böylece hiçbir ön koşul gerekmiyor.
WinForms kırpmayı (trimming) desteklemediği için SDK bu optimizasyona izin vermiyor.
