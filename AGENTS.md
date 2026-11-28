# Oyuncuya görünen arayüz

- Yeni ekranlarda, HUD'da ve karakterlerin üzerindeki yazılarda oyunun ana yazı tipi olan Baloo 2 ExtraBold'u kullan. Koddan oluşturulan TextMeshPro etiketlerinde `UiMenuFont` uygula. Eksik glifler için projedeki Noto yedek yazı tiplerini kullan.
- Oyuncuya gösterilen her yeni metni `LocalizationTable.asset` dosyasına, `GameLanguage` sırasındaki 12 dilde ekle. Sayı ve değişken içeren ifadeleri çeviri içinde yer tutucularla biçimlendir. Steam kullanıcı adları ve oda kodlarını aynen göster.
- Dil değiştiğinde açık ekranın tüm yazılarını güncelle ve oyuncunun seçimini koru. Teslimden önce yeni metinlerin 12 karşılığını, gliflerini ve düğmelere sığdığını kontrol et.
