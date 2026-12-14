# Co-op test planı

Unity Editor'de ana menüden **Multiplayer → Karakter** ekranını aç. Steam bağlantısı olan oyuncu burada kendi profil adını, bir odadaysa diğer üyelerin adlarını da görür. Çevrimdışı seçim ekranında yerel oyuncu etiketi kullanılır. Karakter ve kıyafeti seç, önizlemeyi fareyle çevir ve **Kaydet** düğmesine bas.

Co-op mağazasında sağ üstteki sıralamayı L ile küçültüp aç. V ile konuşma sırasında küçük görünümde oyuncu adı ve mikrofon simgesini kontrol et. Esc → Oyuncular ekranında bir kişiyi ve tüm sesli sohbeti ayrı ayrı susturup aç. Sessiz yerel sürümde `Tools/Invoke-BackgroundUnity.ps1 -Steps shop,standings,capture,pause,click:Button_Load,capture` dört oyuncuyu, sıralamayı ve menüye erişimi doğrular. `full-shop` senaryosu kartı yerleştiren kişinin sayısını ev sahibinde, misafirlerde ve yeniden bağlanan oyuncuda karşılaştırır.

Botlu mağaza yalnızca ayrı, sessiz Windows otomasyon derlemesinde test aracı tarafından başlatılır. Normal Unity Editor ve oyuncu sürümündeki Multiplayer menüsü oda kurma, arkadaş daveti ve odaya katılma için kullanılır. İki bilgisayarlı Steam provasında her iki oyuncu da aynı test paketini kullanır.

1. Windows oyuncu sürümünde mağazayı gez, merdivenle üst kata çık ve kare sürelerini ölç.
2. Dört oyuncu aynı anda yürürken, rafa kart yerleştirirken ve paket açarken kare sürelerini karşılaştır.
3. İki oyuncunun aynı karta ve raf yuvasına erişimini dene. Normal kartları, İngilizce ve Japonca PSA/TCG kartlarını ve paketlerden çıkan kartları kapsa.
4. Oyuncu elde eşya taşırken veya paketi açarken odaya sonradan katılan kişinin gördüklerini doğrula.
5. Elinde kart, paket veya anahtar olan oyuncunun bağlantısını kesip yeniden bağla. Eşyaların sahipliğini kontrol et.
6. Sesli sohbette bir oyuncuyu ve tüm oyuncuları susturmayı, sesi yeniden açmayı ve konuşma göstergesini doğrula. Sesli son dinleme testini Steam teslimine ayır.
7. 45–60 dakikalık oturumun sonunda kaydet, tekrar yükle ve oda ilerlemesini karşılaştır.

Dört ayrı yerel oyuncuda ana ve yan becerileri sınamak için sessiz Windows test sürümünde `./Tools/Test-CoopShop.ps1 -Cases skills` çalıştır. Oyuncular sırayla dört sandığı açar, ev sahibi ve bir misafir ayrı ayrı Shift ve Space kullanır. Altı tamamlanmış rafı temsil eden test kaydıyla beş ortak puan kazanılır. Farklı oyuncular beş ana beceriyi satın alır ve kendi kısayolunun çağırdığı oyun kodundan kullanır. Beceriyi kullanan oyuncunun eli, işaretleri ve süreleri değişir. Diğer oyuncular aynı beceriyi kullanmaya hazır kalır. Ev sahibi otomatik dizmeyi kullanmadan bir misafir kartını otomatik yerleştirir.

Sesli sohbeti mikrofon veya hoparlör açmadan denemek için proje kökünde `dotnet run --project Tools/tests/voice/Voice.csproj --artifacts-path Library/VoiceTests` çalıştır. İki farklı konuşma kullanmak için komutun sonuna `-- birinci.wav ikinci.wav` ekle. Girdiler 24 kHz, 16 bit, mono PCM biçimindedir. Oyun sesi yönlendirir ve oynatma tamponunu doldurur. Test, Steam ses kodlayıcısını ve ses aygıtlarını taklit eder, her alıcıdaki örnekleri kaynakla karşılaştırır. Gerçek mikrofon ve Steam kodlayıcısı iki hesaplı son provada denenir.

