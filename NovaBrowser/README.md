# NOVA Browser 1.1.1 — Windows x64

NOVA Browser, C# WinForms ve Microsoft Edge WebView2 kullanan Chromium tabanli bir Windows tarayici kaynak projesidir.

## Kullanici icin en kolay kurulum

1. ZIP dosyasinin tamamini Windows 10/11 64-bit bilgisayarinda bir klasore cikart.
2. `NovaBrowser` klasorunu ac.
3. `build-release.bat` dosyasina cift tikla.
4. Ilk calistirmada .NET 10 SDK yoksa betik Microsoft'un resmi sunucusundan indirip kullanici klasorune kurar. Visual Studio gerekmez. Bu adim ve NuGet paketlerinin indirilmesi icin internet baglantisi gerekir.
5. Derleme tamamlandiginda cikti klasoru otomatik acilir. `NOVA Browser.exe` dosyasina cift tikla.

Derleme ciktisi:

`bin\Release\net10.0-windows\win-x64\publish\NOVA Browser.exe`

Bu paket .NET 10 runtime'ini EXE icine dahil edecek sekilde publish edilir. Hedef bilgisayarda ayrica .NET Desktop Runtime kurulmasi gerekmez.

## Gerekli tarayici bileseni

NOVA'nin Chromium motoru Microsoft Edge WebView2 Runtime'dir. Bu bilesen Windows'ta yoksa Microsoft'un resmi WebView2 sayfasindan Evergreen Runtime kur:

https://developer.microsoft.com/microsoft-edge/webview2/

## Ozellikler

- Chromium tabanli sayfa motoru (Microsoft Edge WebView2)
- Coklu sekmeler, geri/ileri, yenile, ana sayfa ve adres/arama cubugu
- Bolunmus ekran: iki web sayfasini ayni anda gosterme
- Metin cevirisi: otomatik kaynak dil algilama ve secilen hedef dile ceviri
- Yer imleri ve yer imi cubugu
- Yerel gecmis listesi, arama ve kayit silme
- Son oturum sekmelerini kaydetme ve geri yukleme
- Kalici WebView2 profil klasoru (cerezler ve site depolamasi)
- Alan adi tabanli reklam/takipci engelleme
- Indirilen dosyalar klasoru ve PDF kaydetme
- Gizli pencere
- Yakinlastirma ve parola otomatik kaydetme/doldurma ayarlari
- SOCKS4/SOCKS5/HTTP/HTTPS proxy ayari

## Klavye kisayollari

- `Ctrl + T`: yeni sekme
- `Ctrl + W`: sekmeyi kapat
- `Ctrl + L`: adres cubuguna git
- `Ctrl + D`: yer imine ekle/kaldir
- `Ctrl + H`: gecmis
- `Ctrl + J`: indirmeler klasoru
- `Ctrl + Shift + N`: gizli pencere
- `Ctrl + Shift + S`: bolunmus ekran
- `Ctrl + Alt + T`: metin ceviri penceresi
- `Ctrl + R`: sayfayi yenile

## Gizlilik ve hizmet notlari

- Ceviri, yazilan metni Google Translate web uc noktasina gonderir. Sifre veya hassas bilgi cevirtme. Bu herkese acik web uc noktasi resmi API garantisi sunmaz ve degisebilir.
- Proxy tek basina VPN degildir. NOVA bir VPN sunucusu/aboneligi saglamaz.
- Reklam engelleme alan adi listesine dayanir; tum reklam turlerini engelleme garantisi yoktur.
- Web sitesi oturumlari ve cerezler Windows kullanici profilindeki NOVA veri klasorunde saklanir.
- Gizli pencere yerel NOVA gecmisini kalici kaydetmez; ag ve ziyaret edilen siteler etkinligi yine gorebilir.

Kullanici verileri `%LOCALAPPDATA%\NOVA Browser` altinda tutulur.

## Teknik gereksinimler

- Windows 10/11 64-bit
- Ilk derleme icin internet baglantisi
- Microsoft Edge WebView2 Runtime
- Derleme betigi .NET 10 SDK'yi gerekirse kullanici klasorune indirir

Kaynak kodu bu dagitim ortaminda Windows'ta derlenememistir. Bu nedenle `.exe` dosyasi ZIP'in icinde hazir olarak bulunmaz; Windows bilgisayarinda `build-release.bat` calistirildiginda olusturulur.
