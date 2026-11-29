# ServisMap — Harita ve Level Tasarımı

Bu klasör yalnızca **harita (şehir) ve level verisini** içerir. Araç kontrolü, direksiyon, kamera,
giriş ve HUD kodu yoktur; bu sistemler aşağıdaki veri ve bileşenlere bağlanır.

## Menüler

| Menü | Ne yapar |
|---|---|
| `ServisMap/Build City` | Şehri asset paketlerinden kurar → `Scenes/City.unity`, `Data/CityMap.asset` (sabit seed, her seferinde birebir aynı) |
| `ServisMap/Generate Levels` | 100 level üretir → `Levels/Level_001..100.asset`, `Levels/LevelCatalog.asset`, `Levels/LevelSummary.csv` |
| `ServisMap/Validate Levels` | 100 levelin kurallara uyduğunu kontrol eder, sorunları Console'a yazar |
| `ServisMap/Level Preview` | City sahnesinde seçili levelin rotasını, duraklarını, engellerini Gizmo ile çizer (Inspector'da Önceki/Sonraki) |
| `ServisMap/Capture Screenshots` | Proje kökündeki `Screenshots/` klasörüne önizleme görüntüleri alır |
| `ServisMap/Mobile/Limit Textures (Android+iOS 1024)` | Mobil build'de doku boyutunu 1024 ile sınırlar (bir kez çalıştırılır) |
| `ServisMap/Mobile/Experimental - Enable GPU Resident Drawer` | Deneysel, kapalı bırakıldı (bkz. Mobil uyumluluk) |

Sıra: **Build City → Generate Levels**. Şehir yeniden kurulursa levelleri de yeniden üretin.
Şehir `Generated/Chunks/*.prefab` parçalarına bölünür (her biri < 10 MB), sahne dosyası küçük kalır.
Kurulum yaklaşık 30 sn sürer ve her seferinde birebir aynı sonucu verir.

**Önemli:** City sahnesini elle düzenlemeyin; `Build City` sahneyi ve parçaları baştan yazar. Oyun objelerinizi
(araç, kamera, UI) kendi sahnenize koyup City'yi additive yükleyin
(`SceneManager.LoadScene("City", LoadSceneMode.Additive)`) ya da City'nin bir kopyasında çalışın.

## Şehir düzeni (1 birim = 1 m, X = doğu, Z = kuzey)

- 13×13 cadde ızgarası, 80 m aralık (x, z = −480…480). `x = 0` ve `z = 0` dört şeritli **ana bulvar**.
- ±600'de şehri çevreleyen dört şeritli **çevre yolu** (köşeleri virajlı); caddeler T kavşakla bağlanır (DUR levhalı).
  Güney kenarı **sahil yolu**: kumsal, yürüyüş yolu, banklar, büfeler; ötesi **deniz**.
- **Nehir**: kuzeydeki tepelerden gelir, şehri `x ≈ −280` boyunca rıhtımlı bir kanal olarak ikiye böler, güneyde denize
  dökülür. Tüm caddeler ve çevre yolu **köprüyle** geçer (korkuluk + lamba).
- **Göller**: batı tepelerinde büyük göl, kuzeydoğuda göl; şehir içinde iki **göletli park** (biri merkezde).
- Konut bloklarında tek şeritli **ara sokaklar** (caddeye T veya dört yollu kavşakla bağlanır).
- 169 kavşakta trafik ışığı ve yaya geçidi; kaldırımlar, sokak lambaları, çöp kutusu, yangın musluğu, bank vb.
- Bölgeler: merkezde gökdelenler ve **İş Merkezi Plaza**; müstakil ev ve apartman mahalleleri; çarşılar;
  kuzeydoğuda sanayi (**Fabrika 1**, **Fabrika 2**); **Okul 1–4**; **Hastane**; **AVM**; **Stadyum**;
  sahilde **Kongre Merkezi**, **Fuar Alanı**, **Düğün Salonu**, **Otobüs Garajı** (başlangıç/bitiş); parklar.
- Çevre yolunun dışında ağaçlı tepeler.

## Mobil uyumluluk

- **Su**: Idyllic su normal dokusuyla basit URP/Lit saydam materyal (`Data/Water.mat`). Derinlik dokusu istemez,
  mobil URP profiliyle çalışır. `WaterSurface` bileşeni dokuyu yavaşça kaydırır.
- **Çizim**: URP SRP Batcher (açık). Şehir objelerinde static batching bilerek kullanılmıyor; 70 bin objelik
  bir şehirde build'de dev birleşik meshler üretip mobil belleği şişirir. Android/iOS için static batching kapalı.
  GPU Resident Drawer denendi ama bu Unity sürümünde Editor'da donmaya yol açtığı için kapalı bırakıldı
  (menüde deneysel olarak duruyor).
- **Mesafe bazlı gizleme**: City kökündeki `CityPerformance` ana kameraya uygulanır. Küçük eşyalar (`CityDetail`
  katmanı) 180 m'de, ağaçlar (`CityVegetation`) 450 m'de kaybolur; kamera uzak düzlemi 1400 m, sis buna göre ayarlanır.
  Düşük cihazlar için değerleri Inspector'dan düşürün. Kamerayı kendiniz yönetiyorsanız `applyToMainCamera`'yı
  kapatıp `Apply(camera)` çağırın.
- **Dokular**: Android/iOS build'inde en fazla 1024 (Idyllic'in 4K dokuları). PC görüntüsü değişmez.
- Yol/kaldırım parçaları uzun tutuldu (obje sayısı yarıya indi), arazi gölge düşürmez.
- Hedef: orta seviye ve üstü telefonlar. Çok düşük cihazlar için `CityPerformance` mesafeleri ve
  `Mobile_RPAsset` render scale (0.8) düşürülebilir.