Editörde Play başlangıç sahnesini `Assets/Scenes/MenuScene.unity` olarak ayarla ve mağazaya ana menüden gir. Yerel simülasyonu sessiz çalıştır ve Unity Console’u kontrol et. Test bitince Play’den çık. Mağaza yerleşimi üzerinde çalışırken `CoopShop` sahnesini düzenlemeye açık bırak. Diğer testlerden sonra `MenuScene` sahnesine dön. İki gerçek Steam hesabıyla uçtan uca testi yayından önce yap.

Windows’ta bağımsız test için `TCG_SILENT_QA` tanımlı, ayrı kayıt dizini kullanan bir QA sürümü derle. Oyunu `Tools/Start-MutedUnityQA.ps1` ile başlat. Betik oyunun Windows ses oturumunda sessizliği doğruladıktan sonra Unity’yi başlatır. Editörde de teste girmeden önce Game görünümünün sesini kapat. Bilgisayarın ana ses seviyesini koru. Sesli dinlemeyi Steam’e yükleme öncesindeki son ses testine bırak.

## 28 Kasım 2026 yerel test sonuçları

- Unity PlayMode testlerinin 37’si de geçti. Steam bağlantısını taklit eden oturum, kart, oyuncu görünümü ve ses testlerinde 180 kontrol geçti. Dört ayrı Windows oyun süreciyle aynı odaya sonradan katılım, eşzamanlı etkileşim ve kayıt yükleme de denendi.
- RTX 5060 Ti üzerinde 1280 × 720 çözünürlükte, 120 FPS sınırıyla, gerçek kamera görüntüsü çizilirken bir oyuncu ve üç botla 106 metrelik rota ölçüldü. Alt kat, merdiven ve üst katta kare sürelerinin yüzde 95’i 8,33 ms veya altındaydı. 4.043 karenin en uzunu 25,58 ms sürdü.
- 45 dakikalık bağımsız Windows oturumunda üç bot 105 normal kart yerleştirmesi, 44 PSA yerleştirmesi ve 10 paket açılışı yaptı. Yeni açılan mağazada 4.980 kart kimliği, 100 kapalı paket kimliği ve 139 dolu yuvanın kart eşleşmeleri kayıt öncesiyle birebir aynıydı. Oyun günlüğünde hata veya istisna yoktu.

### Kayıttan dönüş, kat döşemesi ve hızlı atış

- Çok Oyunculu girişini kayıtsız, yedek kayıtlı ve kayıtlı hesapla aç. Son kayıt tarihini ve devam seçimini oda kurmadan kontrol et. Yeni oyun seçilirse kaydı değiştirmek için onay iste.
- Dolu kaydı aç ve bir misafiri mağazaya sonradan al. Kimse karta dokunmadan bütün yeşil tabelaların dolap içerikleriyle eşleştiğini kontrol et.
- Üç ara döşemenin altından ve üstünden bir dolabı hedefle. Aynı katta normal ve PSA kartlarını yerleştir. Her iki tabela ipinin üzerindeki yürünebilir zeminin içinde bittiğini kontrol et.
- `guest-burst` ile 20 kartı aynı noktaya 70 ms aralıkla at. Atan misafirin kare sürelerini ve dört oyuncuda son konumları karşılaştır. `full-shop` Japon paketini açma ve ele toplama sürelerini, `skills` misafirin yetenekle kart çekmesini ayrı kaydeder.

### Yürüyüş ve kart netliği

