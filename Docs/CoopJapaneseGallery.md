# Co-op mağazasının Japonca kartları

Üçüncü ve dördüncü katta İngilizce karşılığı bulunan 79 Japonca duvar dolabı vardır. Her dolapta on seri bulunur. 26 dolapta sıra başına üç, 26 dolapta beş, 27 dolapta on kart vardır. Toplam 4.780 tasarımın her biri mağazada bir kez bulunur.

## Çizim teslimi

79 dolabın 4.780 Japonca kart yüzü `Assets/CoopShop/JapaneseGallery/<kategori>/Art/` altındadır. Yeni bir baskı geldiğinde mevcut PNG’nin üzerine kaydet ve yanındaki `.meta` dosyasını koru. Örneğin Ateş/Elite dolabındaki カグラバク kartının ilk baskısı `fire_elite_japan/Art/fire_elite_japan_ashfang_01.png` dosyasını kullanır. Dosya adında serinin eski kimliği bulunur. Yerdeki, eldeki ve raftaki kart aynı dokuya başvurur.

Yakındaki kartlar kendi çizimlerini, uzaktaki kartlar 10 sayfalık co-op atlasını kullanır. Derleme sırasında Unity değişen yüzlerin bulunduğu atlas sayfalarını yeniden oluşturur. Editörde önizlemeyi yenilemek için **TCG Card Chaos → Diagnostics → Bake Co-op Gallery Card Atlases** komutunu kullan. Enerji dolabında 10 tür için toplam 100 yuva vardır. Kaynak koleksiyondaki diğer sekiz enerji türü masaüstündeki kart klasörlerinde bulunur.

Her kategori klasöründeki `Definitions` kart tanımlarını içerir. Kart numarası serinin dolaptaki sütununu, tanım kimliğinin sayısal son ekten önceki bölümü de seriyi belirler. Aynı klasördeki kategori tanımı, Japonca tabela dokusu, tabela malzemesi ve dolap prefabı birbirine bağlıdır. Mağaza düzeni `Assets/Scenes/CoopShop.unity` içinde düzenlenir. Hierarchy’de **Third Floor** veya **Fourth Floor → Japanese wall cabinets** grubunu aç. Üst katlardaki fiziksel kartlar aynı katın kart grubundadır. Üçüncü katta 889, dördüncü katta 884 kart bulunur. Dağılım 79 dolabın önündeki açık zemini de kapsar. **Entrance overflow** giriş katının kullanılabilir zeminine yayılmış 3.007 Japonca kartı içerir. Dolap önleri, paketler, merdiven ağzı ve oyuncuların giriş noktaları yerleştirme sırasında kontrol edilmiştir.

## Dolap listesi