Sahnedeki önemli yerler `City/Places` altında `CityPlace` bileşeniyle işaretlidir; her birinin `Curb` child'ı
aracın duracağı noktadır (kaldırım sağda kalacak yönde). Aynı bilgi `CityMapData.places` içinde de var.

## Veri: `LevelData` (ScriptableObject)

| Alan | Açıklama |
|---|---|
| `levelNumber`, `displayName`, `description` | 1–100, Türkçe ad/açıklama |
| `mode` | `SchoolService` (okul servisi), `StaffService` (personel servisi), `Organization` (her 10. level) |
| `direction` | `Outbound` (evlerden hedefe), `Return` (hedeften evlere) |
| `eventKind` | Organizasyon için: `Match`, `Concert`, `Wedding`, `Congress`, `Fair` |
| `start`, `destination` | `RoutePoint`: `label`, `position`, `yaw` (aracın bakış yönü, derece) |
| `stops` | Sıralı `StopInfo` listesi: `label`, `position`, `yaw`, `passengers`, `radius`, `dwellSeconds` |
| `timeLimitSeconds` | Süre limiti = `idealDriveSeconds × timeSlackFactor + Σ dwellSeconds` |
| `idealDriveSeconds`, `timeSlackFactor`, `routeLengthMeters` | Süre hesabının girdileri (pay 1.75x → 1.13x) |
| `routePath` | Önerilen rota, yol merkez çizgisi noktaları (navigasyon oku / minimap için) |
| `obstacles` | `ObstacleInfo`: `type`, `position`, `yaw` (yol yönü), `size` (x = enine, y = boyuna, m) |
| `traffic` | `Low`, `Medium`, `High`, `RushHour` |
| `weather` | `Clear`, `Rain`, `HeavyRain` |
| `timeOfDay` | `Morning`, `Noon`, `Evening`, `Night` |
| `difficulty01` | 0–1 zorluk göstergesi |

Gidişte yolcular duraklarda **biner**, dönüşte **iner**. Tüm konumlar City.unity dünya koordinatlarıdır.

### Zorluk eğrisi (t = (L−1)/99)

- Durak sayısı 2 → 12. Hedef yer (okul / iş yeri / etkinlik mekânı) garajdan kuş uçuşu ~300 m → ~1100 m
  uzaklıkta seçilir. Personel servisinin hedefi personelin **iş yeridir** (Fabrika, İş Merkezi Plaza, Hastane, AVM);
  yolcular duraklardan alınıp oraya bırakılır.
- Duraklar başlangıç → varış koridoruna **yayılır** (hepsi başa yığılıp ardından uzun boş yol kalmaz; tek bir
  bacak rotanın en fazla yarısı) ve en kısa sırayla dizilir. Kavşağa 12 m'den yakın duraklar kullanılmaz.
- Rota **yönlüdür** (sağdan trafik): otobüs her durağa direğin olduğu taraftan, yani sağ şeritten yanaşır;
  gerekirse bloğu dolaşır. Garajdan ve hedef kapısından da baktığı yönde çıkar.
- **Hiçbir level 10 dakikayı geçmez** (`MaxLevelSeconds = 600`): süre aşılırsa daha yakın hedef ve daha dar
  güzergâhla yeniden denenir. Süreler yaklaşık 2–5 dk'dan (ilk levellar) 8–10 dk'ya (son levellar) çıkar.