- Üç botlu mağazada kart taşıyan karakteri düz zeminde, merdiveni çıkarken ve inerken yandan izle. Ayağın basamağa bastığı 120 ölçümün 118’inde taban ile basamak arasındaki fark 1 cm’nin altındaydı. Sıçrama ve iniş düzeltmesinden sonraki üç botlu tekrarda 138 temas ölçümünün 131 tanesi 1 cm altındaydı, ortanca fark 3 mm idi. Dört karakterin yürümesi, iki karakterin yerinde ve koşarken zıplaması ve kart dokusunu paylaşan iki kartın elde tutuş ve nişan istekleri dâhil 40 PlayMode testi geçti.
- Aynı kartı aynı mesafeden tek oyuncuda ve üç botlu odada karşılaştır. Ultra ayarında Stormreach Cliffs kartı düzeltmeden önce 128 × 256 olarak yükleniyordu. Her iki modda da yerde, elde ve rafta 512 × 1024 kaynak dokunun tam olarak yüklendiği doğrulandı.
- Direct3D 11 kullanan bağımsız Windows geliştirme sürümünde üç botla tutulan aynı kartın tam dokusu yüklendi. Oyuncu günlüğünde hata veya istisna görülmedi. Editörde bazı mağaza açılışlarında dış grafik belleği kaydıyla ilgili bir hata tekrarladı. Son üç botlu turda Console temizdi. Hatanın kaynağı henüz doğrulanmadı.

### Ortak yetenekler ve karakter hareketi

- Oda puanıyla bir yeteneği yükselt. İki oyuncunun aynı son puanı harcamayı denemesi, kaydedip yeniden açma ve oturuma sonradan katılma durumlarında herkes aynı seviyeyi görmeli. Kayıt ve yeniden bağlantı sonrasında her oyuncu kendi etkinlik ve bekleme süresini almalı.
- İki oyuncu farklı serilerden kart tutsun. Sıralama yalnızca kullananın elini düzenlemeli. Toplama, o oyuncunun seçili serisinden kartları kendi eline getirmeli. İkisi aynı anda topladığında her fiziksel kartın tek sahibi olmalı. Kullananın elinde uygun kart yoksa kendi bekleme süresi başlamamalı.
- Raf rehberi, eş kartları gösterme ve otomatik dizmenin süresini iki oyuncuda karşılaştır. Yalnızca kullanan oyuncu işaretleri görmeli ve kendi kartını otomatik yerleştirebilmeli. Yeni katılan üçüncü oyuncunun becerisi hazır olmalı. Dolap rehberinde kapalı bir duvarın arkasından yalnız kontur görünmeli.
- Oyunculardan biri hız sandığını açsın. Diğer oyuncu Shift ile yürüyüşten koşuya geçsin. İkisinin de koşma yeteneği açılmalı ve yalnızca hızlanan karakterin animasyonu değişmeli. Hareketi bıraktığında hafif nefes alma animasyonu devreye girmeli.
- Karakter seçiminde dört modelin ayakları kadraja sığmalı ve yatay sürükleme sırasında dikey eksen sabit kalmalı. Üç botlu mağazada bir oyuncuyu düz zeminde, merdivende iki yönde ve kart taşırken kayda al. Özellikle basamağın kenarındaki topuğu ve ayakkabı ucunu videodan kontrol et.

### Son yerel doğrulama

