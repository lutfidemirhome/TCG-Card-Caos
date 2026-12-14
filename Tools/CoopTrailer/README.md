# TCG Card Chaos | Co-op fragmanı

Bu klasör `cpi-co-op` dalında kullanılan çekim araçlarını içerir. Oyunun dağıtım derlemesine girmez. İsimler, diyalogsuz kamera rotaları ve önceden doldurulan raflar yalnızca ayrı sessiz QA oynatıcısında çalışır. Tek bilgisayardaki oyuncuları senaryo yönetir. Bu çekim Steam üzerinden bağlantı testi sayılmaz.

## Arşivi açma

`cpi-co-op` dalında Git LFS ile saklanan üç son çıktı [Masters](Masters) altında. Dosyalar küçük metin işaretçileri olarak görünüyorsa proje kökünde `git lfs pull --include="Tools/CoopTrailer/Masters/*.mp4"` çalıştır. Ham kareler ve test oynatıcısı yerel kalır.

| Dosya | Kadraj | Süre | Kurgu |
|---|---|---|---|
| [V4-Music.mp4](Masters/V4-Music.mp4) | 1920×1080 | 60 sn | Kullanıcının beğendiği yatay müzikli kurgu |
| [V4-Mobile.mp4](Masters/V4-Mobile.mp4) | 1080×1920 | 60 sn | Aynı ses, dikey kameralar ve menü |
| [V5-Social.mp4](Masters/V5-Social.mp4) | 1080×1920 | 32 sn | Köpekle açılan sosyal medya kurgusu |

Python 3.12 ortamında `python -m pip install -r Tools/CoopTrailer/requirements.txt` ile kullanılan sürümleri kurabilirsin. Çekim gerektirmeden sesleri oluşturmak için aşağıdaki komutları proje kökünden çalıştır. Sonuçlar `Library/CoopTrailer` altına yazılır. Önceki özel miksleri korumak için yeniden çalıştırmadan önce ayrı kaydet.

```powershell
python Tools/CoopTrailer/Sound.py
python Tools/CoopTrailer/Score.py
python Tools/CoopTrailer/SocialScore.py
python Tools/CoopTrailer/SocialMix.py
python -c "import sys; sys.path.insert(0, 'Tools/CoopTrailer'); from TrailerMix import mix; mix()"
```

İlk dört komut oyun efektleri, iki müzik parçası ve V5 miksini hazırlar. Son komut V4 miksini üretir. `Audio/events` arşivi ilk çekimdeki kart seslerinin karelerini içerir. Yeni çekimlerde oluşan `sound.tsv` dosyaları önceliklidir. `displayQHD` ses kaydı yoksa önce `displayAudioV2`, ardından arşiv kullanılır.

## Mevcut kurguyu değiştirme

Proje kökünden çalıştır. Ham kareler, FFmpeg ve geçici dosyalar `Library/CoopTrailer` altında. Unity Library temizlenirse kareler de silinir.

- `Cut.py` dosyasında 60 fps zaman çizelgesi ve her planın kaynak başlangıç karesi var. V3'te tek dereceli kart yerleştirmesi var. İkinci yerleştirme için kullanılan iki saniye merdiven çıkışına ayrıldı.
- `Sound.py` müzik veya ek ses olmadan yalnızca oyunun efektleriyle 48 kHz stereo ses üretir. `fpsV3`, `packV3`, `displayAudioV2` ve `powerB2` klasörlerindeki `sound.tsv` dosyaları efekt zamanlarını içerir. Ekipçe raf yerleştirme efektleri senaryoya göre zamanlanır. `fx3-list.tsv` son kurgunun kare numaralarını verir.
- `Titles.py` İngilizce başlıkları ve zamanlarını içerir. `Deliver.py` başlıkları ve oyunun menü logosunu ekler. Yazılar değiştiğinde yalnızca bu iki dosyanın ve kontrollerin yeniden çalışması yeterli.
- Python 3.12, Pillow, NumPy, imageio-ffmpeg ve H.264 NVENC kullanan FFmpeg gerekir. PowerShell'de `$env:PYTHONPATH=[IO.Path]::GetFullPath('Library/CoopTrailer/modules')` yerel FFmpeg paketini bulur.
- Sırasıyla Cut.py, Sound.py, Titles.py, Deliver.py ve Verify.py çalıştır. Çıktılar `master3.mp4` ve `clean3-fx.mp4`. `Proof.py master3.mp4` saniyede bir kare içeren bir kontrol görseli üretir. Çıktıları otomatik yayımlamaz.

