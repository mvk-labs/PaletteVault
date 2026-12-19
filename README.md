# PaletteVault

Windows için modern, hızlı, açık/koyu temalı ve klasör tabanlı **renk paleti keşif, arşivleme ve masaüstü senkronizasyon** uygulaması (**.NET 8 WPF + WebView2**).

![PaletteVault Ana Ekran - Koyu Tema](docs/screenshots/explore-dark.png)

---

## Neler Sunar?

- **Palet Keşfi (Açık & Koyu Tema):** Yeni, popüler ve rastgele paletleri görüntüleyin; renk noktalarına veya tema etiketlerine (`Pastel`, `Vintage`, `Neon`, `Dark`, `Warm` vb.) göre filtreleyin, HEX/etiket/URL araması yapın.
- **Klasör Tabanlı Arşivleme:** Beğendiğiniz paletleri `Tüm Beğendiklerim`, `Web Tasarım`, `Mobil Uygulama` gibi kendi oluşturduğunuz klasörlerde düzenleyin, klasörleri yeniden adlandırın veya içindeki paletleri taşıyarak/silerek güvenle yönetin.
- **Otomatik Disk & Google Drive / Bulut Klasör Senkronizasyonu:** Beğendiğiniz veya düzenlediğiniz her palet seçtiğiniz klasöre (`Belgeler\PaletteVault` veya sizin seçtiğiniz Google Drive / OneDrive / özel bir klasör) **anında otomatik** kaydedilir; uygulama içinden sildiğiniz veya taşıdığınız paletler/klasörler diskten de eşzamanlı güncellenir.
- **Tek Tıkla Palet Detayı, Not ve Dışa Aktarma:** Her palet için HEX / RGB değerlerini kopyalayın, `:root` CSS değişkenleri alın, kişisel not ekleyin veya yüksek çözünürlüklü PNG palet kartı oluşturun.
- **Özel Palet Oluşturucu:** Sıfırdan 4 renkli paletler tasarlayın, uyumlu rastgele kombinasyonlar üretin, etiketleyin ve doğrudan istediğiniz klasöre kaydedin.
- **Tam Yedekleme ve Kurtarma:** Tema, varsayılan sıralama, tüm klasörler, notlar ve paletler tek `.json` dosyasına dışa aktarılabilir ve geri yüklenebilir; ayrıca `%LocalAppData%\PaletteVault\auto-backup.json` üzerinden otomatik kurtarma desteği sunar.
- **Fare İleri / Geri Tuş Desteği:** Görünümler arasında fare yan tuşları (`Geri` / `İleri`), `Alt + Ok` kısayolları veya üst gezinti düğmeleriyle hızlıca geçiş yapın.

---

## Ekran Görüntüleri ve Kullanım Rehberi

### 1. Ana Ekran ve Palet Keşfi (Koyu & Açık Tema)

Sol menüden **Yeni**, **Popüler** veya **Rastgele** sıralamalar arasında geçiş yapabilir, renk noktalarından ya da temalardan filtreleme uygulayabilirsiniz. Sağ üstteki tema düğmesiyle Windows pencere başlık çubuğuyla uyumlu **Koyu** veya **Açık** görünüme anında geçebilir, durum rozetinden **Canlı Akış** ile yerleşik **Çevrimdışı Katalog** arasında tek tıkla seçim yapabilirsiniz.

| Koyu Tema (Varsayılan) | Açık Tema |
| :---: | :---: |
| ![Koyu Tema](docs/screenshots/explore-dark.png) | ![Açık Tema](docs/screenshots/explore-light.png) |

---

### 2. Klasörlerim, Otomatik Klasör Senkronizasyonu ve Tam Yedekleme

**Klasörlerim** sekmesinde paletlerinizi projelerinize göre klasörlere ayırabilir, kartların altında eklediğiniz kişisel notları doğrudan görebilirsiniz.

![Klasörlerim Görünümü](docs/screenshots/folders.png)

Sol alt panelden **Otomatik Kayıt Klasörü** yolunu dilediğiniz gibi değiştirebilirsiniz (örneğin bir **Google Drive** veya bulut senkronizasyon klasörü seçebilirsiniz). Diskteki klasör yapısı otomatik olarak şu düzende tutulur:

```text
Belgeler\PaletteVault\               (veya seçtiğiniz özel kayıt klasörü)
├── library.json                     # Tüm klasörler, paletler, notlar ve ayarlar
├── Web Tasarım\
│   ├── #071B2B-#167D8D-#B9E4E8-#EEEEEE.png
│   ├── renk-kodlari.txt             # Klasördeki tüm paletlerin HEX/RGB/not özeti
│   └── Tek Tek Paletler\            # Her palet için Türkçe renk adıyla aranabilir alt klasör
│       └── 01 - Lacivert-Camgöbeği-Buz Mavisi-Açık Gri (#071B2B...)\
│           ├── #071B2B-#167D8D-#B9E4E8-#EEEEEE.png
│           └── renk-kodlari.txt     # HEX, RGB, CSS değişkenleri ve palet notu
└── Mobil Uygulama\
    └── ...
```

- **Tam Yedek Al (.json) / Yedekten Geri Yükle (.json):** Tüm kütüphanenizi, klasör yapınızı, notlarınızı ve uygulama tercihlerinizi tek dosyada yedekleyip başka bir bilgisayara taşıyabilirsiniz.
- **PC'ye Klasör Klasör Kaydet:** İstediğiniz zaman farklı bir konuma klasör + PNG + `renk-kodlari.txt` arşivi çıkarabilirsiniz.

---

### 3. Palet Detayı, Not Ekleme ve Dışa Aktarma

Herhangi bir karttaki **Detay** düğmesine tıkladığınızda (veya arama çubuğuna `24` karakterli HEX kodu ya da palet bağlantısı yapıştırdığınızda) tam detay ekranı açılır. Buradan:
- Her rengin üzerine tıklayarak `#HEX` kodunu kopyalayabilir,
- `rgb(...)` karşılıklarını görebilir,
- **PNG İndir** veya **CSS** butonlarıyla projenize anında aktarabilir,
- **Klasör Seç** ve **Not (İsteğe Bağlı)** alanlarıyla paletinizi arşivleyebilirsiniz.

![Palet Detay Görünümü](docs/screenshots/detail.png)

---

### 4. Özel Palet Oluşturucu

Üst menüdeki **+ Oluştur** sekmesinden 4 renkli özel paletler hazırlayabilir, HEX kodlarını elle girebilir veya **Rastgele Palet** butonuyla uyumlu renk kombinasyonları türeterek doğrudan istediğiniz klasöre kaydedebilirsiniz.

![Özel Palet Oluşturucu](docs/screenshots/create.png)

---

## İndirme ve Kurulum

Hazır derlenmiş Windows sürümlerini [GitHub Releases (v1.0.0)](https://github.com/mvk-labs/PaletteVault/releases/tag/v1.0.0) sayfasından indirebilirsiniz:

- **Kurulum Sihirbazı (`PaletteVault_Kurulum.exe`):** Başlat Menüsü ve isteğe bağlı Masaüstü kısayolu oluşturan standart Windows kurulum paketi.
- **Taşınabilir Sürüm (`PaletteVault.exe`):** Kurulum gerektirmeyen tek dosya yürütülebilir uygulama.

---

## Kaynak Koddan Derleme (Build)

Gereksinimler: [.NET 8 SDK](https://dotnet.microsoft.com/download) ve Windows Edge WebView2 Runtime.

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Kurulum sihirbazını (`PaletteVault_Kurulum.exe`) oluşturmak için [Inno Setup 6](https://jrsoftware.org/isinfo.php) ile:

```powershell
iscc installer\PaletteVaultSetup.iss
```

---

## Yasal Uyarı / Sorumluluk Reddi (Disclaimer)

- **PaletteVault**, bağımsız ve açık kaynaklı bir masaüstü uygulamasıdır; Color Hunt veya başka herhangi bir üçüncü taraf platform ile resmi bir bağlantısı, ortaklığı ya da onayı yoktur.
- Ham HEX renk kodları olgusal renk değerleridir. Uygulama varsayılan olarak yerleşik paletler ve kullanıcı tarafından oluşturulan paletlerle çevrimdışı çalışabilir; **Canlı Akış** özelliği yalnızca kullanıcının tercihiyle kamuya açık palet akışını görüntüler ve istenildiğinde arayüzden kapatılabilir.
- Tüm marka adları ve ticari haklar ilgili sahiplerine aittir.

## Lisans

[MIT](LICENSE) — mvk-labs