- İki ayrı üç süreçli Windows testinde oda sahibi ve konuk aynı beceriyi kendi ellerinde kullandı. Aynı dünya kartına ulaşmaya çalıştıklarında iki ele iki farklı kart verildi. Sonradan katılan oyuncu kartların sahiplerini, ortak Shift açılımını ve kalan bekleme süresini gördü. Steam oturum simülasyonunda 193 kontrol geçti.
- Üç botlu mağazada aynı karakterin adı hem 5 metreden hem 31 metreden okundu. Üç bot aynı noktada buluştuğunda üç ad ayrı satırlara geçti. Duvarın arkasındaki ismin gizlenmesi de test edildi.
- İki oyuncuyu karşılıklı yürüt. İki tarafta da temasla durduklarını, yan yana geçebildiklerini, görünüm değişince gövdenin korunduğunu ve ayrılan oyuncunun geçidi açtığını doğrula. Bot önündeki oyuncuyu veya diğer botu kesip geçmemeli. Köpek ve oyuncu iki yönde birbirinden serbestçe geçebilmeli. Üst katta yürüyen oyuncu alttaki geçidi etkilememeli. Dört ayrı yerel oyuncudaki kontrol için `upper-shop` senaryosunu çalıştır.
- Önceki merdiven çıkışı kaydında 91 ölçümün 26’sında iki ayak da basamaktan 10 cm’den fazla havadaydı. Son kayıttaki 75 ölçümde bu durum hiç görülmedi. İlk basamakta ayakkabı ucunun bir kez yaklaşık 5 cm basamağın içine girdiği görüldü.
- Unity 6.6 Windows D3D11 editöründe, doku oluşturmayı yalnızca Play modundan çıkışta durdurmak grafik belleği hatasını her seferinde önleyemedi. Son düzenlemede editör, mağaza testi boyunca dokuları tek iş parçacığında oluşturdu. Üç tekrarda Console’da hata görülmedi. Stormreach Cliffs kartı yerde, elde ve rafta tam 512 × 1024 çözünürlükte kaldı. Editör test bitiminde önceki doku ayarını geri yükledi.
- Sessiz Windows D3D11 sürümünde RTX 5060 Ti üzerinde 1280 × 720 ve 120 FPS sınırıyla aynı rotayı önce tek kişi, sonra bir kişi ve üç bot tamamladı. Üç botlu turda 106,40 metre boyunca ölçülen 4.050 karenin %99’u 8,39 ms içinde çizildi. Merdivendeki 205 karede bu değer 8,51 ms, tüm rotadaki en uzun kare 15,57 ms idi. Botsuz turda 99. yüzdelik 8,37 ms idi.
- Bağımsız Windows ses testinde üç etkin çıkışta oyuna ait ses oturumları Unity başlamadan önce sessizde ve sıfır seviyesinde doğrulandı. Gerçek ana menü müziğiyle dokuz saniye boyunca ses ayarlarını uygulama, kaydetme, duraklatma, devam etme ve müziği yeniden açma denendi. Ölçülen en yüksek örnek değeri beş aşamada da sıfır kaldı. Sonrasında normal Windows dağıtım yapılandırması ayrıca derlendi ve yalnız teste ait sessizlik ayarlarının bulunmadığı doğrulandı.
- Ana menüden tek oyunculu ve üç botlu mağazaya girilerek İngilizce ve Japonca paketlerin F ile toplanması karşılaştırıldı. Her pakette önizlemedeki beş kart aynı sırayla ele uçtu. Her dilde kaydedilen 280 ekran konumu ve hareket durumu iki modda eşleşti. Konuk testi, geciken ve iki kez gelen oda sahibi onayında kartların birer kez elde kalmasını da denetler.


## Tek oyunculu karşılaştırması ve oda kesintileri

