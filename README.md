# ServisMap — Ekip Kurulumu

Mobil (Android/iOS) servis sürüş oyunu. Unity 6 / URP.
Harita ve level tasarımı: `Assets/ServisMap/` (ayrıntılar: [Assets/ServisMap/README.md](Assets/ServisMap/README.md)).

## Gerekenler

| | |
|---|---|
| Unity sürümü | **6000.6.10f1** (birebir aynı sürüm; Unity Hub → Installs → Install Editor → Archive) |
| Unity modülleri | **Android Build Support** (OpenJDK + Android SDK & NDK dahil), iOS için Mac'te **iOS Build Support** |
| Git | [git-scm.com](https://git-scm.com) (Windows: `winget install Git.Git`) |
| Disk | ~1 GB proje + ilk açılışta ~3-5 GB `Library` |

## Projeyi açma

1. Repoyu klonlayın (özel repo; erişim için davet gerekir):
   ```
   git clone https://github.com/<kullanici>/<repo>.git
   ```
2. Unity Hub → **Add → Add project from disk** → klonlanan klasör → sürüm **6000.6.10f1**.
3. İlk açılış 5–15 dk sürebilir (dokular ve shader'lar içe aktarılır). Bu normal.
4. `Assets/ServisMap/Scenes/City.unity` sahnesini açın. Harita ve 100 level hazır gelir; tekrar üretmek gerekmez.
5. Mobil test için: **File → Build Profiles → Android → Switch Platform**.
   İlk geçişte dokular mobil formata (ASTC) dönüştürülür, birkaç dakika sürer.

> Proje klasörünü **OneDrive / Dropbox / Masaüstü (OneDrive'a bağlıysa)** içine koymayın. Senkronizasyon `Library`
> klasörünü kilitler ve Git ile çakışır. Örn. `C:\Projeler\ServisMap` kullanın.

## Kim neye dokunur

| Alan | Klasör / sahne |
|---|---|
| Harita & level tasarımı | `Assets/ServisMap/` (üretici araçlar: menü **ServisMap/**) |
| Araç kontrolü, direksiyon, kamera, giriş, HUD | Kendi klasörünüz, örn. `Assets/Game/` ve kendi sahneniz |

- `City.unity` ve `Assets/ServisMap/Generated/` **üretilmiş** dosyalardır; elle düzenlemeyin (Build City üzerine yazar).
- Oyun sahnenizden haritayı yüklemek için: `SceneManager.LoadScene("City", LoadSceneMode.Additive);`
  (City'yi **File → Build Profiles → Scene List**'e ekleyin.)
- Level bağlantısı: sahneye `LevelLoader` ekleyin, `catalog = Assets/ServisMap/Levels/LevelCatalog.asset`.
  Duraklar/varış/engel olayları için `Assets/ServisMap/README.md` → "Bileşenler".
- Araç collider'ı **"Player"** tag'li olmalı (StopPoint/ObstacleMarker bunu arar; `vehicleTag` ile değiştirilebilir).

## Git ile çalışma

- Aynı sahne/prefab dosyasını iki kişi aynı anda değiştirmesin (Unity YAML birleştirmesi zordur). Herkes kendi
  sahnesinde/prefabında çalışsın.
- Commit etmeden önce Unity'de **File → Save Project**.
- `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `*.csproj`, `*.sln` `.gitignore` ile dışarıda (asla commit etmeyin).
- `.meta` dosyalarını **her zaman** asset'iyle birlikte commit edin (yoksa referanslar kopar).

## Lisans notu

`Assets/` altındaki Asset Store paketlerinin (POLYGON city pack, LowPolyRoadPack, Idyllic Fantasy Nature)
lisansı, kaynak dosyaların herkese açık yeniden dağıtımına izin vermez. **Repo özel (private) olmalı** ve yalnızca
ekip üyeleri eklenmeli. Ekip içi kullanım koşulları için her paketin Asset Store sayfasındaki lisansa bakın.