## Yeniden çekim

Çekim için bu bilgisayarda Unity 6000.6.10f1'in .NET SDK 8.0.318 kurulumu kullanıldı. `Capture.ps1` derleme ayarlarını `Library/CoopDec10/verified-assembly/runtime.rsp` veya `Library/Bee/artifacts/1900b0aPDev.dag/TCGCardCaos.rsp` dosyasından alır. Yeni makinede önce sessiz QA oynatıcısını ve derleme dosyasını üret. SDK konumunu ve RSP yolunu kontrol et.

`Capture.ps1` bu makinedeki izole QA oynatıcısının özel kopyasını ve mevcut Unity derleme yanıt dosyasını kullanır. Aktif projenin Assets dizinini değiştirmez. Özel kopya yoksa önce `$env:TEMP/TCGCoopShopQA/player` içeriğini bağlantı noktaları hariç tutarak `Library/CoopTrailer/player` dizinine kopyala. Mevcut çekimin üstüne yazmamak için her çalıştırmada farklı bir Take adı kullan. Örnek komut `./Tools/CoopTrailer/Capture.ps1 -Take packV2 -Filter pack -Height 1440`. Aşağıdaki çekimler sırayla çalıştırılır.

| -Filter | -Take | İçerik |
|---|---|---|
| upper3 | upperV3 | Üst katlar ve köpek |
| menu | wardrobeQHD | Karakter seçimi ve kişiselleştirme |
| welcome | introV3 | Gülümseme, el sallama, zıplama ve çatıya yükseliş |
| pov3 | fpsV3 | Oyuncu kamerasıyla yedi kartı toplama ve tek tek atma |
| stair3 | stairsV3 | Dört oyuncuyla basamaklardan sahanlığa çıkış |
| sync | crewV3 | Son kartlarla ekipçe rafları tamamlama |
| end2 | endV3 | Dolu mağazada yüksekten yaklaşan kamera ve kutlama |
| pack | packV3 | Paket açma ve beş kartı alma |
| display | displayQHD | Normal kartlar ve bir dereceli TCG kartı yerleştirme |
| power | powerB2 | Tek başına yetenek kullanımı |
| finish | finishQHD | Kapanış logosunun arkasındaki mağaza görüntüsü |

Merdiven ve üst kat ölçümlerinde `contact.tsv`, `level-contact.tsv` ve `summit-contact.tsv` bulunur. Sütunlar kare, oyuncu, Z, gövde kökünün Y değeri, son taban açıklığı ve düzeltmeden önceki açıklıktır. Mesafeler metre cinsindedir. Beşinci sütunda eksi değer olmamalı. Aynı isimle eski çekimin üstüne yazmak yerine farklı bir çekim adı kullanıp Cut.py ve Sound.py içindeki kaynakları güncelle.

Kayıt 2560×1440, saniyede 60 kare. Kameraya bağlı render hedefi test penceresinden bağımsız. Test sırasında menüdeki ilk ham karenin boyutu henüz oturmadığı için kurgu 21. kareden başlar.

## V4 müzikli kopya

V3 videosunu ve `fx3.wav` dosyasını koru. Yerel Python ortamında SciPy 1.15.3, pyloudnorm 0.1.1 ve future 1.0.0 da kullanılıyor. Önce `Score.py`, ardından `TrailerMix.py --picture "V3 dosyasının yolu"` ve `Verify.py master4.mp4` çalıştır. Yeni videonun görüntü akışı V3 ile aynı SHA-256 değerine sahip olmalı. Bu işlem Unity'yi başlatmaz.

Yeni müzik 30 ölçü, 120 BPM. `Library/CoopTrailer/score4/shop-theme.wav` müziği, `trailer-mix.wav` son miksi, `cues.tsv` ise ses kayıtlarının zamanlarını saklar. Oyunun orijinal kart ve menü efektleri korunur. `Library` silinmeden önce yeniden kullanılacak ham kayıtlar ayrıca saklanmalı.

### V4 dikey telefon sürümü