1. Aynı dört kart ana menüden açılan tek kişilik ve üç botlu mağazalarda denendi. İki normal kartın ve İngilizce/Japonca PSA kartlarının ele gelişi, normal karta ait raf uçuşu ve iki PSA dolap uçuşu 60 Hz sabit adımla kaydedildi. Yedi hareketin her biri 25 örnek sürdü. İki mod arasındaki en büyük konum farkı ölçümün beş ondalık basamağında sıfırdı. El seçimi, atış yönü ve hızı, raftaki kart ve PSA baskısı da karşılaştırıldı.
2. Test profiline elde bir kart, normal rafta bir kart, dolapta iki PSA kartı ve bir anahtar kaydedildi. Üç botlu odanın kaydı ayrı bir dosyaya yazılıp geri yüklendi. Tek kişilik kayda dönüldüğünde yuvalar, eldeki kart, anahtar durumu ve 110 paketin sıralı içerikleri eşleşti. Kişisel kayıt dosyasının SHA-256 özeti oda ziyaretleri boyunca sabit kaldı.
3. Paket kendi yuvasını boşalttığında elde dört boş yer kalıyorsa açma isteği reddedildi. Beş yer kaldığında art arda F ve iki kez ulaşan konuk onayı ile önizlemedeki beş kart aynı sırayla ele girdi. Bozuk bir kayıtta ürünlerden biri eksikse veya hem paket hem beş kart birlikte görünüyorsa oyun geçerli yedeği yükledi.
4. Windows denetleyicisi yalnızca test oda sahibini, dört ayrı anda işlem kimliğinden doğrulayarak sonlandırdı. Paket toplanmadan önce ve oda onayından hemen sonra diskteki son kayıt alındığında aynı beş kartı içeren kapalı paket geri geldi. Otomatik kayıt beş kartı diske yazdıktan sonraki kesintide beş kart özgün kimlikleriyle yerdeydi. PSA kartı dolaba uçarken kesintide kart son kayıtlı yer durumuna döndü. Her denemede kalan üç istemci ana menüye geçti.
5. Dört bağımsız Windows oyuncusu aynı anda kart veya paket aldı. Bir oyuncunun bağlantısı 2,2 saniye kesildi. Bağlantı dönerken iki durum mesajının sırası değiştirildi ve biri tekrar verildi. Dört süreç eldeki nesneler, raf yuvaları ve açılmış Japonca paketin beş ürün kimliğinde aynı sonuca vardı.
6. İki oyuncu son iki kartı ayrı raflara yerleştirdi. Dört süreçte de sayaçlar 2/2 karta ve 2/2 dolaba ulaştı. Her oyuncu bitiş ekranını kapattıktan sonra aynı tamamlanma durumu yeniden işlenirken ekran kapalı kaldı. Bu test, gerçek sayaç ve bitiş ekranını iki raflı küçük bir test sahnesinde çalıştırır.
7. Ana menüden üç botlu mağazaya girip çıkma 12 kez tekrarlandı. Son ölçümde giriş 1,53–2,14 saniye sürdü. Menüye dönüp kullanılmayan kaynaklar bırakıldığında Unity'nin ayırdığı etkin bellek 245–247 MiB, yönetilen bellek 24–26 MiB arasında ölçüldü. Her turda bot, avatar, isim etiketi ve konuşma göstergesi temizlendi.

Unity PlayMode paketinde 71 test geçti. Tek kişilik ve üç botlu kontroller gerçek mağazayı kullanır. Çok süreçli bağlantı testleri oyunun oda protokolünü yerel bir bağlantıda çalıştırır. İki gerçek Steam hesabıyla son kontrol yayından önce yapılacak.

Tekrar çalıştırmak için Edit modunda Unity menüsünden **Tools → Co-op QA → Build isolated Windows player** komutunu seç. Proje dizininde PowerShell ile `./Tools/Test-CoopShop.ps1` çalıştır. Belirli bir senaryo için örneğin `./Tools/Test-CoopShop.ps1 -Cases pressure` kullanılabilir. Çalıştırıcı, testin Windows ses oturumunu başlangıçtan önce kapatır. Her çalıştırmanın olay kayıtları, eşitleme sonuçları ve bellek ölçümleri `Library/CoopShopQA` altında ayrı bir dizine yazılır.

## Dört katlı mağaza

- **Eski oda kaydı.** `legacy` senaryosu iki katlı mağazadan alınmış test kaydının bir kopyasını arka arkaya iki kez açar. Üç dolu yuva, yerdeki kart, Japonca paketin beş kartı ve ortak kapasite her iki açılışta da aynı olmalıdır.
- **Üst galeriler.** `upper-shop` dört ayrı yerel oyunda üçüncü ve dördüncü kata geçici test rafları kurar. Üç gözlemci kart, PSA ve kapalı paketi diğer oyuncunun tutuş noktasında görür. Bir misafir ayrıca üçüncü ve dördüncü katın gerçek Japonca duvar dolaplarına yerde bulduğu birer kartı koyar. Sonraki iki yeniden bağlantıda dört oyuncu kartların aynı yuvalarda kaldığını denetler. Bir misafir PSA rafa uçarken, kapalı paketle üst kattayken ve F ile beş kart ele gelirken ayrılır ve tekrar girer. Her oyun aynı raf ve kartları doğrular. Test rafları sahneye kaydedilmez.
- **Çizim süresi.** `render-tour` üç botlu mağazada oyun kamerasını 1280 × 720 dokuya çizer. Her örnekte GPU işleminin tamamlanmasını bekler. Katlar, merdivenler, paket açma ve kart toplama süreleri ayrı satırlarda raporlanır.
- **Uzun oturum.** `endurance` ikinci kattan üçüncü kata ve üçüncü kattan dördüncü kata çıkan sağ ve sol merdivenleri iki yönde kontrol eder. Ardından 60 dakika boyunca üç botu ve köpeği izler. Her dakika kat ziyaretleri, bot işleri, bellek ve simülasyon kare süreleri yazılır. Sonunda ev sahibi odayı kaydedip yeniden açar. Kart kimlikleri ve dolu yuvalar karşılaştırılır.

