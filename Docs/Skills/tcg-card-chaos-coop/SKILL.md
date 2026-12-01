---
name: tcg-card-chaos-coop
description: TCG Card Chaos Unity projesinde Steam co-op geliştirmesi, hata düzeltmesi, test veya durum özeti istendiğinde kullan. Projenin kalıcı çok oyunculu kararlarını uygula ve her co-op değişikliğinde proje hafızasını güncelle.
---

# TCG Card Chaos co-op

Bu projede co-op işine başlarken çalıştığın proje kopyasındaki `AGENTS.md` ve [Co-op durumu](references/coop-durumu.md) dosyasını oku. Son konuşmayı hatırlamaya ihtiyaç duymadan, ilgili sistemin güncel kodunu ve testlerini bu kayıttan bulabilirsin.

## Geliştirme ve test

- Tek oyunculu mağazanın kaynağı co-op dalının ayrıldığı `full_release_card_1` sürümüdür (`959270336`). `Assets/Scenes/MainScene.unity` ve `MainScene.unity.meta` dosyalarını değiştirme. Unity testlerinde bu sahneyi yeniden kaydetme. Teslim ve commit öncesinde `git diff --exit-code 959270336 -- Assets/Scenes/MainScene.unity Assets/Scenes/MainScene.unity.meta` çıktısı boş olmalı.
- Tek oyunculu mağaza, kart sunumu ve etkileşim zamanlaması için aynı eylemin tek oyunculu sürümünü referans al. Ağ üzerindeki sahiplik onayını kartın elde veya rafta görünme animasyonundan ayrı değerlendir.
- Her geliştirme aşamasında değişikliğe uygun yerel çok oyunculu testi çalıştır. Kart işlemlerinde normal kartları, İngilizce ve Japonca PSA/TCG kartlarını, kapalı paketi ve açılan ürünleri kapsa. Hareket veya görüntü değiştiğinde üç botla dört katı ve merdivenleri gözle, kart netliğini ve kare sürelerini kontrol et.
- Karakter hareketini veya animasyonunu değiştirirken bot, ev sahibi ve misafiri birlikte değerlendir. Yerel oyuncunun birinci şahıs görüşünü ve aynı hareketin takım arkadaşının kamerasında nasıl göründüğünü kontrol et. Merdiven inişinde düz zemindeki yürüyüş hızını koru. `aisle` senaryosunda botu, gerçek oyuncu kontrolcüsünü ve takım arkadaşının gördüğü ayakları hem düzenli hem gecikmeli paketlerle doğrula.
- Teste `MenuScene` üzerinden gir. Başlamadan Editor oyun sesini ve açacağın her bağımsız test oyuncusunun sesini kapat. Bilgisayarın genel ses düzeyini koru. Kullanıcı diğer monitörde çalışırken arka plan araçlarını kullan.
- Co-op mağazasının katlarını, dolaplarını ve kart yerleşimini doğrudan `Assets/Scenes/CoopShop.unity` içinde düzenle. `MainScene` tek oyunculu mağazadır. Eski içerik araçlarını kullanırken hangi sahneye yazdıklarını kontrol et.
- Kat veya merdiven değişikliklerinde `./Tools/Test-CoopShop.ps1 -Cases gallery,upper-shop,legacy` ile yerleşimi, misafir envanterini ve eski kaydı doğrula. Görünen elde 1, 5, 15 ve atış sonrası 14 kartı doğrulamak için `hands` senaryosunu çalıştır. Botların üst galerilerde ve merdivende karşılıklı geçişini, düz yürüyüş hızını ve dolap önündeki kartların erişimini `aisle` ile doğrula. Yeni Japonca galeri kartlarının kaynak çizimleri ve dolapları `Docs/CoopJapaneseGallery.md` içinde listelenir. Çizim maliyeti için `render-tour`, bir saatlik bot ve kayıt testi için `endurance` senaryosunu kullan.
- Mağazanın baştan sona tamamlanabildiğini sınamak için sessiz Windows test sürümünde `./Tools/Test-CoopShop.ps1 -Cases finish-shop` çalıştır. Ev sahibi ve üç botun paketlerden çıkanlar dahil bütün kartları yerleştirmesini, sol üst sayaçları ve bitiş ekranını kontrol et. `finish-shop/cabinets.tsv` her dolabın katını, türünü ve dolu, doğru, toplam yuva sayılarını kaydeder.
- Dolu odaya giriş ve son kartla bitiş için `dense-seed,dense-join,dense-resume` sırasını kullan. `dense-join` senaryosunda geç katılan oyuncunun gönderim kuyruğu dolunca aynı kart güncellemesinin tekrar gönderildiğini ve diğerlerinin kart yerleştirebildiğini doğrula. Aynı koşunun kayıt klasörünü `-FixtureDirectory` ile vererek `busy-empty,busy-full` senaryolarında aynı merdiveni 1080p ölç. E ile seçimi `aim-shop`, başka oyuncunun attığı kartı veya paketi alma davranışını `throw-shop` ile doğrula.
- Oyun içi sıralamayı dört oyunculu `full-shop` ile ve `Tools/Invoke-BackgroundUnity.ps1 -Steps shop,standings,capture,pause,click:Button_Load,capture` ile kontrol et. Kart geri alma, aynı ağ mesajının tekrarı ve kayıttan gelen kart sahipliği PlayMode testlerinde kapsanır.
- Ortak beceriler değiştiğinde sessiz dört oyunculu `skills` senaryosunu çalıştır. Sesli sohbeti `Tools/tests/voice/Voice.csproj` ile aygıtsız dene. Aynı anda iki konuşmacıyı, kişisel susturmayı, tüm sesi kapatmayı, mikrofonu kapatıp hemen açmayı ve oda değiştirmeyi kontrol et.
- Son testten sonra Unity Console’u incele, hata ve istisnaların nedenini düzeltip yeniden doğrula. Test için açtığın oyun süreçlerini kapat. Mağaza yerleşimi üzerinde çalışırken `CoopShop` sahnesini düzenlemeye açık bırak. Diğer testlerden sonra `MenuScene` sahnesine dön. Her iki durumda da Editor’ün Edit modunda ve sessiz olduğunu doğrula.
- İki gerçek Steam hesabıyla uçtan uca bağlantı, ses ve başarım doğrulamasını co-op tamamlandığında, yayın öncesinde yap. Sesli dinleme testi için kullanıcının son ses testi isteğini bekle.

## Her değişiklikte hafızayı güncelle

1. Yeni co-op özelliği, düzeltme veya değişen kullanıcı kararı için aynı çalışma içinde [Co-op durumu](references/coop-durumu.md) dosyasındaki ilgili maddeyi düzenle. Davranışı ve dokunan oyuncuları belirt. Bir karar değiştiğinde önceki açıklamanın yerine güncel kuralı yaz.
2. Çalıştırdığın testi, sonucunu ve hâlâ bekleyen doğrulamayı kaydet. Önerileri uygulanmış, yerel simülasyonu canlı Steam testi olarak işaretleme. Tarihli test sonucu yalnızca o çalıştırmayı anlatır.
3. Test komutu, Unity çalışma tercihi veya bakım yöntemi değiştiyse bu giriş dosyasını da güncelle. Kart, kayıt, ağ veya başarım kuralında değişiklik varsa karşılık gelen kaynak ve test bağlantılarını gözden geçir.
4. Düzenlemeyi çalıştığın proje kopyasındaki `Docs/Skills/tcg-card-chaos-coop/` altında yap. Böylece kod ve onu açıklayan karar birlikte sürüm kontrolünde izlenebilir.
