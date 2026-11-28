---
name: tcg-card-chaos-coop
description: TCG Card Chaos Unity projesinde Steam co-op geliştirmesi, hata düzeltmesi, test veya durum özeti istendiğinde kullan. Projenin kalıcı çok oyunculu kararlarını uygula ve her co-op değişikliğinde proje hafızasını güncelle.
---

# TCG Card Chaos co-op

Bu projede co-op işine başlarken çalıştığın proje kopyasındaki `AGENTS.md` ve [Co-op durumu](references/coop-durumu.md) dosyasını oku. Son konuşmayı hatırlamaya ihtiyaç duymadan, ilgili sistemin güncel kodunu ve testlerini bu kayıttan bulabilirsin.

## Geliştirme ve test

- Tek oyunculu mağaza, kart sunumu ve etkileşim zamanlaması için aynı eylemin tek oyunculu sürümünü referans al. Ağ üzerindeki sahiplik onayını kartın elde veya rafta görünme animasyonundan ayrı değerlendir.
- Her geliştirme aşamasında değişikliğe uygun yerel çok oyunculu testi çalıştır. Kart işlemlerinde normal kartları, İngilizce ve Japonca PSA/TCG kartlarını, kapalı paketi ve açılan ürünleri kapsa. Hareket veya görüntü değiştiğinde üç botla iki katı ve merdivenleri gözle, kart netliğini ve kare sürelerini kontrol et.
- Teste `MenuScene` üzerinden gir. Başlamadan Editor oyun sesini ve açacağın her bağımsız test oyuncusunun sesini kapat. Bilgisayarın genel ses düzeyini koru. Kullanıcı diğer monitörde çalışırken arka plan araçlarını kullan.
- Son testten sonra Unity Console’u incele, hata ve istisnaların nedenini düzeltip yeniden doğrula. Test için açtığın oyun süreçlerini kapat. Editor’ün `MenuScene` açıkken Edit modunda ve sessiz kaldığını doğrula.
- İki gerçek Steam hesabıyla uçtan uca bağlantı, ses ve başarım doğrulamasını co-op tamamlandığında, yayın öncesinde yap. Sesli dinleme testi için kullanıcının son ses testi isteğini bekle.

## Her değişiklikte hafızayı güncelle

1. Yeni co-op özelliği, düzeltme veya değişen kullanıcı kararı için aynı çalışma içinde [Co-op durumu](references/coop-durumu.md) dosyasındaki ilgili maddeyi düzenle. Davranışı ve dokunan oyuncuları belirt. Bir karar değiştiğinde önceki açıklamanın yerine güncel kuralı yaz.
2. Çalıştırdığın testi, sonucunu ve hâlâ bekleyen doğrulamayı kaydet. Önerileri uygulanmış, yerel simülasyonu canlı Steam testi olarak işaretleme. Tarihli test sonucu yalnızca o çalıştırmayı anlatır.
3. Test komutu, Unity çalışma tercihi veya bakım yöntemi değiştiyse bu giriş dosyasını da güncelle. Kart, kayıt, ağ veya başarım kuralında değişiklik varsa karşılık gelen kaynak ve test bağlantılarını gözden geçir.
4. Düzenlemeyi çalıştığın proje kopyasındaki `Docs/Skills/tcg-card-chaos-coop/` altında yap. Böylece kod ve onu açıklayan karar birlikte sürüm kontrolünde izlenebilir.