### Japonca duvar dolapları ve görünen el

- **Mağazanın bitişi.** `finish-shop` menüden üç botlu odaya girer. Dört karakter, yürünebilir rotaları hızlandırarak paketleri toplar, açar ve kartlarını dolaplara yerleştirir. Test, 9.710 açık kart ile 110 paketin 550 kartını doğru yuvalarla tek tek eşleştirir. Son karttan sonra dolapları, yerde ve ellerde kalan nesneleri, HUD sayaçlarını ve açılan bitiş panelini denetler.

- **Dolu odaya katılma ve kayıt.** `./Tools/Test-CoopShop.ps1 -Cases dense-seed,dense-join,dense-resume` komutu yaklaşık %95 dolu mağazayı gerçek kart işlemleriyle hazırlar. Ev sahibi ve bir misafir kart yerleştirirken dördüncü oyuncu katılır. Her oyuncu dolu yuvaların kimliğini ve doğru kartı taşıdığını kontrol eder. Son üç karta gelince test bütün oyunları kapatır. Dört yeni süreç kaydı açar, üç misafir son kartları koyar. Her süreç kendi HUD değerlerini denetler ve kendi bitiş ekranını kaydeder.
- **Nişangâh ve atış.** `aim-shop,throw-shop` senaryolarında E girdisi oyun kamerasındaki etkileşim koduna verilir. Üst üste kartlar, merdiven altı, dolap dibi, İngilizce ve Japonca PSA ile kapalı paket denenir. Üst kattan aşağı, korkuluğa ve dolabın alt rafına atılan üç tür nesnenin son konum ve yönleri dört süreçte karşılaştırılır. Her nesneyi bir misafir geri alır.
- **1080p merdiven ölçümü.** `./Tools/Test-CoopShop.ps1 -Cases busy-empty,busy-full -FixtureDirectory <dense-seed-koşu-klasörü>` aynı kartları, paketi ve merdiven rotasını kullanır. Dört yerel süreçten biri 1920 × 1080 oyun kamerasını çizer. İki karakter zıt yönde ilerlerken biri 15 kart taşır, üçüncü karakter paketi açıp beş kartı alır. Her senaryonun `frames-1080p.csv` dosyası ortancayı, P95, P99 ve en uzun kareyi milisaniye olarak verir. Süreye GPU çizimini beklemek de dahildir.

- **Dört katlı mağaza.** `gallery` üçüncü ve dördüncü kattaki 79 farklı Japonca raf kategorisini, her serideki kart numaralarını ve 4.780 fiziksel kartın her birinin ayrı, kullanılabilir bir tanımı olduğunu doğrular. Giriş katındaki kart yığınına katılan kartlar da bu sayıdadır.
- **Takım arkadaşının eli.** `hands` testinde gözlemci bir botun gerçek kartlarını yerden avucuna kadar izler. Temel kapasitede 11. kart reddedilir. İki ortak kapasite yükseltmesiyle 15 kart görünür ve 16. kart reddedilir. Bot bir kart attığında 14 kart elde kalır. Test, atılan kartın elden ayrılıp ilerlediğini ölçer. Bir, beş, on beş ve atıştan sonra on dört kartlık ellerin görüntülerini yazar. Tek kart, beş kart ve dolu el ayrıca iki açıdan yakından görüntülenir.
- **Karşılıklı geçiş.** `aisle` normal mağaza menüsünden üç botla başlar. Merdiveni ve iki üst galeriyi karşılıklı yürüyen iki botun bitirmesini, aralarındaki en küçük mesafeyi ve düz yolda oyuncuyla aynı hıza ulaştıklarını kontrol eder. İki üst katın dolap önlerini ayrıca görüntüler.
