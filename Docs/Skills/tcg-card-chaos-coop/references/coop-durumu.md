# TCG Card Chaos co-op durumu

## Oyuncunun gördüğü davranış

- **Mağazaya giriş.** Ana menüdeki Multiplayer düğmesi tek büyük mağazaya açılır. Odayı bir oyuncu barındırır. Toplam kapasite ev sahibi dahil dört kişidir. Herkese açık veya özel oda, isteğe bağlı şifre, oda kodu ve arkadaş daveti bulunur. Hazır olmayan misafiri ev sahibi lobiden onayla çıkarabilir. Diğer üyelerin hazır durumu korunur.
- **Karakterler.** Dört karakter ve karakter başına iki kıyafet vardır. Seçim ekranı Steam profil adını gösterir ve önizleme fareyle sağa sola döner. Oyuncu birinci şahısta oynar. Takım arkadaşlarının üstünde isimleri, ellerinde taşıdıkları kart, paket veya PSA görünür. Yerel oyuncunun orijinal kart ve el görünümü korunur. Karakter ölçeği 1,2’dir. Yürüme ve koşma animasyonları hıza uyar, Shift ile koşma ortak becerinin açılmasına bağlıdır. Oyuncular birbirinin ve köpeğin içinden geçebilir.
- **Kartlar ve el.** Her oyuncunun eli kendine aittir. Aynı karta veya yuvaya iki kişi uzanırsa sonucu ev sahibi belirler. El kapasitesi 10’dan başlar, ortak yükseltmelerle 15’e ulaşır. Kapalı paket bir yer tutar. Açılınca kendi yuvası boşalır ve beş kart için yer ayrılır. F ile toplanan kartlar açılış sırasıyla ekrandan ele uçar. Yerden alma, fırlatma ve rafa koymada da tek oyunculu animasyonu ve kart netliğini koru.
- **Beceriler ve başarımlar.** Anahtarlarla açılan beceriler, yükseltmeler ve ortak kullanım süreleri oda ilerlemesine aittir. Oyuncuların eli ayrı olduğu için el becerilerinin etkisini her katılımcının elinde doğrula. Steam başarımı kişiye aittir. 10 raf tamamlandığında katılan kişi, ekiple 11. eşiği geçtiğinde 11 başarımını alır. Son kartı kimin koyduğu önemli değildir. `SHOP_COMPLETE` tamamlanma anında içeride olanlara verilir. Bekleyen kazanımlar her Steam hesabı için ayrı tutulur. [Steam başarım kuralları](../../../../Docs/SteamSkillAchievements.md)
- **Ses ve köpek.** Sesli sohbet isteğe bağlıdır. V basılıyken konuşulur. Oyuncu bir kişiyi susturabilir veya tüm sesli sohbeti kapatıp yeniden açabilir. Konuşan oyuncu arayüzde gösterilir. Köpeğin rotasını ve animasyonunu ev sahibi belirler. Köpeği gizleme tercihi her oyuncunun kendi görüntüsünü etkiler.
- **Arayüz.** Oyunun kendi düğme ve panellerini, Baloo 2 ExtraBold yazı tipini ve Noto yedeklerini kullan. Yeni metinlerin 12 dil karşılığı olmalı. Açık ekranda dil değişirken seçim korunur. Steam adları ve oda kodları aynen gösterilir. [Proje arayüz kuralları](../../../../AGENTS.md)

## Kayıt ve bağlantı

- Tek oyunculu kayıt ile ev sahibinin co-op mağaza kaydı ayrıdır. Devam düğmesi son kayıt tarihini gösterir. Yeni mağazanın mevcut kaydın üzerine yazılması onay gerektirir. Ev sahibi çıkışı iptal ederse oda açık kalır. Onaylarsa kayıt alınır ve oda kapanır. Kayıt başarısız olursa kaydetmeden çıkma kararı ayrıca sorulur.
- Raf ve PSA yuvaları, paketler ve konumdan türetilen eski kart kimlikleri için sahneye sabit kimlikler işlendi. Bir raf taşındığında veya yeniden adlandırıldığında önceki kayıttaki kart aynı yuvaya döner. Şema veya sahne düzenlenirken eski kayıtları ve paket ürünlerinin kimliklerini de dene.
- Geç katılan ve yeniden bağlanan misafir güncel nesne durumunu ve ardından yeni işlemleri alır. Elde, rafta, uçuşta veya açılmakta olan nesnelerin sahipliği eşleşmeli. Başarım servisindeki hata ya da bekleme odanın Steam bağlantı güncellemelerini durdurmamalı.

## Kodda nereden başlanır?

| Değişiklik | Giriş noktaları |
| --- | --- |
| Oda, lobi, karakter ve ses | `Assets/Scripts/Core/CoopSession.cs`, `Assets/Scripts/UI/CoopLobbyPanel.cs`, `Assets/Scripts/UI/CoopTeamPanel.cs`, `Assets/Scripts/Coop/`, `Assets/SteamIntegration/SteamCoopRooms.cs` ve `SteamCoopVoice.cs` |
| Kart, paket, beceri, kayıt ve geç katılım | `Assets/Scripts/Cards/CoopShopCards.cs` ve aynı dizindeki `CoopShopPacks.cs`, `CoopShopSkills.cs`, `CoopShopCheckpoint.cs`, `CoopShopLayout.cs`, `CoopShopCatchup.cs` |
| Köpek ve başarımlar | `Assets/Scripts/Environment/ShopDogArea.cs`, `Assets/Scripts/Cards/CoopShopProgress.cs`, `Assets/Scripts/Skills/SteamSkillAchievements.cs`, `Assets/SteamIntegration/SteamSkillAchievementsProvider.cs` |

## Test yolu ve son doğrulama

- Menü, karakter görünümü ve gerçek mağazada üç bot için [arka plan test aracını](../../../../Tools/Invoke-BackgroundUnity.ps1) kullan. Botlar kart alır, raf ve PSA dolaplarına yerleştirir, paket açar ve katlar arasında dolaşır.
- Bağımsız Windows sürümünü Unity’de **Tools → Co-op QA → Build isolated Windows player** ile güncelle. Proje kökünden `./Tools/Test-CoopShop.ps1` tüm senaryoları, `./Tools/Test-CoopShop.ps1 -Cases full-shop` dört ayrı oyuncuyla tam mağaza senaryosunu çalıştırır. Ayrıntılar [test planında](../../../../Docs/CoopTestPlan.md) ve [çalıştırıcıda](../../../../Tools/Test-CoopShop.ps1) bulunur.
- **28 Kasım 2026.** Unity PlayMode 81/81 ve bağımsız Windows senaryoları 7/7 geçti. Dört oyuncu normal raf, İngilizce ve Japonca PSA, üst katta açılan Japonca paketin beş kartı, eldeki nesneler ve ortak el kapasitesinde aynı durumu gördü. 575 işlem sonrası misafir geri bağlandı. Ev sahibinin çıkışı iptal etmesi ve onaylandığında son kaydın korunması denendi. Sahnedeki 5.590 kimliğin tamamı eski karşılıklarıyla eşleşti. Kanıtlar o bilgisayarda `Library/CoopReleaseQA/playmode.xml` ve `Library/CoopShopQA/20261128-173147-a3aa2edd/` altında.
- **Açık doğrulama.** İki gerçek Steam hesabıyla farklı bağlantılardan odaya girme, mikrofon ve susturma, kişisel Steam başarım bildirimi ve yeniden bağlanma yayın öncesi provada doğrulanacak.