- `ServisMap/Validate Levels` menüsü bu kuralları 100 levelde kontrol eder (süre, durak yönü, tekrar eden durak,
  boş bacak). Komut satırı: `-executeMethod ServisMap.EditorTools.LevelGenerator.GenerateAndValidateBatch`.
- Süre payı 1.75x → 1.13x; yağmur, gece ve trafik ideal süreye küçük pay ekler (adil olsun diye)
- Engel sayısı 1 → 20. Türlerin açıldığı level: çukur 1, tümsek 4, barikat 8, kasis 12, yol çalışması 18,
  kaygan zemin 30 (yeni açılan tür o levelde mutlaka çıkar)
- Engeller durak/başlangıç/varıştan ≥ 25 m, kavşak merkezlerinden ≥ 18 m, birbirinden ≥ 20 m uzakta (yer kalmazsa
  10 m); virajlarda yok. Durakları sık, kısa rotalı birkaç levelde (ör. L90) engel sayısı hedefin biraz altında kalır.
  Barikat ve yol çalışması ara sokaklarda yok (yolu tamamen kapatmasın diye).
- 25. levelde ilk yağmur, sonra olasılık artar (55+ sağanak). Personel dönüşleri 35'ten, maç/düğün 31'den sonra gece.

Ayarlar `Editor/LevelGenerator.cs` başındaki sabitlerde ve `Fill()` içinde.

## Bileşenler (oyun koduna bağlanma noktaları)

- **`LevelLoader`** — sahneye ekleyin, `catalog` atayın. `Load(int)` / `Load(LevelData)` / `Unload()`.
  `StartPoint` (aracı burada doğurun), `Stops` (sıralı), `Destination`, `Obstacles`, `Current`, `LevelLoaded` olayı.
  `obstacleVisuals` = `Data/ObstacleVisuals.asset`. `applyEnvironment` açıksa `LevelEnvironment.Apply` çalışır.
- **`StopPoint`** — trigger küre. `onVehicleEnter(StopPoint, Collider)`, `onVehicleExit`. `role` (Start/Stop/Destination),
  `order`, `passengers`, `dwellSeconds`, `completed`. Araç filtresi: `vehicleTag` (varsayılan `"Player"`).
- **`ObstacleMarker`** — trigger kutu (yerel Z = yol yönü). `onVehicleEnter/Exit`. Barikat ve yol çalışması ayrıca
  katı collider ile şeridi kapatır. Tümsek sarsıntısı, kaygan zeminde tutuş kaybı gibi etkiler araç koduna aittir.
- **`LevelEnvironment.Apply(level)`** — güneş açısı/rengi, ortam ışığı, sis (gece/yağmur).
- **`CityMapData`** — yol grafiği (`nodes`, `edges`, `RoadClass`), yerler (`places`), `FindPath(a, b, …)`, `NearestEdge(p, …)`.

Örnek:

```csharp
loader.LevelLoaded += level => {
    vehicle.transform.SetPositionAndRotation(loader.StartPoint.transform.position, loader.StartPoint.transform.rotation);
    foreach (var stop in loader.Stops) stop.onVehicleEnter.AddListener((s, c) => OnArriveStop(s));
    loader.Destination.onVehicleEnter.AddListener((s, c) => OnArriveDestination());
    timer.Begin(level.timeLimitSeconds);
};
```

## Asset paketlerinde olmayanlar

Bunlar uydurulmadı; eklenirse kolayca bağlanır:

- **İnsan / yaya / yolcu modeli yok** — yolcular yalnızca sayı olarak tutuluyor.
- **Okul, fabrika, stadyum, AVM, kongre merkezi, düğün salonu, fuar için özel bina yok.** Mevcut parçalarla
  kuruldu ve harf tabelasıyla işaretlendi: okul = uzun `Building_B`; fabrika = `Car_repair` hangarları + su deposu;
  stadyum = çimen zemin + basamaklı beton tribünler (`Wall 2` uzatılarak) + direkler; AVM = `Supermaket` + `Shop_C`;
  kongre merkezi = büyütülmüş `Bank`; düğün salonu = `Shop_C` + çiçek bahçesi; fuar = satıcı standları + pavyonlar.
- **Çukur, tümsek, kasis, kaygan zemin modeli/decal'i yok** — trigger + Gizmo olarak var; `ObstacleVisualSet` içinde
  boş prefab alanları duruyor.
- **Yağmur efekti / ıslak yol shader'ı yok** — yağmurda yalnızca ışık ve sis değişir.
- Araç olarak yalnızca `Car 1` / `Car 2` var (park etmiş araçlarda kullanıldı); otobüs/servis aracı modeli yok.
- `LowPolyRoadPack/Demo/Landscape/Houses.0xx` dokusuz gri bloklar olduğu için kullanılmadı.
