# Tıkır

[![CI](https://github.com/EmirhanCalik/tikir/actions/workflows/ci.yml/badge.svg)](https://github.com/EmirhanCalik/tikir/actions/workflows/ci.yml)

Windows için küçük, açık kaynaklı bir otomatik tıklama ve tuş tekrarlama aracı. Tetikleyiciyi seç, basılacak tuşu seç, hızı ayarla. Ya da ekranda yerleri işaretle, sırayla hepsine bassın.

[English](README.md) · [İndir](https://github.com/EmirhanCalik/tikir/releases/latest)

<p>
  <img src="docs/tr-dark.png" width="300" alt="Tıkır koyu temada: tetikleyici F6, basılacak tuş Sol tık, saniyede 10 basış">
  <img src="docs/tr-light.png" width="300" alt="Aynı pencere açık temada">
</p>

## Özellikler

- **İstediğin tetikleyici:** soldaki tuşa tıkla, sonra klavyeden bir tuşa ya da bir fare düğmesine (sol, sağ, orta, yan) bas.
- **İstediğin çıktı:** basılacak tuş da aynı şekilde atanır. Fareyle tıklayabilir ya da Esc, Boşluk, E gibi bir tuşa basabilir. Tetikleyici ile çıktı aynı tuş bile olabilir.
- **Basılı tut veya aç / kapat:** tetikleyici basılıyken çalışır ya da bir basışla başlar, bir basışla durur.
- **Ekranda noktalar:** `Ctrl + F8` bas, makronun basacağı yerlere tıkla. Her noktanın tuşu, basış sayısı ve beklemesi ayrı ayarlanır.
- **Kayıtlı makrolar:** 50 taneye kadar sakla. Her birinin adı, tuşları, hızı, çalışma şekli, sınırı ve noktaları ayrıdır. Üstteki listeden birinden diğerine geç.
- **Acil kapatma:** herhangi bir pencerede `Ctrl + F9` makroyu hemen durdurur ve sen açana kadar tetikleyiciyi kapalı tutar.
- **Saniyede 0,1 ile 500 basış**, sayaç ve isteğe bağlı sınır.
- İsteğe bağlı başlama ve durma sesi, pencereyi üstte tutan raptiye.
- Türkçe ve İngilizce, koyu ve açık tema. İlk açılışta Windows ayarına uyar.
- Tek küçük exe. Kurulum, yönetici izni ve ağ erişimi yok.

## Kullanım

1. [Sürümler](https://github.com/EmirhanCalik/tikir/releases/latest) sayfasından `Tikir.exe` dosyasını indir ve çalıştır. Windows 10 (1903 ve sonrası) ile 11'de gereken her şey zaten var.
2. Bir tuşa tıkla ve istediğin tuşa bas. 5 saniye içinde basmazsan eski tuş kalır.
3. Hızı ve çalışma şeklini ayarla, sonra tetikleyiciyi istediğin pencerede kullan.

### Ekranda noktalar

<img src="docs/points-tr.png" width="720" alt="Bir programın üstünde nokta düzenleyici: çizgiyle bağlı üç numaralı nokta ve 3. noktanın ayarları">

1. Herhangi bir pencerede `Ctrl + F8` bas ya da Tıkır'da **Noktalar** seç. Ekran kararır, düzenleyici bütün monitörlerde en üstte açılır.
2. Nokta eklemek için boş bir yere tıkla. Taşımak için sürükle ya da tek piksel için ok tuşlarını kullan (Shift ile 10). Delete noktayı siler.
3. Orada neye basılacağını, kaç kez basılacağını ve her basıştan sonra ne kadar bekleneceğini ayarla.
4. Yeniden `Ctrl + F8`, Esc ya da **Bitti**. Tetikleyici artık noktalara sırayla basar, sonuncudan sonra başa döner.

Makro, fare imlecini her noktaya götürür. Noktalar ekranda sabit yerlerdir: arkadaki pencere taşınırsa noktaları da taşı. *Şu kadar basınca dur* bütün noktalardaki basışların toplamını sayar.

Hedef Tıkır'ın kendi penceresiyse basışlar duraklar, böylece kendi düğmelerine tıklamaz.

### Kayıtlı makrolar

Üstteki kutu kullanılan makroyu gösterir. Başka birini seçmek, yenisini eklemek, kopyalamak, adını değiştirmek ya da silmek için kutuya tıkla.

Kaydet düğmesi yok: her değişiklik doğrudan kullanılan makroya yazılır. Yalnızca o makro tetikleyicisini dinler, bu yüzden birkaç makro aynı tuşu kullanabilir. Başka makro seçmek çalışanı durdurur.

`Ctrl + F7` herhangi bir pencerede sonraki makroya geçer. Hoparlör düğmesiyle sesleri açarsan geçişte ses de çalar.

### Acil kapatma

Herhangi bir pencerede `Ctrl + F9` bas ya da Tıkır'da **Acil kapat** seç. Çalışan makro durur, nokta düzenleyici kapanır ve hangi makroyu seçersen seç tetikleyici çalışmaz. Kısayol yalnızca kapatır, bu yüzden iki kez basmak sorun olmaz. Devam etmek için Tıkır'da **Makroları aç** düğmesine tıkla. Tıkır'ı yeniden başlattığında da makrolar açık gelir.

Bu kısayollardan birini başka bir program kullanıyorsa Tıkır onu göstermez. Düğmeler yine çalışır.

### Bilmen gerekenler

- **SmartScreen uyarısı:** exe'nin kod imzası yok, bu yüzden Windows "Windows kişisel bilgisayarınızı korudu" diyebilir. Önce dosyayı doğrula (aşağıda), sonra *Ek bilgi*, *Yine de çalıştır* seç.
- **Antivirüs:** otomatik tıklayıcılar girişi izler ve gönderir, bazı antivirüsler bu davranışı işaretler. Seninki işaretlerse kodu okuyup exe'yi kendin derleyebilirsin.
- **Yönetici olarak çalışan programlar** normal programlardan gelen girişi yok sayar. Onlar için Tıkır'ı da yönetici olarak çalıştır.
- **Oyunlar:** birçok çevrimiçi oyun makroyu yasaklar ve hesabını kapatabilir. Tıkır hile korumasından gizlenmez.
- **Tam ekranı tek başına kullanan oyunlar** nokta düzenleyiciyi gizleyebilir. Oyunu kenarlıksız ya da pencereli moda al.
- Kaç basışın işleneceğine hedef program karar verir. Girişi saniyede 60 kez okuyan bir oyun 500 basışı saymaz.

### İndirdiğin dosyayı doğrula

Sürümler, etiketlenen kaynak koddan GitHub Actions ile derlenir. [GitHub CLI](https://cli.github.com) ile:

```
gh attestation verify Tikir.exe --repo EmirhanCalik/tikir
```

Dosya özeti her sürümdeki `SHA256SUMS.txt` içindedir.

## Gizlilik

Tıkır, tetikleyiciyi başka pencerelerde de fark etmek için Windows giriş kancası kullanır. Her olayı tetikleyiciyle karşılaştırır ve bırakır: hiçbir şey saklanmaz, gönderilmez. Tetikleyici fare düğmesiyse klavye yalnızca tuş atarken dinlenir, tersi de geçerli. Kod [`InputHook.cs`](src/Tikir/Native/InputHook.cs) dosyasında. `Ctrl + F7`, `Ctrl + F8` ve `Ctrl + F9` sıradan Windows kısayollarıdır, kanca gerektirmez. Ayarlar `%AppData%\Tikir\settings.json` içinde.

## Derleme

Windows ve .NET SDK 9 gerekir.

```
dotnet build Tikir.sln -c Release
dotnet test Tikir.sln -c Release
```

Exe `src/Tikir/bin/Release/net48` klasörüne yazılır. Masaüstü testleri pencere açar ve gerçek F22-F24 basışları gönderir. İki test fareyi ya da klavyeyi ele geçirir ve yalnızca `CI=true` ile çalışır. Hepsini atlamak için: `--filter "Category!=Desktop"`.

C#, WPF, .NET Framework 4.8. `Core` mantığı içerir ve Windows çağrısı yapmaz; kancalar, giriş ve zamanlama `Native` içindedir.

## Lisans

[MIT](LICENSE)