| Kat | Kategori | Sıra düzeni | Kart |
| --- | --- | ---: | ---: |
| 3 | `all_energy_japan` | 10 × 10 | 100 |
| 3 | `bug_common_japan` | 10 × 10 | 100 |
| 3 | `bug_epic_japan` | 10 × 5 | 50 |
| 3 | `bug_master_art_japan` | 10 × 3 | 30 |
| 3 | `bug_rare_japan` | 10 × 3 | 30 |
| 3 | `bug_uncommon_japan` | 10 × 5 | 50 |
| 3 | `darkness_common_japan` | 10 × 10 | 100 |
| 3 | `darkness_epic_japan` | 10 × 5 | 50 |
| 3 | `darkness_prism_elite_japan` | 10 × 5 | 50 |
| 3 | `darkness_rare_japan` | 10 × 3 | 30 |
| 3 | `darkness_uncommon_japan` | 10 × 5 | 50 |
| 3 | `dragon_common_japan` | 10 × 10 | 100 |
| 3 | `dragon_master_art_japan` | 10 × 3 | 30 |
| 3 | `dragon_rare_japan` | 10 × 3 | 30 |
| 3 | `dragon_uncommon_japan` | 10 × 5 | 50 |
| 3 | `fairy_common_japan` | 10 × 10 | 100 |
| 3 | `fairy_mythic_gold_japan` | 10 × 3 | 30 |
| 3 | `fairy_rare_japan` | 10 × 3 | 30 |
| 3 | `fairy_uncommon_japan` | 10 × 5 | 50 |
| 3 | `fighting_common_japan` | 10 × 10 | 100 |
| 3 | `fighting_epic_japan` | 10 × 5 | 50 |
| 3 | `fighting_prism_elite_japan` | 10 × 5 | 50 |
| 3 | `fighting_rare_japan` | 10 × 3 | 30 |
| 3 | `fighting_uncommon_japan` | 10 × 5 | 50 |
| 3 | `fire_common_japan` | 10 × 10 | 100 |
| 3 | `fire_elite_japan` | 10 × 10 | 100 |
| 3 | `fire_rare_japan` | 10 × 3 | 30 |
| 3 | `fire_uncommon_japan` | 10 × 5 | 50 |
| 3 | `flying_common_japan` | 10 × 10 | 100 |
| 3 | `flying_mythic_gold_japan` | 10 × 3 | 30 |
| 3 | `flying_rare_japan` | 10 × 3 | 30 |
| 3 | `flying_uncommon_japan` | 10 × 5 | 50 |
| 3 | `ghost_common_japan` | 10 × 10 | 100 |
| 3 | `ghost_elite_japan` | 10 × 10 | 100 |
| 3 | `ghost_rare_japan` | 10 × 3 | 30 |
| 3 | `ghost_uncommon_japan` | 10 × 5 | 50 |
| 3 | `grass_common_japan` | 10 × 10 | 100 |
| 3 | `grass_epic_japan` | 10 × 5 | 50 |
| 3 | `grass_rare_japan` | 10 × 3 | 30 |
| 3 | `grass_uncommon_japan` | 10 × 5 | 50 |
| 4 | `ground_common_japan` | 10 × 10 | 100 |
| 4 | `ground_rare_japan` | 10 × 3 | 30 |
| 4 | `ground_uncommon_japan` | 10 × 5 | 50 |
| 4 | `ice_common_japan` | 10 × 10 | 100 |
| 4 | `ice_mythic_gold_japan` | 10 × 3 | 30 |
| 4 | `ice_rare_japan` | 10 × 3 | 30 |
| 4 | `ice_uncommon_japan` | 10 × 5 | 50 |
| 4 | `lightning_common_japan` | 10 × 10 | 100 |
| 4 | `lightning_elite_japan` | 10 × 10 | 100 |
| 4 | `lightning_prism_elite_japan` | 10 × 5 | 50 |
| 4 | `lightning_rare_japan` | 10 × 3 | 30 |
| 4 | `lightning_uncommon_japan` | 10 × 5 | 50 |
| 4 | `normal_common_japan` | 10 × 10 | 100 |
| 4 | `normal_rare_japan` | 10 × 3 | 30 |
| 4 | `normal_uncommon_japan` | 10 × 5 | 50 |
| 4 | `poison_common_japan` | 10 × 10 | 100 |
| 4 | `poison_master_art_japan` | 10 × 3 | 30 |
| 4 | `poison_rare_japan` | 10 × 3 | 30 |
| 4 | `poison_uncommon_japan` | 10 × 5 | 50 |
| 4 | `psychic_common_japan` | 10 × 10 | 100 |
| 4 | `psychic_prism_elite_japan` | 10 × 5 | 50 |
| 4 | `psychic_rare_japan` | 10 × 3 | 30 |
| 4 | `psychic_uncommon_japan` | 10 × 5 | 50 |
| 4 | `rock_common_japan` | 10 × 10 | 100 |
| 4 | `rock_mythic_gold_japan` | 10 × 3 | 30 |
| 4 | `rock_rare_japan` | 10 × 3 | 30 |
| 4 | `rock_uncommon_japan` | 10 × 5 | 50 |
| 4 | `steel_common_japan` | 10 × 10 | 100 |
| 4 | `steel_master_art_japan` | 10 × 3 | 30 |
| 4 | `steel_rare_japan` | 10 × 3 | 30 |
| 4 | `steel_uncommon_japan` | 10 × 5 | 50 |
| 4 | `trainer_ally_japan` | 10 × 10 | 100 |
| 4 | `trainer_equip_japan` | 10 × 10 | 100 |
| 4 | `trainer_gear_japan` | 10 × 10 | 100 |
| 4 | `trainer_zone_japan` | 10 × 10 | 100 |
| 4 | `water_common_japan` | 10 × 10 | 100 |
| 4 | `water_elite_japan` | 10 × 10 | 100 |
| 4 | `water_rare_japan` | 10 × 3 | 30 |
| 4 | `water_uncommon_japan` | 10 × 5 | 50 |