Yatay V4 Music dosyasını koru. Dikey sürüm aynı 60 saniyelik kurguyu ve `Library/CoopTrailer/master4.mp4` içindeki stereo AAC sesini kullanıyor. Oyun sahneleri ayrı 9:16 kamerayla çekilir. Beş kart iki sırada açılır. Karakter menüsü oyunun kendi görselleriyle tek sayfaya sığdırılır. Bu düzen sadece videoda kullanılır.

Ham çekimler yoksa proje kökünde, aşağıdaki adlar boşken sessiz QA çekimlerini sırayla çalıştır. Mevcut çekimleri korumak için yeni bir çekimde yeni adlar kullan ve `Portrait.py` dosyasındaki kaynakları güncelle.

```powershell
foreach ($pair in @('phoneIntro welcome','phoneFps pov3','phonePack pack','phoneCase display','phoneStairs stair3','phoneUpper upper3','phoneFinal end2','phoneSkills power')) {
    $take, $filter = $pair.Split(' ')
    & ./Tools/CoopTrailer/Capture.ps1 -Take $take -Filter $filter -Height 1920 -Step 1 -Portrait
    if (!$?) { throw $take }
}
```

Yatay menü kaydından `PortraitMenu.py --420` ile 300 kare üret. Başlık görselleri ve V4 müzikli kurgu hazır olduğunda aynı Python ortamında `Portrait.py` çalıştır. Betik kart ve yetenek efektlerini karşılaştırır, görüntüyü kodlar ve sesi doğrudan kopyalar. `Library/CoopTrailer/phone4.mp4` son dosya, `phone4-review.jpg` görsel kontrol tablosudur. Yalnızca kontrolleri tekrarlamak için `Portrait.py --qc` kullan.

## V5 sosyal medya kurgusu · Wasn’t me!

Bu 32 saniyelik dikey kurgu V4 Mobile ham çekimlerinden yapılır. Unity ya da Steam başlatılmaz. 150 BPM müzikte bir vuruş 24 karedir. İlk plan köpeğin 132. karesinden başlar. Logo sonrası 120–131. kareler başa döner. Merdiven çıkışı sırasında iki farklı kamera daha hareketli panellere girer.

Proje kökünden aynı Python ortamında sırasıyla `SocialCut.py`, `SocialScore.py`, `SocialMix.py` ve `SocialVideo.py` çalıştır. Yazılar, pati balonu ve kapanış kartları `SocialArt.py` dosyasında. Yalnızca görsel kontrol için `SocialVideo.py --board`, bitmiş dosyayı kontrol etmek için `SocialVideo.py --qc` kullan.

`Library/CoopTrailer/social5` içinde `dance.wav` yeni müzik, `effects.wav` efektler, `mix.wav` tam miks, `events.tsv` efekt zamanları ve `social5.mp4` son dosyadır. `SocialMix.py` kaynak oyun seslerini `fx3.wav` ile karşılaştırır, 46 sesin başlangıcını yeni karelere taşır. Karakterler, adımlar ve köpek aynı kayıtları ve perde ayarlarını kullanır. Karakter menüsü bu kurguda bulunmadığı için menü sesleri eklenmez.

## Ses kaynakları

Bu kurgu için kullanılan dış kayıtlar [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) olarak yayımlanmış. Aşağıdaki yollar [Audio](Audio) dizinine göredir. Enstrümanların kullanılan ilk üç saniyeye kadar olan bölümleri 48 kHz mono WAV olarak saklandı. Gerçek oyun efektleri `Assets/Resources/Audio` içinden okunur.

| Dosya | Kaynak |
|---|---|
| score4 içindeki enstrüman sesleri | [Versilian Community Sample Library](https://github.com/sgossner/VCSL) |
| voices4/female-woo.mp3 | [melisandepope · VOXWoo01](https://freesound.org/people/melisandepope/sounds/572603/) |
| voices4/female-cheer.mp3 | [9voltfan · Me Cheering](https://freesound.org/people/9voltfan/sounds/760496/) |
| voices4/male-yay.mp3 | [Sadiquecat · Joyful](https://freesound.org/people/Sadiquecat/sounds/801292/) |
| voices4/male-yahoo.mp3 | [Jonathan R. Holeton · Yay Yahoo Yeah](https://freesound.org/people/JonathanHoleton/sounds/719476/) |
| bark4/quasi.mp3 | [PHetish · Quasi](https://freesound.org/people/PHetish/sounds/398885/) |
| feet4/wood.mp3 | [sturmankin · Light shoes on wood](https://freesound.org/people/sturmankin/sounds/273362/) |
