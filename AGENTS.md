# TCG Card Chaos co-op hafızası

- Co-op geliştirmesine, testine veya durum özetine başlarken bu proje kopyasındaki [tcg-card-chaos-coop skill’ini](Docs/Skills/tcg-card-chaos-coop/SKILL.md) ve içindeki güncel durum kaydını oku.
- Her co-op eklemesi, düzeltmesi veya karar değişikliğinde aynı çalışma içinde skill’in ilgili maddesini, test sonucunu ve açık kalan doğrulamayı güncelle. Yeni sohbette buradan devam et.

# Oyuncuya görünen arayüz

- Yeni ekranlarda, HUD'da ve karakterlerin üzerindeki yazılarda oyunun ana yazı tipi olan Baloo 2 ExtraBold'u kullan. Koddan oluşturulan TextMeshPro etiketlerinde `UiMenuFont` uygula. Eksik glifler için projedeki Noto yedek yazı tiplerini kullan.
- Oyuncuya gösterilen her yeni metni `LocalizationTable.asset` dosyasına, `GameLanguage` sırasındaki 12 dilde ekle. Sayı ve değişken içeren ifadeleri çeviri içinde yer tutucularla biçimlendir. Steam kullanıcı adları ve oda kodlarını aynen göster.
- Dil değiştiğinde açık ekranın tüm yazılarını güncelle ve oyuncunun seçimini koru. Teslimden önce yeni metinlerin 12 karşılığını, gliflerini ve düğmelere sığdığını kontrol et.

# Kullanıcı diğer monitörde çalışırken

- Menü ve üç botlu mağaza kontrollerini sessiz test sürümünde `Tools/Invoke-BackgroundUnity.ps1` ile çalıştır. Araç oyun görüntüsünü kaydedebilir ve oyun içi düğmelere sanal olarak basabilir. Dört eşli otomatik testler için `Tools/Test-CoopShop.ps1` kullan.
- Masaüstündeki gerçek fareyi veya klavye odağını gerektiren bir adımda kullanıcıya haber ver. O sırada yapılabilen arka plan işlerine devam et.
