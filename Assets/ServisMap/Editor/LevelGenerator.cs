using System.Collections.Generic;
using System.Linq;
using ServisMap.City;
using ServisMap.Levels;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace ServisMap.EditorTools
{
    /// <summary>
    /// 100 level üretir (Assets/ServisMap/Levels/Level_001..100.asset + LevelCatalog.asset).
    /// Şehir verisini (CityMap.asset) kullanır; önce `ServisMap/Build City` çalışmış olmalı.
    /// Sabit seed → her çalıştırmada aynı leveller.
    ///
    /// Zorluk eğrisi (t = (L-1)/99):
    ///  * Durak sayısı 2 → 12, hedef yer garajdan ~300 m → ~1100 m; duraklar güzergâh boyunca yayılır,
    ///    rota yönlüdür (her durağa sağ şeritten yanaşılır)
    ///  * Süre payı (slack) 1.75x → 1.13x  (süre = ideal sürüş * slack + durak bekleme süreleri)
    ///  * Engel sayısı 1 → 20; türler: çukur 1, tümsek 4, barikat 8, kasis 12, yol çalışması 18, kaygan zemin 30
    ///  * Trafik düşük → yoğun; 25'ten sonra yağmur; ileriki levellerde gece
    ///  * Her 10. level Organizasyon (maç, düğün, konser, kongre, fuar…)
    /// </summary>
    public static class LevelGenerator
    {
        public const int Seed = 4242;
        public const string Folder = "Assets/ServisMap/Levels";
        public const string CatalogPath = Folder + "/LevelCatalog.asset";
        public const string VisualsPath = "Assets/ServisMap/Data/ObstacleVisuals.asset";
        public const int LevelCount = 100;
        /// <summary>Hiçbir levelin süre limiti bunu aşmaz (10 dakika).</summary>
        public const float MaxLevelSeconds = 600f;

        // Engel açılma levelleri (ObstacleType sırasıyla)
        static readonly int[] Unlock = { 1, 4, 8, 12, 18, 30 };

        const float StopClearance = 25f;      // engel ↔ durak/başlangıç/varış min mesafe
        const float NodeClearance = 18f;      // engel ↔ kavşak merkezi min mesafe
        const float ObstacleSpacing = 20f;    // engel ↔ engel min mesafe

        [MenuItem("ServisMap/Generate Levels", priority = 2)]
        public static void GenerateMenu() => Generate();

        public static void Generate()
        {
            var map = AssetDatabase.LoadAssetAtPath<CityMapData>(CityBuilder.MapAssetPath);
            if (map == null || map.places.Count == 0)
            {
                Debug.LogError("[ServisMap] CityMap.asset yok. Önce 'ServisMap/Build City' çalıştırın.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/ServisMap", "Levels");
            EnsureVisuals();

            var catalog = AssetDatabase.LoadAssetAtPath<LevelCatalog>(CatalogPath);
            if (catalog == null) { catalog = ScriptableObject.CreateInstance<LevelCatalog>(); AssetDatabase.CreateAsset(catalog, CatalogPath); }
            catalog.levels.Clear();

            var report = new System.Text.StringBuilder("L;Mod;Yön;Durak;Yolcu;Rota(m);İdeal(sn);Payx;Süre(sn);Engel;Türler;Trafik;Hava;Saat\n");
            try
            {
                for (int L = 1; L <= LevelCount; L++)
                {
                    EditorUtility.DisplayProgressBar("ServisMap", "Level " + L, L / (float)LevelCount);
                    string path = $"{Folder}/Level_{L:000}.asset";
                    var data = AssetDatabase.LoadAssetAtPath<LevelData>(path);
                    if (data == null) { data = ScriptableObject.CreateInstance<LevelData>(); AssetDatabase.CreateAsset(data, path); }
                    Fill(data, L, map);
                    EditorUtility.SetDirty(data);
                    catalog.levels.Add(data);
                    report.AppendLine(string.Join(";", L, data.mode, data.direction, data.stops.Count, data.TotalPassengers,
                        data.routeLengthMeters.ToString("F0"), data.idealDriveSeconds.ToString("F0"), data.timeSlackFactor.ToString("F2"),
                        data.timeLimitSeconds.ToString("F0"), data.obstacles.Count,
                        string.Join(",", data.obstacles.Select(o => o.type.ToString()).Distinct()), data.traffic, data.weather, data.timeOfDay));
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            System.IO.File.WriteAllText(Folder + "/LevelSummary.csv", report.ToString(), new System.Text.UTF8Encoding(true));
            AssetDatabase.ImportAsset(Folder + "/LevelSummary.csv");
            Debug.Log($"[ServisMap] {LevelCount} level üretildi → {Folder} (özet: LevelSummary.csv)");
        }

        // ------------------------------------------------------------------ one level
        static void Fill(LevelData d, int L, CityMapData map)
        {
            var rng = new Random(Seed * 1000 + L);
            float t = (L - 1) / (float)(LevelCount - 1);

            d.levelNumber = L;
            d.difficulty01 = t;
            d.stops.Clear(); d.obstacles.Clear(); d.routePath.Clear();
            d.eventKind = EventKind.None;

            // --- mod & yön
            if (L % 10 == 0)
            {
                d.mode = LevelMode.Organization;
                d.direction = (L == 30 || L == 60 || L == 90) ? TripDirection.Return : TripDirection.Outbound;
                d.eventKind = EventFor(L);
            }
            else
            {
                d.mode = L % 2 == 1 ? LevelMode.SchoolService : LevelMode.StaffService;
                d.direction = ((L - 1) / 2) % 2 == 0 ? TripDirection.Outbound : TripDirection.Return;
            }

            // --- ortam
            d.weather = WeatherFor(L, rng);
            d.timeOfDay = TimeFor(d, L, rng);
            d.traffic = TrafficFor(d, L);

            // --- duraklar
            var depot = map.PlacesOf(PlaceKind.BusDepot).First();
            int stopCount = Mathf.Clamp(2 + Mathf.RoundToInt(10f * t), 2, 12);
            bool outbound = d.direction == TripDirection.Outbound;
            // garaj ↔ hedef yer arası kuş uçuşu hedef mesafe: ilk levellerde yakın, sonra şehrin öbür ucu
            float targetDist = Mathf.Lerp(300f, 1100f, Mathf.Pow(t, 0.8f));
            float spread = 1f;
            // kavşağın içinde/ağzında durulmaz
            var homes = map.PlacesOf(PlaceKind.HomeStop).Where(h => map.nodes.All(n => Flat(n.position, h.curbPoint) >= 12f)).ToList();
            int maxPerStop = d.mode == LevelMode.SchoolService ? 2 + Mathf.RoundToInt(3 * t)
                           : d.mode == LevelMode.StaffService ? 3 + Mathf.RoundToInt(4 * t) : 4 + Mathf.RoundToInt(5 * t);
            int venueSeed = rng.Next();

            // Süre sınırı MaxLevelSeconds'ı aşarsa daha yakın hedef / daha dar güzergâhla tekrar denenir
            for (int attempt = 0; attempt < 12; attempt++)
            {
            d.stops.Clear(); d.routePath.Clear();
            var venue = ChooseVenue(d, map, depot, targetDist, new Random(venueSeed));
            var startPlace = outbound ? depot : venue;
            var endPlace = outbound ? venue : depot;
            var chosen = ChooseStops(homes, startPlace.curbPoint, endPlace.curbPoint, stopCount, spread, rng);
            int capacity = 45, total = 0;
            for (int i = 0; i < chosen.Count; i++)
            {
                var h = chosen[i];
                int remainingStops = chosen.Count - i - 1;
                int pax = Mathf.Clamp(1 + rng.Next(maxPerStop), 1, Mathf.Max(1, capacity - total - remainingStops));
                total += pax;
                d.stops.Add(new StopInfo
                {
                    label = h.name + " (" + h.district + ")",
                    position = h.curbPoint, yaw = h.curbYaw, passengers = pax,
                    radius = 4.5f, dwellSeconds = 3f + 1.0f * pax,
                });
            }
            d.start = new RoutePoint { label = startPlace.name, position = startPlace.curbPoint, yaw = startPlace.curbYaw };
            d.destination = new RoutePoint { label = endPlace.name, position = endPlace.curbPoint, yaw = endPlace.curbYaw };

            // --- rota ve süre
            // her bacak yönlü: garajdan/kapıdan baktığı yöne çıkar, durağa sağ şeritten (direk tarafından) yanaşır
            var pts = new List<(Vector3 p, float yaw)> { (d.start.position, d.start.yaw) };
            pts.AddRange(d.stops.Select(s => (s.position, s.yaw)));
            pts.Add((d.destination.position, d.destination.yaw));
            float len = 0, drive = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                var seg = map.FindPath(pts[i - 1].p, pts[i - 1].yaw, pts[i].p, pts[i].yaw, out float l, out float sec, out _);
                if (d.routePath.Count > 0 && seg.Count > 0) seg.RemoveAt(0);
                d.routePath.AddRange(seg);
                len += l; drive += sec;
            }
            // yağmur/gece sürüşü biraz yavaşlatır → adil olsun diye referans süreye eklenir
            if (d.weather == Weather.Rain) drive *= 1.08f;
            if (d.weather == Weather.HeavyRain) drive *= 1.15f;
            if (d.timeOfDay == TimeOfDay.Night) drive *= 1.04f;
            drive *= 1f + 0.04f * (int)d.traffic;
            d.routeLengthMeters = len;
            d.idealDriveSeconds = drive;
            d.timeSlackFactor = Mathf.Lerp(1.75f, 1.13f, t);
            float dwell = d.stops.Sum(s => s.dwellSeconds);
            d.timeLimitSeconds = Mathf.Ceil((drive * d.timeSlackFactor + dwell) / 5f) * 5f;
            if (d.timeLimitSeconds <= MaxLevelSeconds) break;
            targetDist *= 0.88f; spread *= 0.8f;
            }
            d.timeLimitSeconds = Mathf.Min(d.timeLimitSeconds, MaxLevelSeconds);

            // --- engeller
            int obstacleCount = Mathf.Clamp(Mathf.RoundToInt(1 + 19 * Mathf.Pow(t, 1.1f)), 1, 20);
            PlaceObstacles(d, map, obstacleCount, L, rng);

            // --- metinler
            d.displayName = $"Level {L} — {ModeName(d)}";
            d.description = Describe(d);
        }

        /// <summary>
        /// Hedef yer: okul servisi → bir okul, personel servisi → fabrika/plaza/hastane/AVM (personelin iş yeri),
        /// organizasyon → etkinlik mekânı. Garaja uzaklığı zorluğa uygun olan seçilir.
        /// </summary>
        static CityPlaceInfo ChooseVenue(LevelData d, CityMapData map, CityPlaceInfo depot, float targetDist, Random rng)
        {
            List<CityPlaceInfo> cands;
            switch (d.mode)
            {
                case LevelMode.SchoolService: cands = map.PlacesOf(PlaceKind.School).ToList(); break;
                case LevelMode.StaffService:
                    cands = map.places.Where(p => p.kind == PlaceKind.Factory || p.kind == PlaceKind.Plaza || p.kind == PlaceKind.Hospital || p.kind == PlaceKind.Mall).ToList();
                    break;
                default: return map.PlacesOf(VenueKind(d.eventKind)).First();
            }
            CityPlaceInfo best = cands[0]; float bestScore = float.MaxValue;
            foreach (var c in cands)
            {
                float score = Mathf.Abs(Flat(c.curbPoint, depot.curbPoint) - targetDist) + (float)rng.NextDouble() * 250f;
                if (score < bestScore) { bestScore = score; best = c; }
            }
            return best;
        }

        /// <summary>
        /// Duraklar başlangıç → varış koridoruna yayılır (hepsi başa yığılıp sonra uzun boş yol kalmasın),
        /// sonra en kısa sırayla dizilir.
        /// </summary>
        static List<CityPlaceInfo> ChooseStops(List<CityPlaceInfo> homes, Vector3 start, Vector3 end, int count, float spread, Random rng)
        {
            var result = new List<CityPlaceInfo>();
            var used = new HashSet<string>();
            var axis = end - start; axis.y = 0;
            float D = axis.magnitude;
            var fwd = D > 1f ? axis / D : Vector3.forward;
            var side = new Vector3(fwd.z, 0, -fwd.x);
            float width = Mathf.Clamp(0.3f * D, 70f, 300f) * spread;
            float minSep = Mathf.Clamp(D / (count + 1) * 0.5f, 40f, 120f);
            for (int k = 1; k <= count; k++)
            {
                float f = k / (float)(count + 1);
                var anchor = Vector3.Lerp(start, end, f) + side * ((float)(rng.NextDouble() * 2 - 1) * width * Mathf.Sin(Mathf.PI * f));
                float bestScore = float.MaxValue; int best = -1;
                for (int i = 0; i < homes.Count; i++)
                {
                    var h = homes[i];
                    if (used.Contains(h.name)) continue;
                    if (Flat(h.curbPoint, end) < 60f || Flat(h.curbPoint, start) < 40f) continue;
                    float sep = result.Count == 0 ? float.MaxValue : result.Min(r => Flat(r.curbPoint, h.curbPoint));
                    if (sep < 40f) continue;
                    float score = Flat(h.curbPoint, anchor) + (sep < minSep ? (minSep - sep) * 3f : 0f);
                    if (score < bestScore) { bestScore = score; best = i; }
                }
                if (best < 0) break;
                result.Add(homes[best]); used.Add(homes[best].name);
            }
            // sıra: önce koridor ekseni boyunca, sonra 2-opt ile toplam mesafe kısaltılır (uçlar sabit)
            result.Sort((a, b) => Vector3.Dot(a.curbPoint - start, fwd).CompareTo(Vector3.Dot(b.curbPoint - start, fwd)));
            float Tour(List<CityPlaceInfo> r)
            {
                float s = Flat(start, r[0].curbPoint) + Flat(r[r.Count - 1].curbPoint, end);
                for (int i = 1; i < r.Count; i++) s += Flat(r[i - 1].curbPoint, r[i].curbPoint);
                return s;
            }
            if (result.Count > 2)
            {
                bool improved = true;
                while (improved)
                {
                    improved = false;
                    for (int i = 0; i < result.Count - 1; i++)
                        for (int j = i + 1; j < result.Count; j++)
                        {
                            var cand = new List<CityPlaceInfo>(result);
                            cand.Reverse(i, j - i + 1);
                            if (Tour(cand) < Tour(result) - 0.5f) { result = cand; improved = true; }
                        }
                }
            }
            return result;
        }

        static void PlaceObstacles(LevelData d, CityMapData map, int count, int L, Random rng)
        {
            var path = d.routePath;
            if (path.Count < 2) return;
            var cum = new List<float> { 0 };
            for (int i = 1; i < path.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(path[i - 1], path[i]));
            float total = cum[cum.Count - 1];

            var keepOut = new List<Vector3> { d.start.position, d.destination.position };
            keepOut.AddRange(d.stops.Select(s => s.position));

            var unlocked = new List<ObstacleType>();
            for (int k = 0; k < Unlock.Length; k++) if (L >= Unlock[k]) unlocked.Add((ObstacleType)k);

            // her türden en az bir tane (açıldığı levelde mutlaka görünsün), kalanlar ağırlıklı rastgele
            var types = new List<ObstacleType>();
            var newest = unlocked[unlocked.Count - 1];
            if (L - Unlock[(int)newest] < 6) types.Add(newest);
            while (types.Count < count) types.Add(Weighted(unlocked, d, L, rng));

            int guard = 0;
            // 1. tur normal aralıkla; yerleşemeyenler 2. turda daha sık aralıkla (durak/kavşak kuralları aynı)
            var pending = new List<ObstacleType>(types);
            for (int pass = 0; pass < 2 && pending.Count > 0; pass++)
            {
            float spacingRule = pass == 0 ? ObstacleSpacing : 10f;
            var failed = new List<ObstacleType>();
            foreach (var type in pending)
            {
                bool placed = false;
                for (int attempt = 0; attempt < 600 && guard < 40000; attempt++, guard++)
                {
                    float s = (float)rng.NextDouble() * total;
                    int i = cum.FindIndex(c => c >= s); if (i <= 0) i = 1;
                    float u = (s - cum[i - 1]) / Mathf.Max(0.001f, cum[i] - cum[i - 1]);
                    var pos = Vector3.Lerp(path[i - 1], path[i], u);
                    var dir = path[i] - path[i - 1]; dir.y = 0;
                    if (dir.sqrMagnitude < 0.01f) continue;
                    dir.Normalize();

                    if (keepOut.Any(k => Flat(k, pos) < StopClearance)) continue;
                    if (map.nodes.Any(n => Flat(n.position, pos) < NodeClearance)) continue;
                    if (d.obstacles.Any(o => Flat(o.position, pos) < spacingRule + Mathf.Max(o.size.y, 0f) * 0.5f)) continue;
                    int e = map.NearestEdge(pos, out _, out float dist);
                    if (e < 0 || dist > 1f) continue;
                    var cls = map.edges[e].roadClass;
                    if ((type == ObstacleType.Barricade || type == ObstacleType.RoadWork) && cls == RoadClass.Lane) continue;
                    if (map.edges[e].shape != null && map.edges[e].shape.Count > 0) continue; // virajda değil

                    float width = CityMapData.Width(cls);
                    float drive = width - 2.5f;               // bordürler hariç asfalt
                    float laneOff = cls == RoadClass.Lane ? 0f : cls == RoadClass.Road ? 1.25f : 3.75f;
                    var right = new Vector3(dir.z, 0, -dir.x);
                    Vector2 size; float lateral = 0;
                    switch (type)
                    {
                        case ObstacleType.Pothole: size = new Vector2(1.4f, 1.4f); lateral = laneOff + (float)(rng.NextDouble() - 0.5) * 0.8f; break;
                        case ObstacleType.SpeedBump: size = new Vector2(drive, 0.9f); break;
                        case ObstacleType.Barricade: size = new Vector2(2.6f, 1f); lateral = laneOff; break;
                        case ObstacleType.RumbleStrip: size = new Vector2(drive, 4f); break;
                        case ObstacleType.RoadWork: size = new Vector2(2.6f, 14f); lateral = laneOff; break;
                        default: size = new Vector2(drive, 12f); break;
                    }
                    // uzun engellerin uçları da kurallara uymalı
                    var p0 = pos - dir * size.y / 2; var p1 = pos + dir * size.y / 2;
                    if (keepOut.Any(k => Flat(k, p0) < StopClearance || Flat(k, p1) < StopClearance)) continue;
                    if (map.nodes.Any(n => Flat(n.position, p0) < NodeClearance || Flat(n.position, p1) < NodeClearance)) continue;

                    d.obstacles.Add(new ObstacleInfo { type = type, position = pos + right * lateral, yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, size = size });
                    placed = true;
                    break;
                }
                if (!placed) failed.Add(type);
            }
            pending = failed;
            }
            // rota sırasına göre sırala (oyuncu karşılaşma sırası)
            d.obstacles.Sort((a, b) => ArcPos(path, cum, a.position).CompareTo(ArcPos(path, cum, b.position)));
        }

        static float ArcPos(List<Vector3> path, List<float> cum, Vector3 p)
        {
            float best = float.MaxValue, arc = 0;
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1]; var ab = path[i] - a; float l2 = ab.sqrMagnitude;
                float u = l2 > 0 ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2) : 0;
                float dd = (a + ab * u - p).sqrMagnitude;
                if (dd < best) { best = dd; arc = cum[i - 1] + u * Mathf.Sqrt(l2); }
            }
            return arc;
        }

        static ObstacleType Weighted(List<ObstacleType> unlocked, LevelData d, int L, Random rng)
        {
            var w = new float[unlocked.Count]; float sum = 0;
            for (int i = 0; i < unlocked.Count; i++)
            {
                var ty = unlocked[i];
                float wi = 1f;
                if (L - Unlock[(int)ty] < 6) wi = 2f;                       // yeni açılan tür öne çıksın
                if (ty == ObstacleType.SlipperyRoad && d.weather != Weather.Clear) wi *= 2.5f;
                if (ty == ObstacleType.Pothole && L > 40) wi *= 0.7f;
                w[i] = wi; sum += wi;
            }
            double r = rng.NextDouble() * sum;
            for (int i = 0; i < w.Length; i++) { r -= w[i]; if (r <= 0) return unlocked[i]; }
            return unlocked[unlocked.Count - 1];
        }

        // ------------------------------------------------------------------ rules
        static EventKind EventFor(int L)
        {
            switch (L)
            {
                case 10: return EventKind.Match;
                case 20: return EventKind.Wedding;
                case 30: return EventKind.Concert;
                case 40: return EventKind.Congress;
                case 50: return EventKind.Fair;
                case 60: return EventKind.Match;
                case 70: return EventKind.Concert;
                case 80: return EventKind.Wedding;
                case 90: return EventKind.Congress;
                default: return EventKind.Match; // 100: büyük final derbisi
            }
        }

        static PlaceKind VenueKind(EventKind e)
        {
            switch (e)
            {
                case EventKind.Wedding: return PlaceKind.WeddingHall;
                case EventKind.Congress: return PlaceKind.CongressCenter;
                case EventKind.Fair: return PlaceKind.Fairground;
                case EventKind.Concert: return PlaceKind.CongressCenter;
                default: return PlaceKind.Stadium;
            }
        }

        static Weather WeatherFor(int L, Random rng)
        {
            if (L < 25) return Weather.Clear;
            if (L == 25) return Weather.Rain; // yağmurun tanıtıldığı level
            double p = 0.35 + 0.4 * (L - 25) / 75.0;
            if (rng.NextDouble() > p) return Weather.Clear;
            return L >= 55 && rng.NextDouble() < 0.35 ? Weather.HeavyRain : Weather.Rain;
        }

        static TimeOfDay TimeFor(LevelData d, int L, Random rng)
        {
            bool outbound = d.direction == TripDirection.Outbound;
            switch (d.mode)
            {
                case LevelMode.SchoolService:
                    return outbound ? TimeOfDay.Morning : (L < 45 ? TimeOfDay.Noon : TimeOfDay.Evening);
                case LevelMode.StaffService:
                    if (outbound) return L >= 55 && rng.NextDouble() < 0.45 ? TimeOfDay.Night : TimeOfDay.Morning; // gece vardiyası
                    return L < 35 ? TimeOfDay.Evening : TimeOfDay.Night;
                default:
                    switch (d.eventKind)
                    {
                        case EventKind.Congress: return L < 50 ? TimeOfDay.Morning : TimeOfDay.Noon;
                        case EventKind.Fair: return TimeOfDay.Noon;
                        case EventKind.Concert: return TimeOfDay.Night;
                        default: return L <= 30 ? TimeOfDay.Evening : TimeOfDay.Night; // maç, düğün
                    }
            }
        }

        static TrafficDensity TrafficFor(LevelData d, int L)
        {
            int level = L <= 12 ? 0 : L <= 40 ? 1 : L <= 75 ? 2 : 3;
            bool rush = d.timeOfDay == TimeOfDay.Morning || d.timeOfDay == TimeOfDay.Evening;
            if (rush && L > 20) level++;
            if (d.mode == LevelMode.Organization) level++;
            if (d.timeOfDay == TimeOfDay.Night) level--;
            return (TrafficDensity)Mathf.Clamp(level, 0, 3);
        }

        static string ModeName(LevelData d)
        {
            string dir = d.direction == TripDirection.Outbound ? "Gidiş" : "Dönüş";
            switch (d.mode)
            {
                case LevelMode.SchoolService: return "Okul Servisi (" + dir + ")";
                case LevelMode.StaffService: return "Personel Servisi (" + dir + ")";
                default: return "Organizasyon: " + EventName(d.eventKind) + " (" + dir + ")";
            }
        }

        static string EventName(EventKind e)
        {
            switch (e)
            {
                case EventKind.Match: return "Maç";
                case EventKind.Concert: return "Konser";
                case EventKind.Wedding: return "Düğün";
                case EventKind.Congress: return "Kongre";
                case EventKind.Fair: return "Fuar";
                default: return "";
            }
        }

        static string Describe(LevelData d)
        {
            string who = d.mode == LevelMode.SchoolService ? "öğrenci" : d.mode == LevelMode.StaffService ? "personel" : "misafir";
            int pax = d.TotalPassengers;
            string time = $"{(int)d.timeLimitSeconds / 60}:{(int)d.timeLimitSeconds % 60:00}";
            string body = d.direction == TripDirection.Outbound
                ? $"{d.start.label} çıkışlı. {d.stops.Count} duraktan toplam {pax} {who} al ve {d.destination.label} önüne bırak."
                : $"{d.start.label} önünden {pax} {who} al, {d.stops.Count} durakta evlerine bırak ve {d.destination.label}'a dön.";
            return $"{body} Süre: {time}. Engel: {d.obstacles.Count}. Trafik: {d.traffic}, hava: {d.weather}, saat: {d.timeOfDay}.";
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // ------------------------------------------------------------------ doğrulama
        [MenuItem("ServisMap/Validate Levels", priority = 3)]
        public static void ValidateMenu()
        {
            string r = Validate(out int problems);
            Debug.Log(r);
            EditorUtility.DisplayDialog("ServisMap", problems == 0 ? "100 level de kurallara uygun." : problems + " sorun bulundu, Console'a bakın.", "Tamam");
        }

        /// <summary>
        /// Tüm levelleri kontrol eder: süre ≤ 10 dk, her durağa doğru yönden (sağ şeritten) yanaşma,
        /// duraklar arası tekrar yok, rota kopuk değil, tek bir boş bacak rotanın yarısını geçmiyor.
        /// </summary>
        public static string Validate(out int problems)
        {
            var sb = new System.Text.StringBuilder();
            problems = 0;
            float worstLeg = 0; int worstLegL = 0; float maxTime = 0;
            for (int L = 1; L <= LevelCount; L++)
            {
                var d = AssetDatabase.LoadAssetAtPath<LevelData>($"{Folder}/Level_{L:000}.asset");
                if (d == null) { sb.AppendLine($"L{L}: asset yok"); problems++; continue; }
                var p = d.routePath;
                if (p.Count < 2) { sb.AppendLine($"L{L}: rota boş"); problems++; continue; }
                if (d.timeLimitSeconds > MaxLevelSeconds) { sb.AppendLine($"L{L}: süre {d.timeLimitSeconds}"); problems++; }
                maxTime = Mathf.Max(maxTime, d.timeLimitSeconds);
                if (d.stops.Select(s => s.label).Distinct().Count() != d.stops.Count) { sb.AppendLine($"L{L}: tekrar eden durak"); problems++; }

                var cum = new List<float> { 0 };
                for (int i = 1; i < p.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(p[i - 1], p[i]));
                // durakları rota üzerinde sırayla bul
                var marks = new List<float> { 0 };
                int from = 0;
                var targets = d.stops.Select(s => (s.position, s.yaw, s.label)).ToList();
                targets.Add((d.destination.position, d.destination.yaw, d.destination.label));
                foreach (var (pos, yaw, label) in targets)
                {
                    int bi = -1; float bd = float.MaxValue;
                    for (int i = Mathf.Max(1, from); i < p.Count; i++)
                    {
                        float dd = Flat(p[i], pos);
                        if (dd < bd - 0.01f) { bd = dd; bi = i; }
                        if (bd < 2.5f && dd > 30f) break; // ilk geçişte yakala
                    }
                    if (bi < 0 || bd > 6f) { sb.AppendLine($"L{L}: '{label}' rotada değil ({bd:F1} m)"); problems++; continue; }
                    var dir = p[bi] - p[bi - 1];
                    var f = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    if (dir.x * f.x + dir.z * f.z < 0) { sb.AppendLine($"L{L}: '{label}' ters yönden yanaşılıyor"); problems++; }
                    marks.Add(cum[bi]); from = bi + 1;
                }
                float total = cum[cum.Count - 1], maxLeg = 0;
                for (int i = 1; i < marks.Count; i++) maxLeg = Mathf.Max(maxLeg, marks[i] - marks[i - 1]);
                float share = maxLeg / Mathf.Max(1f, total);
                if (share > worstLeg) { worstLeg = share; worstLegL = L; }
                if (share > 0.5f && d.stops.Count >= 3) { sb.AppendLine($"L{L}: en uzun bacak rotanın %{share * 100:F0}'i"); problems++; }
            }
            sb.Insert(0, $"[ServisMap] Level doğrulama: {problems} sorun. En uzun süre {maxTime:F0} sn, en uzun tek bacak %{worstLeg * 100:F0} (L{worstLegL}).\n");
            return sb.ToString();
        }

        /// <summary>Komut satırı: -executeMethod ServisMap.EditorTools.LevelGenerator.GenerateAndValidateBatch</summary>
        public static void GenerateAndValidateBatch()
        {
            Generate();
            string r = Validate(out int problems);
            System.IO.File.WriteAllText("Temp/level_validation.txt", r);
            Debug.Log(r);
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }

        static void EnsureVisuals()
        {
            var v = AssetDatabase.LoadAssetAtPath<ObstacleVisualSet>(VisualsPath);
            if (v == null) { v = ScriptableObject.CreateInstance<ObstacleVisualSet>(); AssetDatabase.CreateAsset(v, VisualsPath); }
            const string PB = "Assets/POLYGON city pack/Prefabs/";
            v.barrier = AssetDatabase.LoadAssetAtPath<GameObject>(PB + "Props/StoneStreet prefab.prefab");
            v.warningStand = AssetDatabase.LoadAssetAtPath<GameObject>(PB + "Props/traffic_warning_stand prefab.prefab");
            v.cone = AssetDatabase.LoadAssetAtPath<GameObject>(PB + "Props/Traffic_pot prefab.prefab");
            v.barrel = AssetDatabase.LoadAssetAtPath<GameObject>(PB + "Props/traffic_obj prefab.prefab");
            v.slowSign = AssetDatabase.LoadAssetAtPath<GameObject>(PB + "traffic signs/slow sign.prefab");
            EditorUtility.SetDirty(v);
        }
    }
}
