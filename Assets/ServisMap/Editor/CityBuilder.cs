using System;
using System.Collections.Generic;
using System.IO;
using ServisMap.City;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace ServisMap.EditorTools
{
    /// <summary>
    /// Şehir haritasını kullanıcının asset paketlerinden prosedürel (ama sabit seed ile her seferinde
    /// birebir aynı) kurar ve Assets/ServisMap/Scenes/City.unity olarak kaydeder.
    ///
    /// Düzen (X = doğu, Z = kuzey, 1 birim = 1 m):
    ///  * 13x13 cadde ızgarası, 80 m aralık (x,z = -480..480). x=0 ve z=0 hatları 4 şeritli ana bulvar.
    ///  * ±600'de şehri çevreleyen 4 şeritli çevre yolu (köşelerde viraj), caddeler T kavşakla bağlanır.
    ///  * Konut bloklarında ara sokaklar (tek şerit) — caddeye T veya dört yollu kavşakla bağlanır.
    ///  * Batıda kuzeyden güneye akan nehir (x≈-280); caddeler köprüyle geçer, nehir güneyde denize dökülür.
    ///  * Güneyde kumsal ve deniz, tepelerde iki göl, parklarda göletler.
    ///  * 14x14 blok: merkez gökdelenler, apartman/müstakil ev mahalleleri, ticari, sanayi (kuzeydoğu),
    ///    okullar, hastane, AVM, plaza, stadyum, kongre merkezi, fuar, düğün salonu, otobüs garajı, parklar.
    ///  * Çevre yolunun dışında tepeler ve orman.
    /// Mobil için: uzun yol/kaldırım parçaları, katman bazlı uzak-mesafe gizleme (CityPerformance),
    /// static batching yerine GPU Resident Drawer (ServisMap/Mobile/Configure URP) ve sahnenin prefab
    /// parçalarına (Generated/Chunks) bölünmesi.
    /// </summary>
    public static class CityBuilder
    {
        public const int Seed = 1923;
        public const string ScenePath = "Assets/ServisMap/Scenes/City.unity";
        public const string MapAssetPath = "Assets/ServisMap/Data/CityMap.asset";
        public const string TerrainAssetPath = "Assets/ServisMap/Data/CityTerrain.asset";
        public const string GeneratedFolder = "Assets/ServisMap/Generated";
        public const string ChunkFolder = GeneratedFolder + "/Chunks";
        public const string WaterMeshPath = GeneratedFolder + "/WaterMeshes.asset";
        public const string WaterMaterialPath = "Assets/ServisMap/Data/Water.mat";
        public const string DetailLayer = "CityDetail";
        public const string VegetationLayer = "CityVegetation";

        const float S = 80f;          // blok aralığı
        const int K = 6;              // iç hatlar: -K..K
        const int MinI = -7, MaxI = 6; // blok indeksleri (bantlar dahil)
        const float R = 600f;         // çevre yolu ekseni
        const float WaterY = -1.2f;   // deniz/nehir/göl su yüzeyi
        const float RiverX = -280f;   // nehrin şehir içindeki ekseni (i=-4 blok sütununun ortası)
        const float ChunkSize = 300f; // prefab parça boyu
        const float CurveR = 26.25f;  // Freeway Curve 1 eksen yarıçapı
        const float SW = 3f;          // kaldırım genişliği
        const float LaneOffset = 41.25f; // ara sokağın blok içindeki konumu (2.5 m modülüne oturur)

        const string RP = "Assets/BrokenVector/LowPolyRoadPack/Prefabs/";
        const string PB = "Assets/POLYGON city pack/Prefabs/";
        const string NP = "Assets/Idyllic Fantasy Nature/Prefabs/";

        // Blok haritası: satırlar kuzeyden (j=6) güneye (j=-7), sütunlar batıdan (i=-7) doğuya (i=6).
        // F orman, H müstakil ev, A apartman, D merkez/gökdelen, C ticari, P park, Q göletli park, R nehir,
        // S okul, I sanayi, 1/2 fabrika, G otobüs garajı, O hastane, M AVM, L plaza, T stadyum, K kongre,
        // W düğün, U fuar. Kenar satır/sütunlar (j=6, j=-7, i=-7, i=6) çevre yoluna komşu 120 m'lik bantlardır.
        static readonly string[] DistrictMap =
        {
            "FHHRSPTPHA1IIF", // j= 6  (kuzey bandı)
            "HHHRHAAAAACIII", // j= 5
            "HHHRHAAAAACIII", // j= 4
            "HHQRAADDAAACII", // j= 3
            "HHHRADDLDAAACA", // j= 2
            "HHHRCDDDDCAAAS", // j= 1
            "HPHRCDDDDCAHHC", // j= 0
            "PHHRADDQDCAHHC", // j=-1
            "HHHRAADDAAPHHM", // j=-2
            "SHARPACAAAAHHO", // j=-3
            "HHHRAAACAHHPHI", // j=-4
            "HHHRHAAAAHHHH2", // j=-5
            "HHHRHHPHHHHHHH", // j=-6
            "FHSRPUKPWPHGHF", // j=-7  (güney bandı, sahil)
        };

        // Göller (merkez, yarıçaplar) — şehir dışında; göletli parklar 'Q' bloklarının ortasında
        static readonly (Vector2 c, Vector2 r)[] OuterLakes = { (new Vector2(-840f, 160f), new Vector2(115f, 80f)), (new Vector2(820f, 830f), new Vector2(95f, 70f)) };

        // Nehir: kuzeydeki tepelerden şehre (x=RiverX), oradan güneydeki denize. (nokta, kanal yarı genişliği, kıyı eğimi)
        static readonly (Vector2 p, float half, float bank)[] River =
        {
            (new Vector2(-170f, 1800f), 16f, 30f), (new Vector2(-230f, 1450f), 18f, 28f), (new Vector2(-330f, 1150f), 20f, 24f),
            (new Vector2(-250f, 900f), 23f, 18f), (new Vector2(-280f, 700f), 26f, 8f), (new Vector2(RiverX, 640f), 27f, 6f),
            (new Vector2(RiverX, -640f), 27f, 6f), (new Vector2(RiverX, -760f), 30f, 8f),
        };

        static float CoastZ(float x) => -655f + 18f * (Mathf.PerlinNoise(x * 0.004f + 3.1f, 0.5f) - 0.5f) * 2f;

        // ---------------------------------------------------------------- state
        static Transform tRoot, tRoads, tWalks, tBuild, tProps, tVeg, tPlaces, tMarks;
        static CityMapData map;
        static readonly Dictionary<GameObject, Bounds> boundsCache = new Dictionary<GameObject, Bounds>();
        static readonly Dictionary<string, GameObject> prefabCache = new Dictionary<string, GameObject>();
        static readonly Dictionary<long, int> nodeIndex = new Dictionary<long, int>();
        static float roadY = 0.13f;
        static int placeCounter;
        static readonly List<string> missing = new List<string>();

        // ---------------------------------------------------------------- menu
        [MenuItem("ServisMap/Build City", priority = 1)]
        public static void BuildMenu()
        {
            var active = EditorSceneManager.GetActiveScene();
            if (active.isDirty && !string.IsNullOrEmpty(active.path))
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void Build()
        {
            var t0 = DateTime.Now;
            boundsCache.Clear(); prefabCache.Clear(); nodeIndex.Clear(); missing.Clear(); laneJs.Clear(); placeCounter = 0; schoolCounter = 0;
            EnsureFolder("Assets/ServisMap/Scenes"); EnsureFolder("Assets/ServisMap/Data"); EnsureFolder(ChunkFolder);
            EnsureLayers();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // eski parça prefablarını sil (deterministik yeniden üretim)
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { ChunkFolder })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(g));
            tRoot = new GameObject("City").transform;
            tRoads = Child(tRoot, "Roads"); tWalks = Child(tRoot, "Sidewalks"); tBuild = Child(tRoot, "Buildings");
            tProps = Child(tRoot, "StreetProps"); tVeg = Child(tRoot, "Vegetation"); tPlaces = Child(tRoot, "Places");
            tMarks = Child(tRoot, "RoadMarkings");

            map = AssetDatabase.LoadAssetAtPath<CityMapData>(MapAssetPath);
            if (map == null) { map = ScriptableObject.CreateInstance<CityMapData>(); AssetDatabase.CreateAsset(map, MapAssetPath); }
            map.seed = Seed; map.halfExtent = R; map.nodes.Clear(); map.edges.Clear(); map.places.Clear();

            try
            {
                EditorUtility.DisplayProgressBar("ServisMap", "Arazi", 0.05f);
                BuildEnvironment();
                BuildTerrain();
                EditorUtility.DisplayProgressBar("ServisMap", "Yollar", 0.15f);
                var parcels = BuildRoads();
                Physics.SyncTransforms();
                MeasureRoadSurface();
                BuildIntersectionFurniture();
                EditorUtility.DisplayProgressBar("ServisMap", "Mahalleler", 0.35f);
                for (int p = 0; p < parcels.Count; p++)
                {
                    if (p % 10 == 0) EditorUtility.DisplayProgressBar("ServisMap", "Mahalleler " + p + "/" + parcels.Count, 0.35f + 0.5f * p / parcels.Count);
                    BuildParcel(parcels[p]);
                }
                BuildBridges();
                EditorUtility.DisplayProgressBar("ServisMap", "Doğa ve su", 0.88f);
                BuildOutskirts();
                BuildBeach();
                BuildWater();
                int total = CountChildren(tRoot);
                MarkStatic(tRoot);
                EditorUtility.DisplayProgressBar("ServisMap", "Prefab parçaları kaydediliyor", 0.93f);
                int chunks = SaveChunks();
                tRoot.gameObject.AddComponent<CityPerformance>();
                EditorUtility.SetDirty(map);
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene, ScenePath);
                Debug.Log($"[ServisMap] Şehir kuruldu: {ScenePath} — {total} obje ({chunks} prefab parçası), {map.nodes.Count} düğüm, {map.edges.Count} yol, {map.places.Count} yer, {(DateTime.Now - t0).TotalSeconds:F0} sn." +
                          (missing.Count > 0 ? " Eksik prefablar: " + string.Join(", ", missing) : ""));
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        // ================================================================ environment
        static void BuildEnvironment()
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.25f; sun.shadows = LightShadows.Soft;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
            // Prosedürel gökyüzü; zemin rengi sis rengine yakın (ufuk altında koyu gri görünmesin)
            const string skyPath = "Assets/ServisMap/Data/CitySky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null)
            {
                var sh = Shader.Find("Skybox/Procedural");
                if (sh != null) { sky = new Material(sh); AssetDatabase.CreateAsset(sky, skyPath); }
            }
            if (sky != null)
            {
                sky.SetColor("_GroundColor", new Color(0.62f, 0.67f, 0.66f));
                sky.SetFloat("_AtmosphereThickness", 0.85f);
                sky.SetFloat("_Exposure", 1.25f);
                RenderSettings.skybox = sky;
            }
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 500f; RenderSettings.fogEndDistance = 2600f;
            RenderSettings.fogColor = new Color(0.74f, 0.80f, 0.86f);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>(); cam.farClipPlane = 3000f; cam.nearClipPlane = 0.3f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(0, 500, -900); camGo.transform.LookAt(new Vector3(0, 0, -60));
        }

        // ---------------------------------------------------------------- arazi yüksekliği (dünya Y)
        const float TerrainSize = 3600f, TerrainBase = 12f, TerrainMaxH = 150f, CityGround = -0.06f;
        static float hillOx, hillOz;

        static float DistToRiver(float x, float z, out float half, out float bank)
        {
            float best = float.MaxValue; half = River[0].half; bank = River[0].bank;
            var p = new Vector2(x, z);
            for (int i = 1; i < River.Length; i++)
            {
                Vector2 a = River[i - 1].p, b = River[i].p, ab = b - a;
                float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                float d = (a + ab * u - p).magnitude;
                if (d < best) { best = d; half = Mathf.Lerp(River[i - 1].half, River[i].half, u); bank = Mathf.Lerp(River[i - 1].bank, River[i].bank, u); }
            }
            return best;
        }

        static IEnumerable<(Vector2 c, Vector2 r)> AllLakes()
        {
            foreach (var l in OuterLakes) yield return l;
            for (int i = MinI; i <= MaxI; i++)
                for (int j = MinI; j <= MaxI; j++)
                    if (District(i, j) == 'Q') yield return (new Vector2(S * i + S / 2, S * j + S / 2), new Vector2(17f, 12f));
        }

        static float GroundHeight(float x, float z)
        {
            float d = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float n = Mathf.PerlinNoise(hillOx + x * 0.004f, hillOz + z * 0.004f) * 0.7f + Mathf.PerlinNoise(hillOx + x * 0.015f, hillOz + z * 0.015f) * 0.3f;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(660f, 950f, d));
            float far = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1000f, 1750f, d));
            float y = CityGround + k * (8f + 30f * n) + far * 60f * n;
            // güney: tepe yok, kumsal ve deniz
            y = Mathf.Lerp(CityGround, y, Mathf.InverseLerp(-640f, -520f, z));
            float coast = CoastZ(x);
            if (z < -R - 6f)
            {
                if (z > coast) y = Mathf.Lerp(WaterY - 0.25f, CityGround, Mathf.InverseLerp(coast, -R - 6f, z));
                else y = Mathf.Lerp(WaterY - 0.25f, -9f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(coast, coast - 90f, z)));
            }
            // nehir vadisi
            float dr = DistToRiver(x, z, out float half, out float bank);
            if (dr < half + bank)
                y = Mathf.Lerp(-3.6f, y, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half - 3f, half + bank, dr)));
            // göller: kase şeklinde çukur, kenardan dışarı %25 eğimle mevcut araziye bağlanır
            foreach (var (c, r) in lakes)
            {
                float e = new Vector2((x - c.x) / r.x, (z - c.y) / r.y).magnitude / LakeWobble(c, Mathf.Atan2(z - c.y, x - c.x));
                if (e > 3f) continue;
                float target = e < 1f ? Mathf.Lerp(-3.2f, CityGround, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.78f, 1f, e)))
                                      : CityGround + (e - 1f) * r.x * 0.25f;
                y = Mathf.Min(y, target);
            }
            return y;
        }

        static List<(Vector2 c, Vector2 r)> lakes = new List<(Vector2, Vector2)>();

        /// <summary>Göl kıyısını doğal göstermek için açıya bağlı yarıçap çarpanı (0.85..1.15).</summary>
        static float LakeWobble(Vector2 c, float angle)
        {
            float s = c.x * 0.013f + c.y * 0.007f;
            return 1f + 0.08f * Mathf.Sin(angle * 3f + s) + 0.05f * Mathf.Sin(angle * 5f + s * 2.3f) + 0.03f * Mathf.Sin(angle * 9f + s * 0.7f);
        }

        static bool IsWater(float x, float z) => GroundHeight(x, z) < WaterY + 0.15f;

        static void BuildTerrain()
        {
            const float size = TerrainSize; const int res = 2049;
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainAssetPath);
            if (data == null) { data = new TerrainData(); AssetDatabase.CreateAsset(data, TerrainAssetPath); }
            data.heightmapResolution = res;
            data.size = new Vector3(size, TerrainMaxH, size);
            data.alphamapResolution = 1024;
            data.baseMapResolution = 512;

            var rng = new Random(Seed);
            hillOx = (float)rng.NextDouble() * 100f; hillOz = (float)rng.NextDouble() * 100f;
            lakes = new List<(Vector2, Vector2)>(AllLakes());
            var heights = new float[res, res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float wx = -size / 2 + x * size / (res - 1), wz = -size / 2 + z * size / (res - 1);
                    heights[z, x] = Mathf.Clamp01((GroundHeight(wx, wz) + TerrainBase) / TerrainMaxH);
                }
            data.SetHeights(0, 0, heights);

            // Kullanıcının terrain layer dokuları; renk tonu için ServisMap/Data altında kopyaları kullanılır
            var layers = new List<TerrainLayer>();
            var tints = new Dictionary<string, Color> { { "Grass_Layer", new Color(0.78f, 0.9f, 0.62f) }, { "Sand_Layer", new Color(1f, 0.97f, 0.9f) }, { "Forest_Layer", new Color(0.8f, 0.92f, 0.7f) } };
            foreach (var kv in tints)
            {
                var guids = AssetDatabase.FindAssets(kv.Key + " t:TerrainLayer");
                if (guids.Length == 0) { missing.Add(kv.Key); continue; }
                var src = AssetDatabase.LoadAssetAtPath<TerrainLayer>(AssetDatabase.GUIDToAssetPath(guids[0]));
                string path = "Assets/ServisMap/Data/City_" + kv.Key + ".terrainlayer";
                var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (tl == null) { tl = new TerrainLayer(); AssetDatabase.CreateAsset(tl, path); }
                tl.diffuseTexture = src.diffuseTexture; tl.normalMapTexture = src.normalMapTexture; tl.maskMapTexture = src.maskMapTexture;
                tl.tileSize = src.tileSize; tl.tileOffset = src.tileOffset; tl.normalScale = src.normalScale;
                tl.metallic = src.metallic; tl.smoothness = src.smoothness;
                tl.diffuseRemapMin = Vector4.zero; tl.diffuseRemapMax = new Vector4(kv.Value.r, kv.Value.g, kv.Value.b, 1);
                EditorUtility.SetDirty(tl);
                layers.Add(tl);
            }
            data.terrainLayers = layers.ToArray();
            int ar = data.alphamapResolution, L = layers.Count;
            if (L > 0)
            {
                var alpha = new float[ar, ar, L];
                for (int z = 0; z < ar; z++)
                    for (int x = 0; x < ar; x++)
                    {
                        float wx = -size / 2 + (x + 0.5f) * size / ar, wz = -size / 2 + (z + 0.5f) * size / ar;
                        float d = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz));
                        if (L < 3) { alpha[z, x, 0] = 1f; continue; }
                        // su kenarları, göl/nehir yatakları ve kumsal: kum
                        float gy = GroundHeight(wx, wz);
                        float sand = Mathf.Max(Mathf.InverseLerp(CityGround - 0.05f, CityGround - 0.6f, gy), wz < -R - 8f ? 1f : 0f);
                        // şehir dışı: çimen + orman zemini karışımı
                        float m = d < 620f ? 0f : Mathf.Clamp01(Mathf.PerlinNoise(wx * 0.01f + 50f, wz * 0.01f + 50f) * 1.4f - 0.3f) * Mathf.InverseLerp(620f, 760f, d);
                        m *= 1f - sand;
                        alpha[z, x, 1] = sand; alpha[z, x, 2] = m; alpha[z, x, 0] = Mathf.Max(0f, 1f - sand - m);
                    }
                data.SetAlphamaps(0, 0, alpha);
            }
            EditorUtility.SetDirty(data);

            var tgo = Terrain.CreateTerrainGameObject(data);
            tgo.name = "Terrain";
            tgo.transform.SetParent(tRoot, false);
            tgo.transform.position = new Vector3(-size / 2, -TerrainBase, -size / 2);
            var terrain = tgo.GetComponent<Terrain>();
            terrain.drawInstanced = true; terrain.basemapDistance = 400f; terrain.heightmapPixelError = 6f;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ================================================================ road network
        class Cut { public float pos, half; public int node; }
        class LineDef { public bool vertical; public float coord; public RoadClass cls; public float from, to; public List<Cut> cuts = new List<Cut>(); }

        public class Parcel
        {
            public float x0, z0, x1, z1;
            public RoadClass?[] side = new RoadClass?[4]; // 0=S,1=E,2=N,3=W  (null = yol yok)
            public char type; public int i, j; public string name; public int part;
            public float W => x1 - x0; public float D => z1 - z0;
            public Vector3 Center => new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2);
        }

        static RoadClass LineClass(int k) => k == 0 ? RoadClass.Boulevard : RoadClass.Road;
        static float HW(RoadClass c) => CityMapData.Width(c) / 2f;

        static float BlockMin(int i) => i == MinI ? -R : S * i;
        static float BlockMax(int i) => i == MaxI ? R : S * (i + 1);

        static char District(int i, int j) => DistrictMap[MaxI - j][i - MinI];

        static RoadClass? ClassOfLine(float coord)
        {
            if (Mathf.Abs(Mathf.Abs(coord) - R) < 0.01f) return RoadClass.Ring;
            int k = Mathf.RoundToInt(coord / S);
            if (Mathf.Abs(coord - k * S) < 0.01f && Mathf.Abs(k) <= K) return LineClass(k);
            return null;
        }

        static List<Parcel> BuildRoads()
        {
            var vlines = new Dictionary<int, LineDef>(); var hlines = new Dictionary<int, LineDef>();
            for (int k = -K; k <= K; k++)
            {
                vlines[k] = new LineDef { vertical = true, coord = S * k, cls = LineClass(k), from = -R, to = R };
                hlines[k] = new LineDef { vertical = false, coord = S * k, cls = LineClass(k), from = -R, to = R };
            }
            // Çevre yolu kenarları: N (z=R, yatay), S (z=-R), E (x=R, dikey), W (x=-R)
            var ringN = new LineDef { vertical = false, coord = R, cls = RoadClass.Ring, from = -(R - CurveR), to = R - CurveR };
            var ringS = new LineDef { vertical = false, coord = -R, cls = RoadClass.Ring, from = -(R - CurveR), to = R - CurveR };
            var ringE = new LineDef { vertical = true, coord = R, cls = RoadClass.Ring, from = -(R - CurveR), to = R - CurveR };
            var ringW = new LineDef { vertical = true, coord = -R, cls = RoadClass.Ring, from = -(R - CurveR), to = R - CurveR };
            var lanes = new List<LineDef>();

            // --- iç kavşaklar
            for (int a = -K; a <= K; a++)
                for (int b = -K; b <= K; b++)
                {
                    var v = vlines[a]; var h = hlines[b];
                    int node = Node(new Vector3(v.coord, 0, h.coord), NodeKind.Intersection, true);
                    v.cuts.Add(new Cut { pos = h.coord, half = HW(h.cls), node = node });
                    h.cuts.Add(new Cut { pos = v.coord, half = HW(v.cls), node = node });
                    var c = new Vector3(v.coord, 0, h.coord);
                    if (v.cls == RoadClass.Road && h.cls == RoadClass.Road) PlaceCentered(P(RP + "Road Cross Road"), c, 0, tRoads);
                    else if (v.cls == RoadClass.Boulevard && h.cls == RoadClass.Boulevard) PlaceCentered(P(RP + "Freeway Cross Freeway"), c, 0, tRoads);
                    else if (v.cls == RoadClass.Boulevard) PlaceCentered(P(RP + "Freeway Cross Road"), c, 0, tRoads);
                    else PlaceCentered(P(RP + "Freeway Cross Road"), c, 90, tRoads);
                }
            // --- çevre yolu T kavşakları (kapalı taraf dışarı bakar)
            for (int k = -K; k <= K; k++)
            {
                var v = vlines[k]; var h = hlines[k];
                RingJunction(v, ringN, new Vector3(v.coord, 0, R), 90f, true);
                RingJunction(v, ringS, new Vector3(v.coord, 0, -R), 270f, false);
                RingJunction(h, ringE, new Vector3(R, 0, h.coord), 180f, true);
                RingJunction(h, ringW, new Vector3(-R, 0, h.coord), 0f, false);
            }
            // --- çevre yolu köşeleri
            float cc = R - CurveR;
            Corner(new Vector3(cc, 0, -cc), 0f, ringE, ringS, false, true);     // SE
            Corner(new Vector3(-cc, 0, -cc), 90f, ringW, ringS, false, false); // SW
            Corner(new Vector3(-cc, 0, cc), 180f, ringW, ringN, true, false);  // NW
            Corner(new Vector3(cc, 0, cc), 270f, ringE, ringN, true, true);    // NE

            // --- bloklar, ara sokaklar ve parseller
            var parcels = new List<Parcel>();
            for (int i = MinI; i <= MaxI; i++)
                for (int j = MinI; j <= MaxI; j++)
                {
                    char type = District(i, j);
                    float x0 = BlockMin(i), x1 = BlockMax(i), z0 = BlockMin(j), z1 = BlockMax(j);
                    var sides = new RoadClass?[] { ClassOfLine(z0), ClassOfLine(x1), ClassOfLine(z1), ClassOfLine(x0) };
                    var rng = BlockRng(i, j, 1);
                    bool wantLane = type == 'H' || (type == 'A' && rng.NextDouble() < 0.5);
                    bool horizontalOk = sides[1] == RoadClass.Road && sides[3] == RoadClass.Road;
                    bool verticalOk = sides[0] == RoadClass.Road && sides[2] == RoadClass.Road;
                    bool bandNS = j == MaxI || j == MinI, bandEW = i == MaxI || i == MinI;
                    if (bandNS) verticalOk = false; if (bandEW) horizontalOk = false;
                    string bname = BlockName(type, i, j);

                    if (wantLane && (horizontalOk || verticalOk))
                    {
                        bool horiz = horizontalOk && (!verticalOk || rng.NextDouble() < 0.5);
                        float lc = horiz ? (j == MaxI ? R - 58.75f : j == MinI ? -(R - 58.75f) : S * j + LaneOffset)
                                         : (i == MaxI ? R - 58.75f : i == MinI ? -(R - 58.75f) : S * i + LaneOffset);
                        var lane = new LineDef { vertical = !horiz, coord = lc, cls = RoadClass.Lane };
                        if (horiz)
                        {
                            lane.from = x0; lane.to = x1;
                            var vl = vlines[Mathf.RoundToInt(x0 / S)]; var vr = vlines[Mathf.RoundToInt(x1 / S)];
                            int n0 = LaneJunction(vl, lane, new Vector3(x0, 0, lc), 0f);
                            int n1 = LaneJunction(vr, lane, new Vector3(x1, 0, lc), 180f);
                            lane.cuts.Add(new Cut { pos = x0, half = HW(vl.cls), node = n0 });
                            lane.cuts.Add(new Cut { pos = x1, half = HW(vr.cls), node = n1 });
                            parcels.Add(MakeParcel(x0, z0, x1, lc, sides[0], sides[1], RoadClass.Lane, sides[3], type, i, j, bname, 0));
                            parcels.Add(MakeParcel(x0, lc, x1, z1, RoadClass.Lane, sides[1], sides[2], sides[3], type, i, j, bname, 1));
                        }
                        else
                        {
                            lane.from = z0; lane.to = z1;
                            var hb = hlines[Mathf.RoundToInt(z0 / S)]; var ht = hlines[Mathf.RoundToInt(z1 / S)];
                            int n0 = LaneJunction(hb, lane, new Vector3(lc, 0, z0), 270f);
                            int n1 = LaneJunction(ht, lane, new Vector3(lc, 0, z1), 90f);
                            lane.cuts.Add(new Cut { pos = z0, half = HW(hb.cls), node = n0 });
                            lane.cuts.Add(new Cut { pos = z1, half = HW(ht.cls), node = n1 });
                            parcels.Add(MakeParcel(x0, z0, lc, z1, sides[0], RoadClass.Lane, sides[2], sides[3], type, i, j, bname, 0));
                            parcels.Add(MakeParcel(lc, z0, x1, z1, sides[0], sides[1], sides[2], RoadClass.Lane, type, i, j, bname, 1));
                        }
                        lanes.Add(lane);
                    }
                    else parcels.Add(MakeParcel(x0, z0, x1, z1, sides[0], sides[1], sides[2], sides[3], type, i, j, bname, 0));
                }

            PlaceLaneJunctions();
            bridgeLines.Clear(); bridgeLines.AddRange(hlines.Values); bridgeLines.Add(ringN); bridgeLines.Add(ringS);
            // --- düz yol parçaları + grafik kenarları
            foreach (var l in vlines.Values) Strips(l);
            foreach (var l in hlines.Values) Strips(l);
            foreach (var l in new[] { ringN, ringS, ringE, ringW }) Strips(l);
            foreach (var l in lanes) Strips(l);
            return parcels;
        }

        static string BlockName(char type, int i, int j)
        {
            string q = (j >= 0 ? "Kuzey" : "Güney") + (i >= 0 ? "doğu" : "batı");
            switch (type)
            {
                case 'H': return q + " Evleri";
                case 'A': return q + " Apartmanları";
                case 'D': return "Merkez";
                case 'C': return q + " Çarşı";
                case 'I': case '1': case '2': return "Sanayi Bölgesi";
                default: return q;
            }
        }

        static Parcel MakeParcel(float x0, float z0, float x1, float z1, RoadClass? s, RoadClass? e, RoadClass? n, RoadClass? w, char type, int i, int j, string name, int part)
        {
            var p = new Parcel { type = type, i = i, j = j, name = name, part = part };
            p.side[0] = s; p.side[1] = e; p.side[2] = n; p.side[3] = w;
            // yol yarı genişliği + kaldırım (çevre yolunda kaldırım yerine 3 m yeşil şerit)
            p.x0 = x0 + (w.HasValue ? HW(w.Value) + SW : 0);
            p.x1 = x1 - (e.HasValue ? HW(e.Value) + SW : 0);
            p.z0 = z0 + (s.HasValue ? HW(s.Value) + SW : 0);
            p.z1 = z1 - (n.HasValue ? HW(n.Value) + SW : 0);
            return p;
        }

        static void RingJunction(LineDef line, LineDef ring, Vector3 c, float yaw, bool atEnd)
        {
            int node = Node(c, NodeKind.RingJunction, false);
            line.cuts.Add(new Cut { pos = atEnd ? R : -R, half = HW(RoadClass.Ring), node = node });
            ring.cuts.Add(new Cut { pos = line.coord, half = HW(line.cls), node = node });
            PlaceCentered(P(RP + (line.cls == RoadClass.Boulevard ? "Freeway Join Freeway 1" : "Freeway Join Road")), c, yaw, tRoads);
        }

        class LaneJ { public LineDef road; public Vector3 c; public int node; public List<float> yaws = new List<float>(); }
        static readonly Dictionary<int, LaneJ> laneJs = new Dictionary<int, LaneJ>();

        /// <summary>Ara sokak ucu. Aynı noktaya iki taraftan sokak gelirse dört yollu parça kullanılır.</summary>
        static int LaneJunction(LineDef road, LineDef lane, Vector3 c, float yaw)
        {
            int node = Node(c, NodeKind.LaneJunction, false);
            if (!laneJs.TryGetValue(node, out var lj))
            {
                lj = new LaneJ { road = road, c = c, node = node };
                laneJs[node] = lj;
                road.cuts.Add(new Cut { pos = lane.coord, half = HW(RoadClass.Lane), node = node });
            }
            lj.yaws.Add(yaw);
            return node;
        }

        static void PlaceLaneJunctions()
        {
            foreach (var lj in laneJs.Values)
            {
                if (lj.yaws.Count >= 2) PlaceCentered(P(RP + "Road Cross SIngleLane"), lj.c, lj.road.vertical ? 0 : 90, tRoads);
                else PlaceCentered(P(RP + "Road Join SIngleLane"), lj.c, lj.yaws[0], tRoads);
            }
        }

        static void Corner(Vector3 center, float yaw, LineDef vertRing, LineDef horRing, bool northSide, bool eastSide)
        {
            Spawn(P(RP + "Freeway Curve 1"), center, yaw, tRoads);
            float sx = eastSide ? 1 : -1, sz = northSide ? 1 : -1;
            var pv = new Vector3(center.x + sx * CurveR, 0, center.z); // dikey kenarın ucu
            var ph = new Vector3(center.x, 0, center.z + sz * CurveR); // yatay kenarın ucu
            int nv = Node(pv, NodeKind.RingCurve, false), nh = Node(ph, NodeKind.RingCurve, false);
            vertRing.cuts.Add(new Cut { pos = center.z, half = 0, node = nv });
            horRing.cuts.Add(new Cut { pos = center.x, half = 0, node = nh });
            var shape = new List<Vector3>();
            for (int s = 1; s < 8; s++)
            {
                float a = s / 8f * Mathf.PI / 2f;
                shape.Add(new Vector3(center.x + sx * CurveR * Mathf.Cos(a), 0, center.z + sz * CurveR * Mathf.Sin(a)));
            }
            map.edges.Add(new RoadEdge { a = nv, b = nh, roadClass = RoadClass.Ring, length = CurveR * Mathf.PI / 2f, shape = shape });
        }

        static void Strips(LineDef l)
        {
            l.cuts.Sort((a, b) => a.pos.CompareTo(b.pos));
            string straight2, straight1;
            switch (l.cls)
            {
                case RoadClass.Lane: straight2 = "SingleLane Straight 2"; straight1 = "SingleLane Straight 1"; break;
                case RoadClass.Road: straight2 = "Road Straight 2"; straight1 = "Road Straight 1"; break;
                default: straight2 = "Freeway Straight 2"; straight1 = "Freeway Straight 1"; break;
            }
            for (int c = 1; c < l.cuts.Count; c++)
            {
                var a = l.cuts[c - 1]; var b = l.cuts[c];
                if (a.node == b.node) continue;
                float s0 = a.pos + a.half, s1 = b.pos - b.half;
                FillStraight(l, s0, s1, P(RP + straight2), P(RP + straight1));
                map.edges.Add(new RoadEdge { a = a.node, b = b.node, roadClass = l.cls, length = b.pos - a.pos });
            }
        }

        static void FillStraight(LineDef l, float s0, float s1, GameObject p5, GameObject p25)
        {
            float len = s1 - s0;
            if (len < 0.01f) return;
            float yaw = l.vertical ? 0 : 90;
            // Mobil için az obje: 5 m'lik parça ~10 m'ye kadar uzatılır (şerit çizgileri biraz uzar)
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 10f - 0.001f));
            float seg = len / n;
            for (int k = 0; k < n; k++)
            {
                float mid = s0 + seg * (k + 0.5f);
                var c = l.vertical ? new Vector3(l.coord, 0, mid) : new Vector3(mid, 0, l.coord);
                PlaceCentered(p5, c, yaw, tRoads, new Vector3(1, 1, seg / 5f));
            }
        }

        // ================================================================ köprüler (nehri geçen caddeler)
        static readonly List<LineDef> bridgeLines = new List<LineDef>();

        static void BuildBridges()
        {
            var wall = P(PB + "Props/Wall 1 prefab"); var wb = LocalBounds(wall);
            var lamp = P(PB + "Lamps/street_lamp 1 prefab");
            var parent = Child(tProps, "Bridges");
            float bx0 = S * -4 + 3.75f, bx1 = S * -3 - 3.75f; // nehir sütunu (yol kenarından yol kenarına)
            foreach (var l in bridgeLines)
            {
                float hw = HW(l.cls);
                bool ring = l.cls == RoadClass.Ring;
                float off = hw + (ring ? 0.35f : SW - 0.3f);  // korkuluk: kaldırımın dış kenarı (çevre yolunda asfalt kenarı)
                foreach (int sgn in new[] { -1, 1 })
                {
                    float len = bx1 - bx0; int n = Mathf.CeilToInt(len / 4f); float seg = len / n;
                    for (int k = 0; k < n; k++)
                    {
                        var c = new Vector3(bx0 + seg * (k + 0.5f), 0, l.coord + sgn * off);
                        PlaceCentered(wall, c, 90, parent, new Vector3(0.45f / wb.size.x, 1f, seg / wb.size.z));
                    }
                    for (float u = 12f; u < len - 6f; u += 24f)
                        Spawn(lamp, new Vector3(bx0 + u, 0, l.coord + sgn * (off - 0.5f)), Angle(new Vector3(0, 0, sgn)), parent);
                }
            }
        }

        static int Node(Vector3 p, NodeKind kind, bool signal)
        {
            long key = ((long)Mathf.RoundToInt(p.x * 4) << 32) ^ (uint)Mathf.RoundToInt(p.z * 4);
            if (nodeIndex.TryGetValue(key, out int id)) return id;
            map.nodes.Add(new RoadNode { position = new Vector3(p.x, 0, p.z), kind = kind, signalized = signal });
            nodeIndex[key] = map.nodes.Count - 1;
            return map.nodes.Count - 1;
        }

        static void MeasureRoadSurface()
        {
            var o = new Vector3(S * 1 + 20, 50, S * 1);
            if (Physics.Raycast(o, Vector3.down, out var hit, 100f)) roadY = hit.point.y;
            for (int i = 0; i < map.nodes.Count; i++) { var n = map.nodes[i]; n.position.y = roadY; map.nodes[i] = n; }
            for (int e = 0; e < map.edges.Count; e++)
            {
                var ed = map.edges[e];
                if (ed.shape != null) for (int s = 0; s < ed.shape.Count; s++) { var q = ed.shape[s]; q.y = roadY; ed.shape[s] = q; }
            }
        }

        // ================================================================ intersections: lights, crosswalks, signs
        static readonly Vector3[] Dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        static Vector3 RightOf(Vector3 d) => new Vector3(d.z, 0, -d.x);
        static float Angle(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        static void BuildIntersectionFurniture()
        {
            var light = P(PB + "Props/Traffic light 1 Prefab");
            var zebra = P(PB + "Floor/Street 8 Prefab");
            var stop = P(PB + "traffic signs/stop sign");
            var speed50 = P(PB + "traffic signs/traffic sign speed 50");
            var speed70 = P(PB + "traffic signs/traffic sign speed 70");
            var tLights = Child(tProps, "TrafficLights");
            var zebraBounds = LocalBounds(zebra);

            for (int a = -K; a <= K; a++)
                for (int b = -K; b <= K; b++)
                {
                    var c = new Vector3(S * a, 0, S * b);
                    foreach (var d in Dirs) // d = kavşağa giriş yönü
                    {
                        bool alongZ = Mathf.Abs(d.z) > 0.5f;
                        var roadCls = alongZ ? LineClass(a) : LineClass(b);
                        var crossCls = alongZ ? LineClass(b) : LineClass(a);
                        float hwR = HW(roadCls), hwC = HW(crossCls);
                        // trafik ışığı: sağ köşede, kol yola doğru uzanır
                        var pole = c - d * (hwC + 0.8f) + RightOf(d) * (hwR + 0.8f);
                        Spawn(light, pole, Angle(-RightOf(d)), tLights);
                        // yaya geçidi
                        float drive = CityMapData.Width(roadCls) - 2.5f;
                        var zc = c - d * (hwC + 2.6f);
                        zc.y = roadY + 0.012f - zebraBounds.min.y;
                        PlaceCentered(zebra, zc, Angle(d), tMarks, new Vector3(drive / zebraBounds.size.x, 1, 1), keepY: true);
                    }
                }
            // çevre yoluna bağlanan caddelerde DUR levhası, çevre yolunda hız levhaları
            for (int k = -K; k <= K; k++)
            {
                float hw = HW(LineClass(k));
                foreach (var (pos, d) in new[] {
                    (new Vector3(S * k, 0, R), Vector3.forward), (new Vector3(S * k, 0, -R), Vector3.back),
                    (new Vector3(R, 0, S * k), Vector3.right), (new Vector3(-R, 0, S * k), Vector3.left) })
                {
                    Spawn(stop, pos - d * (HW(RoadClass.Ring) + 1.5f) + RightOf(d) * (hw + 0.8f), Angle(-d), tProps);
                    if (k % 2 == 0) Spawn(LineClass(k) == RoadClass.Boulevard ? speed50 : speed50, pos - d * 60f + RightOf(d) * (hw + 0.8f), Angle(-d), tProps);
                    if (k % 3 == 0)
                    {
                        var along = RightOf(d); // çevre yolu boyunca
                        Spawn(speed70, pos + d * (HW(RoadClass.Ring) + 2f) + along * 25f, Angle(-along), tProps);
                    }
                }
            }
        }

        // ================================================================ parcels
        struct Box
        {
            public float x0, z0, x1, z1;
            public Box(float a, float b, float c, float d) { x0 = Mathf.Min(a, c); z0 = Mathf.Min(b, d); x1 = Mathf.Max(a, c); z1 = Mathf.Max(b, d); }
            public bool Overlaps(Box o, float m = 0) => x0 < o.x1 + m && o.x0 < x1 + m && z0 < o.z1 + m && o.z0 < z1 + m;
        }

        class Ctx
        {
            public Parcel p; public Random rng; public Transform parent; public List<Box> occ = new List<Box>();
            public bool Free(Box b, float m = 0.5f)
            {
                if (b.x0 < p.x0 - 0.01f || b.x1 > p.x1 + 0.01f || b.z0 < p.z0 - 0.01f || b.z1 > p.z1 + 0.01f) return false;
                foreach (var o in occ) if (o.Overlaps(b, m)) return false;
                return true;
            }
            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            public T Pick<T>(IList<T> list) => list[rng.Next(list.Count)];
        }

        static void SideFrame(Parcel p, int s, out Vector3 start, out Vector3 t, out Vector3 n, out float len)
        {
            switch (s)
            {
                case 0: start = new Vector3(p.x0, 0, p.z0); t = Vector3.right; n = Vector3.forward; len = p.W; break;
                case 1: start = new Vector3(p.x1, 0, p.z0); t = Vector3.forward; n = Vector3.left; len = p.D; break;
                case 2: start = new Vector3(p.x1, 0, p.z1); t = Vector3.left; n = Vector3.back; len = p.W; break;
                default: start = new Vector3(p.x0, 0, p.z1); t = Vector3.back; n = Vector3.right; len = p.D; break;
            }
        }

        static void BuildParcel(Parcel p)
        {
            var ctx = new Ctx { p = p, rng = BlockRng(p.i, p.j, 10 + p.part) };
            ctx.parent = Child(tBuild, $"{p.type}_{p.i}_{p.j}_{p.part} {p.name}");
            if (p.type != 'F') Sidewalks(p, ctx);

            switch (p.type)
            {
                case 'H': Houses(ctx); break;
                case 'A': Apartments(ctx); break;
                case 'D': Downtown(ctx); break;
                case 'C': Commercial(ctx); break;
                case 'P': Park(ctx); break;
                case 'F': Forest(ctx); break;
                case 'S': School(ctx); break;
                case 'I': Industrial(ctx, null); break;
                case '1': Industrial(ctx, "Fabrika 1"); break;
                case '2': Industrial(ctx, "Fabrika 2"); break;
                case 'G': Depot(ctx); break;
                case 'O': Hospital(ctx); break;
                case 'M': Mall(ctx); break;
                case 'L': PlazaTower(ctx); break;
                case 'T': Stadium(ctx); break;
                case 'K': Congress(ctx); break;
                case 'W': Wedding(ctx); break;
                case 'U': Fair(ctx); break;
                case 'R': Riverside(ctx); break;
                case 'Q': PondPark(ctx); break;
            }
        }

        // ---------- sidewalks, lamps, small props
        static void Sidewalks(Parcel p, Ctx ctx)
        {
            var tile = P(PB + "Floor/Sideway 10 prefab");
            var lamp = P(PB + "Lamps/street_lamp 1 prefab");
            var tb = LocalBounds(tile);
            var walk = Child(tWalks, ctx.parent.name);
            for (int s = 0; s < 4; s++)
            {
                if (!p.side[s].HasValue || p.side[s] == RoadClass.Ring) continue;
                SideFrame(p, s, out var start, out var t, out var n, out var len);
                // köşeleri yatay kenarlar kapsar
                bool horiz = s == 0 || s == 2;
                float ext0 = horiz && p.side[3].HasValue && p.side[3] != RoadClass.Ring ? SW : 0;
                float ext1 = horiz && p.side[1].HasValue && p.side[1] != RoadClass.Ring ? SW : 0;
                if (s == 2) { var e = ext0; ext0 = ext1; ext1 = e; }
                float L = len + ext0 + ext1;
                var a = start - t * ext0 - n * SW; // kaldırımın yol tarafı köşesi
                int count = Mathf.Max(1, Mathf.CeilToInt(L / 12f)); // mobil: ~12 m'lik karolar
                float seg = L / count;
                for (int k = 0; k < count; k++)
                {
                    var c = a + t * (seg * (k + 0.5f)) + n * (SW / 2);
                    PlaceCentered(tile, c, Angle(t) - 90f, walk, new Vector3(seg / tb.size.x, 1, SW / tb.size.z));
                }
                // sokak lambaları
                if (p.side[s] != RoadClass.Lane || ctx.rng.NextDouble() < 0.6)
                {
                    float spacing = p.side[s] == RoadClass.Lane ? 32f : 26f;
                    for (float u = 10f; u < len - 8f; u += spacing)
                        Spawn(lamp, start + t * u - n * (SW - 0.45f), Angle(-n) - 180f, tProps);
                }
                // küçük sokak eşyaları
                var smalls = SmallPropsFor(p.type);
                if (smalls.Length > 0)
                    for (float u = 10f + spacing2(p.type) / 2; u < len - 10f; u += spacing2(p.type))
                    {
                        if (ctx.rng.NextDouble() > 0.55) continue;
                        var pr = P(PB + "Props/" + ctx.Pick(smalls));
                        Spawn(pr, start + t * u - n * (SW - 0.6f), Angle(n) + 90f, tProps);
                    }
            }
        }

        static float spacing2(char type) => type == 'D' || type == 'C' ? 13f : 26f;

        static string[] SmallPropsFor(char type)
        {
            switch (type)
            {
                case 'D': case 'L': return new[] { "bench prefab", "Bin prefab", "Pot_tree prefab", "phone booth prefab", "ATM_prefab", "Hydrant prefab", "Mail_box prefab", "trashcan prefab" };
                case 'C': case 'M': return new[] { "Bin prefab", "Hydrant prefab", "ColaMachine prefab", "Mail_box prefab", "parking meter prefab", "StreetSellerStand prefab", "bench prefab" };
                case 'H': return new[] { "Hydrant prefab", "Mail_box prefab", "trashcan prefab", "electrcity box prefab" };
                case 'A': return new[] { "Bin prefab", "Hydrant prefab", "trashcan prefab", "bench prefab", "Big_trash_bin prefab" };
                case 'I': case '1': case '2': case 'G': return new[] { "Big_trash_bin prefab", "electrcity box prefab", "Hydrant prefab" };
                case 'P': return new[] { "bench prefab", "Bin prefab" };
                default: return new[] { "Bin prefab", "Hydrant prefab" };
            }
        }

        // ---------- frontage helper: binaları yola bakacak şekilde kenar boyunca dizer
        static void Frontage(Ctx ctx, int s, string[] prefabs, float setback, float gapMin, float gapMax,
                             float scaleMin = 1, float scaleMax = 1, float maxDepth = -1, float carChance = 0, float corner = 1f)
        {
            var p = ctx.p;
            if (!p.side[s].HasValue || p.side[s] == RoadClass.Ring) return;
            SideFrame(p, s, out var start, out var t, out var n, out var len);
            float depthAvail = (s == 0 || s == 2) ? p.D : p.W;
            if (maxDepth < 0) maxDepth = depthAvail * 0.5f - 1f - setback;
            float cur = corner;
            int guard = 0;
            while (cur < len - corner && guard++ < 200)
            {
                bool placed = false;
                for (int attempt = 0; attempt < 6 && !placed; attempt++)
                {
                    var pr = P(PB + "Buildings/" + ctx.Pick(prefabs));
                    float sc = ctx.R(scaleMin, scaleMax);
                    float yaw = FaceYaw(pr, -n);
                    var fp = Footprint(pr, yaw, sc);
                    float along = Mathf.Abs(Vector3.Dot(fp.size, t)), depth = Mathf.Abs(Vector3.Dot(fp.size, n));
                    if (depth > maxDepth || cur + along > len - corner) continue;
                    var c = start + t * (cur + along / 2) + n * (setback + depth / 2);
                    var box = BoxAround(c, fp.size);
                    if (!ctx.Free(box)) continue;
                    PlaceCentered(pr, c, yaw, ctx.parent, Vector3.one * sc);
                    ctx.occ.Add(box);
                    cur += along;
                    placed = true;
                    if (carChance > 0 && ctx.rng.NextDouble() < carChance && cur + 4.5f < len - corner)
                    {
                        var cc = start + t * (cur + 2.4f) + n * (setback + 3f);
                        var cb = BoxAround(cc, new Vector3(2.2f, 0, 4.2f));
                        if (ctx.Free(cb, 0.2f)) { Car(ctx.rng, cc, Angle(-n), ctx.parent); ctx.occ.Add(cb); cur += 4.8f; }
                    }
                }
                cur += placed ? ctx.R(gapMin, gapMax) : 3f;
            }
        }

        static void ScatterTrees(Ctx ctx, int count, string[] trees, float margin, float scaleMin = 0.8f, float scaleMax = 1.15f, Transform parent = null)
        {
            var p = ctx.p;
            for (int k = 0; k < count * 4 && count > 0; k++)
            {
                var pos = new Vector3(ctx.R(p.x0 + margin, p.x1 - margin), 0, ctx.R(p.z0 + margin, p.z1 - margin));
                var box = BoxAround(pos, new Vector3(3f, 0, 3f));
                if (!ctx.Free(box, 0.5f)) continue;
                ctx.occ.Add(box);
                float sc = ctx.R(scaleMin, scaleMax);
                Spawn(P(ctx.Pick(trees)), pos, ctx.R(0, 360), parent ?? tVeg, sc);
                count--;
            }
        }

        static readonly string[] ParkTrees =
        {
            NP + "BroadleafTree_01_Green", NP + "BroadleafTree_02_Green", NP + "BroadleafTree_03_Green", NP + "BroadleafTree_04_Green",
            NP + "BroadleafTree_05_Green", NP + "BlossomTree_01", NP + "BlossomTree_03", NP + "WillowTree_01_Green", NP + "WillowTree_03_Green",
        };
        static readonly string[] YardTrees = { NP + "BroadleafTree_01_Green", NP + "BroadleafTree_03_Green", NP + "BlossomTree_02", NP + "BlossomTree_04", PB + "Props/Tree prefab", NP + "Bush_01_01", NP + "Bush_02_01" };
        static readonly string[] ForestTrees = { NP + "Fir_01", NP + "Fir_02", NP + "Fir_03", NP + "Fir_04", NP + "Fir_05", NP + "BroadleafTree_02_Green", NP + "BroadleafTree_05_Green" };

        static readonly string[] HousePrefabs = { "Building_F_prefab", "Building_M_prefab", "Building_N_Prefab", "Building_O_PREFAB", "Building_S_prefab", "Building_T_prefab", "Building_W_prefab", "building_X_prefab", "Building_p_prefab", "Building_u_prefab", "Building_Q_prefab" };
        static readonly string[] ApartmentPrefabs = { "Build_G-Left_Prefab", "Build_G-middle_Prefab", "Build_G-right_Prefab", "Building_A1_prefab", "Building_D_prefab", "Building_D1_prefab", "Building_E_prefab", "Building_H_prefab", "Building_I_1_prefab", "Building_I_2_Prefab", "Building_I_3_prefab", "Building_R_Prefab", "Building_Y_prefab", "Building_Z_Prefab", "Bulding_C_prefab 1" };
        static readonly string[] TowerPrefabs = { "Building_A_prefab", "Building_B1_prefab", "Building_C1_prefab", "Building_J_prefab", "Building_K_prefab" };
        static readonly string[] ShopPrefabs = { "Shop_A_prefab", "Shop_B_prefab", "Shop_C_prefab", "Bank_prefab", "Supermaket_prefab", "Building_E_prefab", "Building_I_2_Prefab" };

        // ---------- district fillers
        static void Houses(Ctx ctx)
        {
            HomeStops(ctx, 2);
            for (int s = 0; s < 4; s++) Frontage(ctx, s, HousePrefabs, ctx.R(4f, 6f), 3f, 7f, 1f, 1f, -1, 0.45f, 2f);
            ScatterTrees(ctx, (int)(ctx.p.W * ctx.p.D / 500f), YardTrees, 1.5f);
        }

        static void Apartments(Ctx ctx)
        {
            HomeStops(ctx, 2);
            for (int s = 0; s < 4; s++) Frontage(ctx, s, ApartmentPrefabs, ctx.R(1.5f, 3f), 2f, 6f, 1f, 1f, -1, 0f, 1f);
            ScatterTrees(ctx, 4, ParkTrees, 3f, 0.7f, 0.9f);
            for (int k = 0; k < 3; k++) TryProp(ctx, PB + "Props/Bench 2 prefab", 2f);
        }

        static void Downtown(Ctx ctx)
        {
            Paving(ctx, PB + "Floor/Street 4 8M prefab");
            for (int s = 0; s < 4; s++)
            {
                Frontage(ctx, s, TowerPrefabs, ctx.R(1f, 3f), 3f, 7f, 1.0f, 1.45f, -1, 0f, 1f);
                Frontage(ctx, s, ApartmentPrefabs, 1f, 2f, 4f, 1f, 1.2f, -1, 0f, 1f);
            }
            for (int k = 0; k < 6; k++) TryProp(ctx, PB + "Props/Pot_tree prefab", 1.5f);
            for (int k = 0; k < 4; k++) TryProp(ctx, PB + "Props/bench prefab", 1.5f);
        }

        static void Commercial(Ctx ctx)
        {
            int s0 = BestSide(ctx.p);
            Frontage(ctx, s0, new[] { "Gas_station_A_PREFAB", "Supermaket_prefab", "Bank_prefab", "Police_station_prefab", "Fire_department_prefab", "Motel_prefab" }, 3f, 4f, 8f, 1f, 1f, -1, 0, 2f);
            for (int s = 0; s < 4; s++) Frontage(ctx, s, ShopPrefabs, ctx.R(2f, 4f), 3f, 8f, 1f, 1f, -1, 0.2f, 1f);
            ParkingIfRoom(ctx, 0.6f);
            ScatterTrees(ctx, 3, YardTrees, 2f);
        }

        static void Park(Ctx ctx)
        {
            var p = ctx.p;
            // haç şeklinde toprak patika
            var path = P(PB + "Floor/WalkWay 6 prefab");
            var pb = LocalBounds(path);
            var c = p.Center;
            PlaceCentered(path, new Vector3(c.x, 0.02f, c.z), 0, ctx.parent, new Vector3(3f / pb.size.x, 1, p.D / pb.size.z));
            PlaceCentered(path, new Vector3(c.x, 0.025f, c.z), 90, ctx.parent, new Vector3(3f / pb.size.x, 1, p.W / pb.size.z));
            ctx.occ.Add(new Box(c.x - 2.5f, p.z0, c.x + 2.5f, p.z1));
            ctx.occ.Add(new Box(p.x0, c.z - 2.5f, p.x1, c.z + 2.5f));
            var lamp = P(PB + "Lamps/street lamp 2 prefab");
            for (float u = 12; u < p.D / 2 - 4; u += 14)
            {
                Spawn(lamp, new Vector3(c.x + 2.2f, 0, c.z + u), 0, ctx.parent); Spawn(lamp, new Vector3(c.x - 2.2f, 0, c.z - u), 0, ctx.parent);
                Spawn(P(PB + "Props/bench prefab"), new Vector3(c.x - 2.4f, 0, c.z + u + 5), 90, ctx.parent);
            }
            ScatterTrees(ctx, (int)(p.W * p.D / 150f), ParkTrees, 2f, 0.8f, 1.2f, ctx.parent);
            var flowers = new[] { NP + "FlowerMeadow_Pink", NP + "FlowerMeadow_White", NP + "FlowerMeadow_RedOrange", NP + "FlowerMeadow_BluePurple", NP + "Bush_02_02", NP + "Bush_03_01", NP + "Rock_Medium_01" };
            ScatterTrees(ctx, (int)(p.W * p.D / 400f), flowers, 2f, 0.8f, 1.2f, ctx.parent);
            for (int k = 0; k < 4; k++) TryProp(ctx, PB + "Props/Bench 2 prefab", 2f);
        }

        static void Forest(Ctx ctx)
        {
            var p = ctx.p;
            // çevre yolu virajından uzak dur
            float lim = R - CurveR - 20f;
            p.x0 = Mathf.Max(p.x0, -lim); p.x1 = Mathf.Min(p.x1, lim); p.z0 = Mathf.Max(p.z0, -lim); p.z1 = Mathf.Min(p.z1, lim);
            p.x0 += p.side[3].HasValue ? HW(p.side[3].Value) + 4 : 0; p.x1 -= p.side[1].HasValue ? HW(p.side[1].Value) + 4 : 0;
            p.z0 += p.side[0].HasValue ? HW(p.side[0].Value) + 4 : 0; p.z1 -= p.side[2].HasValue ? HW(p.side[2].Value) + 4 : 0;
            if (p.W > 5 && p.D > 5) ScatterTrees(ctx, (int)(p.W * p.D / 120f), ForestTrees, 1f, 0.8f, 1.3f, ctx.parent);
        }

        static void Industrial(Ctx ctx, string factoryName)
        {
            var p = ctx.p;
            int s0 = BestSide(p);
            Paving(ctx, PB + "Floor/Street 4 8M prefab");
            Perimeter(ctx, PB + "Props/Wall 1 prefab", s0);
            float big = factoryName != null ? 1.35f : 1.1f;
            Frontage(ctx, s0, new[] { "Car_repair_prefab" }, 8f, 6f, 10f, big, big, -1, 0, 3f);
            Frontage(ctx, (s0 + 2) % 4, new[] { "Car_repair_prefab", "Building_Q_prefab", "Building_u_prefab" }, 6f, 6f, 10f, 1f, 1.2f, -1, 0, 3f);
            ParkingIfRoom(ctx, 0.5f);
            for (int k = 0; k < 2; k++) TryProp(ctx, PB + "Props/Water tank prefab", 2f);
            for (int k = 0; k < 4; k++) TryProp(ctx, PB + "Props/Big_trash_bin prefab", 1f);
            for (int k = 0; k < 3; k++) TryProp(ctx, PB + "Props/electrcity box prefab", 1f);
            for (int k = 0; k < 3; k++) TryProp(ctx, PB + "Props/Power_poles prefab", 1f);
            if (factoryName != null) SpecialPlace(ctx, factoryName, PlaceKind.Factory, s0, "FABRIKA");
        }

        static void School(Ctx ctx)
        {
            var p = ctx.p;
            int s0 = LongestRoadSide(p);
            var sch = P(PB + "Buildings/Building_B_prefab");
            SideFrame(p, s0, out var start, out var t, out var n, out var len);
            float yaw = FaceYaw(sch, -n);
            float sc = Mathf.Min(0.9f, (len - 4f) / Mathf.Abs(Vector3.Dot(Footprint(sch, yaw, 1f).size, t)));
            var fp = Footprint(sch, yaw, sc);
            float depth = Mathf.Abs(Vector3.Dot(fp.size, n));
            var c = start + t * (len / 2) + n * (6f + depth / 2);
            PlaceCentered(sch, c, yaw, ctx.parent, Vector3.one * sc);
            ctx.occ.Add(BoxAround(c, fp.size));
            // okul bahçesi
            float yardDepth = ((s0 == 0 || s0 == 2) ? p.D : p.W) - depth - 12f;
            var yc = start + t * (len / 2) + n * (6f + depth + 3f + yardDepth / 2);
            var yardSize = t * (len - 10f) + n * yardDepth;
            var tile = P(PB + "Floor/Street 4 8M prefab"); var tb = LocalBounds(tile);
            var yb = BoxAround(yc, yardSize);
            PlaceCentered(tile, new Vector3(yc.x, 0.03f, yc.z), 0, ctx.parent, new Vector3((yb.x1 - yb.x0) / tb.size.x, 1, (yb.z1 - yb.z0) / tb.size.z));
            ctx.occ.Add(yb);
            for (int k = 0; k < 4; k++) Spawn(P(PB + "Props/Bench 2 prefab"), yc + t * ((k - 1.5f) * 12f) + n * (yardDepth / 2 - 2f), Angle(n), ctx.parent);
            for (int k = 0; k < 6; k++) Spawn(P(NP + "BroadleafTree_0" + (k % 5 + 1) + "_Green"), yc + t * ((k - 2.5f) * 14f) + n * (yardDepth / 2 + 3.5f), k * 47f, ctx.parent, 0.8f);
            Perimeter(ctx, PB + "Props/hedge prefab", s0);
            SpecialPlace(ctx, "Okul " + (++schoolCounter), PlaceKind.School, s0, "OKUL");
        }
        static int schoolCounter;

        static void Hospital(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Frontage(ctx, s0, new[] { "Hospital_prefab" }, 6f, 2f, 2f, 1f, 1f, 999f, 0, Mathf.Max(1f, (Len(p, s0) - 70f) / 2f));
            ParkingIfRoom(ctx, 0.55f);
            SpecialPlace(ctx, "Hastane", PlaceKind.Hospital, s0, "HASTANE", PB + "Props/Hospital_sign prefab");
        }

        static void Mall(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Frontage(ctx, s0, new[] { "Supermaket_prefab" }, 4f, 4f, 4f, 1.35f, 1.35f, 999f, 0, 4f);
            Frontage(ctx, s0, new[] { "Shop_C_prefab", "Shop_A_prefab" }, 4f, 3f, 3f, 1.1f, 1.1f, 999f, 0, 2f);
            ParkingIfRoom(ctx, 0.65f);
            for (int k = 0; k < 4; k++) TryProp(ctx, PB + "Props/shopping cart prefab", 0.5f);
            SpecialPlace(ctx, "AVM", PlaceKind.Mall, s0, "AVM");
        }

        static void PlazaTower(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Paving(ctx, PB + "Floor/Street 4 8M prefab");
            var tower = P(PB + "Buildings/Building_K_prefab");
            var c = p.Center; float yaw = FaceYaw(tower, -SideNormal(s0));
            PlaceCentered(tower, c, yaw, ctx.parent, Vector3.one * 1.6f);
            ctx.occ.Add(BoxAround(c, Footprint(tower, yaw, 1.6f).size));
            Frontage(ctx, (s0 + 2) % 4, new[] { "Building_B1_prefab", "Building_A_prefab" }, 2f, 4f, 6f, 1.3f, 1.3f, -1, 0, 2f);
            for (int k = 0; k < 8; k++) TryProp(ctx, PB + "Props/Pot_tree prefab", 1f);
            for (int k = 0; k < 6; k++) TryProp(ctx, PB + "Props/bench prefab", 1f);
            SpecialPlace(ctx, "İş Merkezi Plaza", PlaceKind.Plaza, s0, "PLAZA");
        }

        static void Stadium(Ctx ctx)
        {
            var p = ctx.p; int s0 = LongestRoadSide(p);
            var c = p.Center;
            bool longZ = p.D >= p.W;
            float fw = Mathf.Min(p.W, p.D) - 26f, fl = Mathf.Max(p.W, p.D) - 34f; // saha
            // çim saha (patika karosu yerine çimen karosu)
            var grass = P(PB + "Floor/WalkWay 5 prefab"); var gb = LocalBounds(grass);
            PlaceCentered(grass, new Vector3(c.x, 0.03f, c.z), longZ ? 0 : 90, ctx.parent, new Vector3(fw / gb.size.x, 1, fl / gb.size.z));
            // basamaklı tribünler (beton duvar parçaları uzatılarak)
            var wall = P(PB + "Props/Wall 2 prefab"); var wb = LocalBounds(wall);
            for (int tier = 0; tier < 4; tier++)
            {
                float off = 2f + tier * 2.2f, h = 1.6f + tier * 1.6f;
                foreach (int sgn in new[] { -1, 1 })
                {
                    // uzun kenar tribünleri
                    var lc = c + (longZ ? Vector3.right : Vector3.forward) * sgn * (fw / 2 + off);
                    PlaceCentered(wall, lc, longZ ? 0 : 90, ctx.parent, new Vector3(2.2f / wb.size.x, h / wb.size.y, fl / wb.size.z));
                    // kısa kenar tribünleri
                    var sc2 = c + (longZ ? Vector3.forward : Vector3.right) * sgn * (fl / 2 + off);
                    PlaceCentered(wall, sc2, longZ ? 90 : 0, ctx.parent, new Vector3(2.2f / wb.size.x, h / wb.size.y, (fw + 2 * off) / wb.size.z));
                }
            }
            ctx.occ.Add(new Box(p.x0, p.z0, p.x1, p.z1));
            // projektörler (elektrik direkleri büyütülerek)
            var pole = P(PB + "Props/Power_poles prefab");
            foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                Spawn(pole, c + new Vector3(sx * (p.W / 2 - 3f), 0, sz * (p.D / 2 - 3f)), 45f, ctx.parent, 3.2f);
            SpecialPlace(ctx, "Stadyum", PlaceKind.Stadium, s0, "STADYUM", null, true);
        }

        static void Congress(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Paving(ctx, PB + "Floor/Street 4 8M prefab");
            Frontage(ctx, s0, new[] { "Bank_prefab" }, 10f, 2f, 2f, 1.6f, 1.6f, 999f, 0, (Len(p, s0) - 46f) / 2f);
            Frontage(ctx, (s0 + 2) % 4, new[] { "Building_D1_prefab", "Building_H_prefab" }, 3f, 4f, 6f, 1f, 1f, -1, 0, 3f);
            for (int k = 0; k < 10; k++) TryProp(ctx, PB + "Props/Pot_tree prefab", 1f);
            SpecialPlace(ctx, "Kongre Merkezi", PlaceKind.CongressCenter, s0, "KONGRE");
        }

        static void Wedding(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Frontage(ctx, s0, new[] { "Shop_C_prefab" }, 8f, 2f, 2f, 1.25f, 1.25f, 999f, 0, (Len(p, s0) - 40f) / 2f);
            Perimeter(ctx, PB + "Props/hedge prefab", s0);
            var flowers = new[] { NP + "FlowerMeadow_Pink", NP + "FlowerMeadow_White", NP + "FlowerMeadow_PurpleRedPink", NP + "BlossomTree_01", NP + "BlossomTree_02", NP + "BlossomTree_05" };
            ScatterTrees(ctx, 40, flowers, 3f, 0.8f, 1.1f, ctx.parent);
            for (int k = 0; k < 6; k++) TryProp(ctx, PB + "Props/Bench 2 prefab", 1f);
            ParkingIfRoom(ctx, 0.5f);
            SpecialPlace(ctx, "Düğün Salonu", PlaceKind.WeddingHall, s0, "DUGUN");
        }

        static void Fair(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Paving(ctx, PB + "Floor/Street 4 8M prefab");
            Frontage(ctx, (s0 + 2) % 4, new[] { "Shop_B_prefab", "Shop_A_prefab" }, 3f, 4f, 6f, 1.2f, 1.2f, -1, 0, 3f);
            var stand = P(PB + "Props/StreetSellerStand prefab");
            var c = p.Center;
            for (int a = -3; a <= 3; a++)
                for (int b = -2; b <= 2; b++)
                {
                    var pos = c + new Vector3(a * 7f, 0, b * 9f);
                    var box = BoxAround(pos, new Vector3(3, 0, 3));
                    if (!ctx.Free(box)) continue;
                    Spawn(stand, pos, (a + b) % 2 == 0 ? 0 : 180, ctx.parent); ctx.occ.Add(box);
                }
            for (int k = 1; k <= 5; k++) TryProp(ctx, PB + "Props/platt sign " + k + " prefab", 1f);
            SpecialPlace(ctx, "Fuar Alanı", PlaceKind.Fairground, s0, "FUAR");
        }

        static void Depot(Ctx ctx)
        {
            var p = ctx.p; int s0 = BestSide(p);
            Frontage(ctx, (s0 + 2) % 4, new[] { "Car_repair_prefab" }, 4f, 4f, 4f, 1f, 1f, -1, 0, 4f);
            ParkingIfRoom(ctx, 0.35f);
            SideFrame(p, s0, out var start, out var t, out var n, out var len);
            var gate = start + t * (len / 2) + n * 2f;
            Spawn(P(PB + "Buildings/Parking_checkOut_prefab"), gate + t * 5f, Angle(n) + 90, ctx.parent);
            Spawn(P(PB + "Props/Parking_barrier prefab"), gate + t * 3f, Angle(t), ctx.parent);
            SpecialPlace(ctx, "Otobüs Garajı", PlaceKind.BusDepot, s0, "GARAJ");
        }

        // ---------- helpers for special places
        static void SpecialPlace(Ctx ctx, string name, PlaceKind kind, int side, string signText, string extraSign = null, bool signInside = false)
        {
            var p = ctx.p;
            SideFrame(p, side, out var start, out var t, out var n, out var len);
            var cls = p.side[side] ?? RoadClass.Road;
            float u = len * 0.5f;
            var walkPoint = start + t * u - n * (SW * 0.5f);
            var curb = start + t * u - n * (SW + HW(cls) - CurbLaneOffset(cls));
            curb.y = roadY;
            var go = new GameObject(name);
            go.transform.SetParent(tPlaces, false);
            go.transform.position = walkPoint;
            var cp = go.AddComponent<CityPlace>();
            cp.placeName = name; cp.kind = kind; cp.district = p.name;
            var curbT = new GameObject("Curb").transform; curbT.SetParent(go.transform, false); curbT.position = curb;
            Vector3 travel = new Vector3(-n.z, 0, n.x);
            curbT.rotation = Quaternion.Euler(0, Angle(travel), 0);
            cp.curb = curbT;
            Spawn(P(PB + "Props/Bus stop prefab"), start + t * (u + 6f) - n * (SW - 1.3f), Angle(-n) + 90f, go.transform);
            // tabela: harflerle isim
            var signPos = start + t * (u - 7f) + n * (signInside ? 1.2f : 2.2f);
            Letters(signText, signPos, -n, 2.6f, go.transform);
            if (extraSign != null) Spawn(P(extraSign), signPos + t * 6f + Vector3.up * 2f, Angle(-n) + 90, go.transform);
            AddPlace(name, kind, p.name, curb, Angle(travel), p.Center);
        }

        static void HomeStops(Ctx ctx, int max)
        {
            var p = ctx.p;
            var sides = new List<int>();
            for (int s = 0; s < 4; s++) if (p.side[s] == RoadClass.Road || p.side[s] == RoadClass.Lane) sides.Add(s);
            for (int k = sides.Count - 1; k > 0; k--) { int r = ctx.rng.Next(k + 1); (sides[k], sides[r]) = (sides[r], sides[k]); }
            var pole = P(PB + "Props/Bus stop pole prefabe");
            for (int k = 0; k < Mathf.Min(max, sides.Count); k++)
            {
                int s = sides[k];
                SideFrame(p, s, out var start, out var t, out var n, out var len);
                if (len < 20) continue;
                float u = len * ctx.R(0.35f, 0.65f);
                var cls = p.side[s].Value;
                var curb = start + t * u - n * (SW + HW(cls) - CurbLaneOffset(cls)); curb.y = roadY;
                Vector3 travel = new Vector3(-n.z, 0, n.x);
                string name = $"Durak {++placeCounter}";
                var go = new GameObject(name + " — " + p.name);
                go.transform.SetParent(tPlaces, false);
                go.transform.position = start + t * u - n * (SW - 0.6f);
                var cp = go.AddComponent<CityPlace>(); cp.placeName = name; cp.kind = PlaceKind.HomeStop; cp.district = p.name;
                var curbT = new GameObject("Curb").transform; curbT.SetParent(go.transform, false); curbT.position = curb;
                curbT.rotation = Quaternion.Euler(0, Angle(travel), 0); cp.curb = curbT;
                Spawn(pole, go.transform.position, Angle(-n), go.transform);
                AddPlace(name, PlaceKind.HomeStop, p.name, curb, Angle(travel), start + t * u + n * 10f);
                // durağın önünü boş bırak
                ctx.occ.Add(BoxAround(start + t * u + n * 2f, t * 8f + n * 4f));
            }
        }

        static float CurbLaneOffset(RoadClass c) => c == RoadClass.Lane ? 0f : c == RoadClass.Road ? 1.25f : 3.75f;

        static void AddPlace(string name, PlaceKind kind, string district, Vector3 curb, float yaw, Vector3 center)
        {
            int e = map.NearestEdge(curb, out float t, out _);
            map.places.Add(new CityPlaceInfo { name = name, kind = kind, district = district, curbPoint = curb, curbYaw = yaw, center = center, edge = e, edgeT = t });
        }

        static void Letters(string text, Vector3 baseCenter, Vector3 facing, float height, Transform parent)
        {
            float sc = height / 0.7f, adv = 0.62f * sc;
            Vector3 view = -facing; Vector3 right = RightOf(view);
            var plinth = P(PB + "Props/Wall 2 prefab"); var pb = LocalBounds(plinth);
            float w = text.Length * adv + 1f;
            PlaceCentered(plinth, baseCenter, Angle(right) - 90f, parent, new Vector3(w / pb.size.x, 0.7f / pb.size.y, 0.8f / pb.size.z));
            for (int k = 0; k < text.Length; k++)
            {
                char ch = text[k]; if (ch < 'A' || ch > 'Z') continue;
                var lp = P(PB + "Letters/Letter_" + ch + "_Prefab");
                var pos = baseCenter + right * ((k - (text.Length - 1) / 2f) * adv) + Vector3.up * 0.7f;
                Spawn(lp, pos, Angle(facing) + 90f, parent, sc);
            }
        }

        static void Paving(Ctx ctx, string prefab)
        {
            var p = ctx.p; var tile = P(prefab); var tb = LocalBounds(tile);
            PlaceCentered(tile, new Vector3(p.Center.x, 0.02f, p.Center.z), 0, ctx.parent, new Vector3(p.W / tb.size.x, 1, p.D / tb.size.z));
        }

        /// <summary>
        /// Parselde kalan boş alanı 5 m'lik hücrelere böler; satır satır bitişik boş hücreleri tek bir asfalt
        /// şeridi olarak döşer ve hücrelere park etmiş araç koyar.
        /// </summary>
        static void ParkingIfRoom(Ctx ctx, float carChance)
        {
            var p = ctx.p;
            var asphalt = P(PB + "Floor/Street 4 16M prefab"); var ab = LocalBounds(asphalt);
            const float T = 5f;
            int nx = Mathf.FloorToInt((p.W - 2f) / T), nz = Mathf.FloorToInt((p.D - 2f) / T);
            if (nx < 2 || nz < 2) return;
            float ox = p.Center.x - nx * T / 2, oz = p.Center.z - nz * T / 2;
            var free = new bool[nx, nz];
            for (int a = 0; a < nx; a++)
                for (int b = 0; b < nz; b++)
                    free[a, b] = ctx.Free(new Box(ox + a * T, oz + b * T, ox + (a + 1) * T, oz + (b + 1) * T), 1.0f);
            // en az 3 hücrelik yatay koşular (araçlar Z yönünde park eder)
            var newBoxes = new List<Box>();
            for (int b = 0; b < nz; b++)
            {
                int a = 0;
                while (a < nx)
                {
                    if (!free[a, b]) { a++; continue; }
                    int e = a; while (e < nx && free[e, b]) e++;
                    if (e - a >= 3)
                    {
                        var box = new Box(ox + a * T, oz + b * T, ox + e * T, oz + (b + 1) * T);
                        var c = new Vector3((box.x0 + box.x1) / 2, 0.03f, (box.z0 + box.z1) / 2);
                        PlaceCentered(asphalt, c, 0, ctx.parent, new Vector3((box.x1 - box.x0) / ab.size.x, 1, T / ab.size.z));
                        for (int k = a; k < e; k++)
                            if (ctx.rng.NextDouble() < carChance)
                                Car(ctx.rng, new Vector3(ox + (k + 0.5f) * T, 0, c.z), ctx.rng.NextDouble() < 0.5 ? 0 : 180, ctx.parent);
                        newBoxes.Add(box);
                    }
                    a = e;
                }
            }
            ctx.occ.AddRange(newBoxes);
        }

        static void Car(Random rng, Vector3 pos, float yaw, Transform parent)
        {
            var car = P(RP + (rng.NextDouble() < 0.5 ? "Car 1" : "Car 2"));
            var b = LocalBounds(car);
            pos.y = 0.05f - b.min.y;
            Spawn(car, pos, yaw, parent);
        }

        static void TryProp(Ctx ctx, string prefab, float margin)
        {
            var pr = P(prefab); var p = ctx.p;
            for (int k = 0; k < 12; k++)
            {
                float yaw = ctx.rng.Next(4) * 90f;
                var fp = Footprint(pr, yaw, 1f);
                var c = new Vector3(ctx.R(p.x0 + margin + fp.size.x / 2, p.x1 - margin - fp.size.x / 2), 0, ctx.R(p.z0 + margin + fp.size.z / 2, p.z1 - margin - fp.size.z / 2));
                var box = BoxAround(c, fp.size);
                if (!ctx.Free(box)) continue;
                PlaceCentered(pr, c, yaw, ctx.parent); ctx.occ.Add(box); return;
            }
        }

        static void Perimeter(Ctx ctx, string prefab, int gateSide)
        {
            var pr = P(prefab); var p = ctx.p;
            var fp0 = Footprint(pr, 0, 1);
            float seg = Mathf.Max(fp0.size.x, fp0.size.z);
            for (int s = 0; s < 4; s++)
            {
                SideFrame(p, s, out var start, out var t, out var n, out var len);
                for (float u = seg / 2; u < len; u += seg)
                {
                    if (s == gateSide && Mathf.Abs(u - len / 2) < 15f) continue; // giriş + tabela boşluğu
                    var c = start + t * u + n * 0.5f;
                    float yaw = fp0.size.x >= fp0.size.z ? Angle(t) - 90f : Angle(t);
                    PlaceCentered(pr, c, yaw, ctx.parent);
                }
            }
        }

        static int BestSide(Parcel p)
        {
            int best = -1; float score = -1;
            for (int s = 0; s < 4; s++)
            {
                if (!p.side[s].HasValue || p.side[s] == RoadClass.Ring) continue;
                float sc = Len(p, s) + (p.side[s] == RoadClass.Road ? 30 : 0) + (p.side[s] == RoadClass.Boulevard ? 10 : 0);
                if (sc > score) { score = sc; best = s; }
            }
            return best < 0 ? 0 : best;
        }

        static int LongestRoadSide(Parcel p)
        {
            int best = 0; float bl = -1;
            for (int s = 0; s < 4; s++)
            {
                if (!p.side[s].HasValue || p.side[s] == RoadClass.Ring) continue;
                float l = Len(p, s) + (p.side[s] == RoadClass.Road ? 0.5f : 0);
                if (l > bl) { bl = l; best = s; }
            }
            return best;
        }

        static float Len(Parcel p, int s) => (s == 0 || s == 2) ? p.W : p.D;
        static Vector3 SideNormal(int s) => s == 0 ? Vector3.forward : s == 1 ? Vector3.left : s == 2 ? Vector3.back : Vector3.right;

        // ================================================================ outskirts
        static void BuildOutskirts()
        {
            var rng = new Random(Seed * 7 + 3);
            var parent = Child(tVeg, "Hills");
            var trees = new List<string>(ForestTrees) { NP + "BroadleafTree_01_Green", NP + "BroadleafTree_04_Green" };
            var rocks = new[] { NP + "Rock_Big_01", NP + "Rock_Big_02", NP + "Rock_Medium_02", NP + "Rock_Medium_03" };
            var terrain = Terrain.activeTerrain != null ? Terrain.activeTerrain : Object.FindAnyObjectByType<Terrain>();
            int placed = 0;
            for (int k = 0; k < 80000 && placed < 2600; k++)
            {
                float x = (float)(rng.NextDouble() * 2 - 1) * 1500f, z = (float)(rng.NextDouble() * 2 - 1) * 1500f;
                float d = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
                if (d < R + 30f || z < -R - 6f) continue;            // şehir ve kumsal/deniz değil
                // ormanlık yamalar: gürültü yüksekse sık, şehirden uzaklaştıkça seyrek
                float dens = Mathf.PerlinNoise(x * 0.008f + 11f, z * 0.008f + 7f) * 1.3f - 0.15f;
                dens *= Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(800f, 1500f, d));
                if (rng.NextDouble() > dens) continue;
                if (GroundHeight(x, z) < CityGround + 0.3f && d < 1000f && NearWater(x, z, 6f)) continue;
                if (NearWater(x, z, 4f)) continue;
                float y = terrain != null ? terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y : 0;
                bool rock = rng.NextDouble() < 0.08;
                var pr = P(rock ? rocks[rng.Next(rocks.Length)] : trees[rng.Next(trees.Count)]);
                Spawn(pr, new Vector3(x, y - 0.1f, z), (float)rng.NextDouble() * 360f, parent, 1.0f + (float)rng.NextDouble() * 0.7f);
                placed++;
            }
            // çevre yolu kenarında ağaç sırası (güney kenarı sahil, orada yok)
            var row = Child(tVeg, "RingRows");
            for (float u = -(R - 40f); u <= R - 40f; u += 24f)
                foreach (var pos in new[] { new Vector3(u, 0, R + 14f), new Vector3(R + 14f, 0, u), new Vector3(-R - 14f, 0, u) })
                {
                    if (NearWater(pos.x, pos.z, 8f)) continue;
                    Spawn(P(ForestTrees[rng.Next(ForestTrees.Length)]), pos, (float)rng.NextDouble() * 360f, row, 0.9f);
                }
            // göl kıyıları: sazlık ve nilüfer
            var shore = Child(tVeg, "Lakeshores");
            foreach (var (c, r) in OuterLakes)
                for (int k = 0; k < 40; k++)
                {
                    float a = k / 40f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.1f;
                    float e = (0.97f + (float)rng.NextDouble() * 0.05f) * LakeWobble(c, Mathf.Atan2(Mathf.Sin(a) * r.y, Mathf.Cos(a) * r.x));
                    var p = new Vector3(c.x + Mathf.Cos(a) * r.x * e, 0, c.y + Mathf.Sin(a) * r.y * e);
                    p.y = terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0;
                    Spawn(P(NP + (k % 3 == 0 ? "Cattail_0" + (k % 3 + 1) : "Reeds_0" + (k % 3 + 1))), p, k * 37f, shore);
                    if (k % 4 == 0)
                        Spawn(P(NP + "Waterlily_0" + (k % 2 + 1)), new Vector3(c.x + Mathf.Cos(a) * r.x * 0.85f, WaterY + 0.02f, c.y + Mathf.Sin(a) * r.y * 0.85f), k * 53f, shore);
                }
        }

        static bool NearWater(float x, float z, float margin)
        {
            for (float dx = -margin; dx <= margin; dx += margin)
                for (float dz = -margin; dz <= margin; dz += margin)
                    if (IsWater(x + dx, z + dz)) return true;
            return false;
        }

        // ================================================================ sahil (kumsal yürüyüş yolu)
        static void BuildBeach()
        {
            var parent = Child(tProps, "Beach");
            var rng = new Random(Seed * 11 + 5);
            var lamp = P(PB + "Lamps/street lamp 2 prefab");
            var bench = P(PB + "Props/bench prefab");
            var stand = P(PB + "Props/StreetSellerStand prefab");
            var bin = P(PB + "Props/Bin prefab");
            var walk = P(PB + "Floor/Sideway 10 prefab"); var wb = LocalBounds(walk);
            float z = -R - 12f;
            for (float x = -R + 40f; x < R - 40f; x += 12f)
            {
                if (Mathf.Abs(x - RiverX) < 50f) continue; // nehir ağzı
                PlaceCentered(walk, new Vector3(x + 6f, 0, z), 0, parent, new Vector3(12f / wb.size.x, 1, 4f / wb.size.z));
            }
            for (float x = -R + 46f; x < R - 46f; x += 30f)
            {
                if (Mathf.Abs(x - RiverX) < 55f) continue;
                Spawn(lamp, new Vector3(x, 0, z + 2.3f), 0, parent);
                Spawn(bench, new Vector3(x + 8f, 0, z - 2.5f), 0, parent);
                if (rng.NextDouble() < 0.35) Spawn(stand, new Vector3(x + 15f, 0, z - 9f), (float)rng.NextDouble() * 360f, parent);
                if (rng.NextDouble() < 0.5) Spawn(bin, new Vector3(x + 3f, 0, z - 2.5f), 0, parent);
            }
            // kıyıda kayalar
            var rocks = new[] { NP + "Rock_Medium_01", NP + "Rock_Medium_02", NP + "Rock_Big_03", NP + "Stone_Big_01" };
            for (int k = 0; k < 70; k++)
            {
                float x = (float)(rng.NextDouble() * 2 - 1) * 1500f;
                if (Mathf.Abs(x - RiverX) < 60f) continue;
                float cz = CoastZ(x) + (float)(rng.NextDouble() * 6 - 3);
                Spawn(P(rocks[rng.Next(rocks.Length)]), new Vector3(x, WaterY - 0.4f, cz), (float)rng.NextDouble() * 360f, parent, 0.8f + (float)rng.NextDouble());
            }
        }

        // ================================================================ su yüzeyleri (deniz, nehir, göller)
        static void BuildWater()
        {
            var mat = EnsureWaterMaterial();
            var old = AssetDatabase.LoadAssetAtPath<Object>(WaterMeshPath);
            if (old != null) AssetDatabase.DeleteAsset(WaterMeshPath);
            var holder = ScriptableObject.CreateInstance<WaterMeshHolder>();
            AssetDatabase.CreateAsset(holder, WaterMeshPath);
            var parent = Child(tRoot, "Water");
            parent.gameObject.AddComponent<WaterSurface>();

            // deniz: ufka kadar
            AddWater(parent, holder, mat, "Sea", QuadMesh(new Vector2(-4500f, -6000f), new Vector2(4500f, -R - 10f)));
            // nehir şeridi
            var pts = new List<Vector2>(); var half = new List<float>();
            foreach (var (p, h, b) in River)
            {
                // denize girdiği yerde kes (iki saydam yüzey üst üste binmesin)
                if (p.y < -R - 20f) { pts.Add(new Vector2(p.x, CoastZ(p.x) + 6f)); half.Add(h + 4f); break; }
                pts.Add(p); half.Add(h + 4f);
            }
            AddWater(parent, holder, mat, "River", RibbonMesh(pts, half));
            // göller
            int n = 0;
            foreach (var (c, r) in AllLakes()) AddWater(parent, holder, mat, "Lake_" + (n++), EllipseMesh(c, r * 1.03f, 64));
            AssetDatabase.SaveAssets();
        }

        static void AddWater(Transform parent, WaterMeshHolder holder, Material mat, string name, Mesh mesh)
        {
            mesh.name = name;
            AssetDatabase.AddObjectToAsset(mesh, holder);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0, WaterY, 0);
            go.layer = 4; // Water
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        const float WaterUV = 18f; // dünya birimi başına doku tekrarı (m)

        static Mesh QuadMesh(Vector2 min, Vector2 max)
        {
            var m = new Mesh();
            m.vertices = new[] { new Vector3(min.x, 0, min.y), new Vector3(min.x, 0, max.y), new Vector3(max.x, 0, max.y), new Vector3(max.x, 0, min.y) };
            m.uv = new[] { min / WaterUV, new Vector2(min.x, max.y) / WaterUV, max / WaterUV, new Vector2(max.x, min.y) / WaterUV };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        static Mesh RibbonMesh(List<Vector2> pts, List<float> half)
        {
            // eğri yerleri yumuşatmak için segmentleri 10 m'lik parçalara böl
            var P2 = new List<Vector2>(); var H = new List<float>();
            for (int i = 1; i < pts.Count; i++)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(pts[i - 1], pts[i]) / 10f));
                for (int k = 0; k < n; k++) { float t = k / (float)n; P2.Add(Vector2.Lerp(pts[i - 1], pts[i], t)); H.Add(Mathf.Lerp(half[i - 1], half[i], t)); }
            }
            P2.Add(pts[pts.Count - 1]); H.Add(half[half.Count - 1]);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i < P2.Count; i++)
            {
                var dir = (i < P2.Count - 1 ? P2[i + 1] - P2[i] : P2[i] - P2[i - 1]).normalized;
                if (i > 0 && i < P2.Count - 1) dir = (P2[i + 1] - P2[i - 1]).normalized;
                var nrm = new Vector2(-dir.y, dir.x);
                var a = P2[i] + nrm * H[i]; var b = P2[i] - nrm * H[i];
                v.Add(new Vector3(a.x, 0, a.y)); v.Add(new Vector3(b.x, 0, b.y));
                uv.Add(a / WaterUV); uv.Add(b / WaterUV);
                if (i > 0) { int o = v.Count - 4; tri.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3 }); }
            }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            // yukarı bakmayan normaller varsa üçgen sırasını çevir
            if (m.normals.Length > 0 && m.normals[0].y < 0) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateTangents(); }
            return m;
        }

        static Mesh EllipseMesh(Vector2 c, Vector2 r, int seg)
        {
            var v = new List<Vector3> { new Vector3(c.x, 0, c.y) }; var uv = new List<Vector2> { c / WaterUV }; var tri = new List<int>();
            for (int i = 0; i < seg; i++)
            {
                float a = -i / (float)seg * Mathf.PI * 2f;
                float w = LakeWobble(c, Mathf.Atan2(Mathf.Sin(a) * r.y, Mathf.Cos(a) * r.x));
                var p = new Vector2(c.x + Mathf.Cos(a) * r.x * w, c.y + Mathf.Sin(a) * r.y * w);
                v.Add(new Vector3(p.x, 0, p.y)); uv.Add(p / WaterUV);
                tri.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % seg });
            }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            if (m.normals[0].y < 0) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); }
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Mobil uyumlu su: URP/Lit, saydam, Idyllic paketinin su normal dokusu. Derinlik dokusu gerektirmez.</summary>
        static Material EnsureWaterMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, WaterMaterialPath); }
            mat.shader = Shader.Find("Universal Render Pipeline/Lit");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Idyllic Fantasy Nature/Textures/Water/Water_Normal_01.png");
            mat.SetColor("_BaseColor", new Color(0.09f, 0.33f, 0.52f, 0.88f));
            mat.SetFloat("_Smoothness", 0.9f); mat.SetFloat("_Metallic", 0f);
            if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.SetFloat("_BumpScale", 0.45f); mat.EnableKeyword("_NORMALMAP"); }
            // saydam yüzey
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetShaderPassEnabled("DepthOnly", false); mat.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ================================================================ özel parseller: nehir kıyısı, göletli park
        static void Riverside(Ctx ctx)
        {
            var p = ctx.p;
            var wall = P(PB + "Props/Wall 1 prefab"); var wb = LocalBounds(wall);
            // rıhtım korkuluğu: kıyı boyunca (köprü uçlarında boşluk)
            foreach (float x in new[] { p.x0 + 0.4f, p.x1 - 0.4f })
            {
                float len = p.D - 2f; int n = Mathf.CeilToInt(len / 4f); float seg = len / n;
                for (int k = 0; k < n; k++)
                    PlaceCentered(wall, new Vector3(x, 0, p.z0 + 1f + seg * (k + 0.5f)), 0, ctx.parent, new Vector3(0.4f / wb.size.x, 0.9f, seg / wb.size.z));
            }
            // nehir içinde birkaç nilüfer
            for (int k = 0; k < 3; k++)
                Spawn(P(NP + "Waterlily_0" + (k % 2 + 1)), new Vector3(RiverX + ctx.R(-18f, 18f), WaterY + 0.02f, ctx.R(p.z0 + 8f, p.z1 - 8f)), ctx.R(0, 360), ctx.parent);
        }

        static void PondPark(Ctx ctx)
        {
            var p = ctx.p; var c = new Vector3(S * p.i + S / 2, 0, S * p.j + S / 2);
            ctx.occ.Add(BoxAround(c, new Vector3(42f, 0, 32f))); // gölet + kıyı
            var lamp = P(PB + "Lamps/street lamp 2 prefab");
            for (int k = 0; k < 10; k++)
            {
                float a = k / 10f * Mathf.PI * 2f;
                var q = c + new Vector3(Mathf.Cos(a) * 21.5f, 0, Mathf.Sin(a) * 15.5f);
                Spawn(k % 2 == 0 ? lamp : P(PB + "Props/bench prefab"), q, -a * Mathf.Rad2Deg + 90f, ctx.parent);
                Spawn(P(NP + (k % 3 == 0 ? "Cattail_02" : "Reeds_0" + (k % 3 + 1))), c + new Vector3(Mathf.Cos(a + 0.3f) * 17.5f, -0.3f, Mathf.Sin(a + 0.3f) * 12.5f), k * 41f, ctx.parent);
            }
            for (int k = 0; k < 4; k++)
                Spawn(P(NP + "Waterlily_0" + (k % 2 + 1)), c + new Vector3(ctx.R(-9, 9), WaterY + 0.02f, ctx.R(-6, 6)), k * 77f, ctx.parent);
            ScatterTrees(ctx, (int)(p.W * p.D / 170f), ParkTrees, 2f, 0.8f, 1.2f, ctx.parent);
            var flowers = new[] { NP + "FlowerMeadow_Pink", NP + "FlowerMeadow_White", NP + "FlowerMeadow_RedOrange", NP + "Bush_02_02" };
            ScatterTrees(ctx, (int)(p.W * p.D / 450f), flowers, 2f, 0.8f, 1.2f, ctx.parent);
        }

        // ================================================================ low-level placement
        static GameObject P(string path)
        {
            if (prefabCache.TryGetValue(path, out var go)) return go;
            go = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".prefab");
            if (go == null) { if (!missing.Contains(path)) missing.Add(path); }
            prefabCache[path] = go;
            return go;
        }

        static readonly Dictionary<string, Vector3> FrontOverrides = new Dictionary<string, Vector3>
        {
            { "Fire_department_prefab", Vector3.back },
            { "Car_repair_prefab", Vector3.right },
            { "Building_B_prefab", Vector3.back },
            { "Hospital_prefab", Vector3.left },
        };

        /// <summary>Prefabın önyüzünü (kapı tarafı) verilen yöne çeviren yaw. POLYGON binalarının çoğu -X'e bakar.</summary>
        static float FaceYaw(GameObject prefab, Vector3 facing)
        {
            var front = prefab != null && FrontOverrides.TryGetValue(prefab.name, out var f) ? f : Vector3.left;
            return Mathf.Round((Angle(facing) - Angle(front)) / 90f) * 90f;
        }

        static Bounds LocalBounds(GameObject prefab)
        {
            if (prefab == null) return new Bounds(Vector3.zero, Vector3.one);
            if (boundsCache.TryGetValue(prefab, out var b)) return b;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.SetPositionAndRotation(Vector3.zero, prefab.transform.localRotation);
            bool has = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            if (!has) b = new Bounds(Vector3.zero, Vector3.one * 0.5f);
            Object.DestroyImmediate(inst);
            boundsCache[prefab] = b;
            return b;
        }

        /// <summary>yaw (90°'nin katları) ve ölçek uygulanmış, pivota göre AABB.</summary>
        static Bounds Footprint(GameObject prefab, float yaw, float scale) => Footprint(prefab, yaw, Vector3.one * scale);
        static Bounds Footprint(GameObject prefab, float yaw, Vector3 scale3)
        {
            var b = LocalBounds(prefab);
            var mn = Vector3.Scale(b.min, scale3); var mx = Vector3.Scale(b.max, scale3);
            var q = Quaternion.Euler(0, yaw, 0);
            var res = new Bounds(q * new Vector3(mn.x, mn.y, mn.z), Vector3.zero);
            foreach (var x in new[] { mn.x, mx.x }) foreach (var z in new[] { mn.z, mx.z }) foreach (var y in new[] { mn.y, mx.y })
                        res.Encapsulate(q * new Vector3(x, y, z));
            return res;
        }

        static Box BoxAround(Vector3 c, Vector3 size)
        {
            float sx = Mathf.Abs(size.x) / 2, sz = Mathf.Abs(size.z) / 2;
            return new Box(c.x - sx, c.z - sz, c.x + sx, c.z + sz);
        }

        static GameObject Spawn(GameObject prefab, Vector3 pos, float yaw, Transform parent, float scale = 1f)
            => Spawn(prefab, pos, yaw, parent, Vector3.one * scale);

        static GameObject Spawn(GameObject prefab, Vector3 pos, float yaw, Transform parent, Vector3 scale3)
        {
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0) * prefab.transform.localRotation);
            go.transform.localScale = Vector3.Scale(prefab.transform.localScale, scale3);
            int layer = LayerFor(prefab, scale3);
            if (layer != 0) foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return go;
        }

        static readonly Dictionary<GameObject, int> layerCache = new Dictionary<GameObject, int>();

        /// <summary>
        /// Mobil uzak-mesafe gizleme katmanı: küçük sokak eşyaları/araçlar/işaretler → CityDetail,
        /// bitki örtüsü → CityVegetation, binalar/yollar/zemin → Default. (Bkz. CityPerformance)
        /// </summary>
        static int LayerFor(GameObject prefab, Vector3 scale3)
        {
            if (scale3.x > 3f || scale3.y > 3f || scale3.z > 3f) return 0; // uzatılmış parçalar (tribün, korkuluk, zemin) uzaktan da görünsün
            if (!layerCache.TryGetValue(prefab, out int layer))
            {
                string path = AssetDatabase.GetAssetPath(prefab);
                if (path.StartsWith(NP)) layer = LayerMask.NameToLayer(VegetationLayer);
                else if (path.Contains("/Props/") || path.Contains("/Lamps/") || path.Contains("/traffic signs/") || path.Contains("/Letters/")
                         || path.EndsWith("Car 1.prefab") || path.EndsWith("Car 2.prefab") || path.EndsWith("Street 8 Prefab.prefab"))
                    layer = LayerMask.NameToLayer(DetailLayer);
                else layer = 0;
                if (layer < 0) layer = 0;
                layerCache[prefab] = layer;
            }
            return layer;
        }

        static void EnsureLayers()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            foreach (var name in new[] { DetailLayer, VegetationLayer })
            {
                bool exists = false;
                for (int i = 0; i < layers.arraySize; i++) if (layers.GetArrayElementAtIndex(i).stringValue == name) exists = true;
                if (exists) continue;
                for (int i = 8; i < layers.arraySize; i++)
                    if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) { layers.GetArrayElementAtIndex(i).stringValue = name; break; }
            }
            tm.ApplyModifiedPropertiesWithoutUndo();
            layerCache.Clear();
        }

        /// <summary>
        /// Sahneyi GitHub'ın dosya boyutu sınırına ve hızlı yüklemeye uygun tutmak için şehri bölgesel
        /// prefab parçalarına böler: şehir içi 300 m, şehir dışı 900 m kareler. Places / Water / Terrain sahnede kalır.
        /// </summary>
        static int SaveChunks()
        {
            var cats = new[] { tRoads, tWalks, tBuild, tProps, tVeg, tMarks };
            var chunks = new SortedDictionary<string, Transform>(StringComparer.Ordinal);
            var leaves = new List<(Transform t, string cat)>();
            foreach (var cat in cats)
                foreach (var t in cat.GetComponentsInChildren<Transform>(true))
                    if (t != cat && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) leaves.Add((t, cat.name));
            foreach (var (t, catName) in leaves)
            {
                var pos = t.position;
                bool inner = Mathf.Max(Mathf.Abs(pos.x), Mathf.Abs(pos.z)) <= R + 30f;
                float cs = inner ? ChunkSize : ChunkSize * 3f;
                string key = (inner ? "City" : "Outer") + $"_{Mathf.FloorToInt(pos.x / cs) + 10:00}_{Mathf.FloorToInt(pos.z / cs) + 10:00}";
                if (!chunks.TryGetValue(key, out var chunk)) { chunk = Child(tRoot, "Chunk_" + key); chunks[key] = chunk; }
                var sub = chunk.Find(catName) ?? Child(chunk, catName);
                t.SetParent(sub, true);
            }
            foreach (var cat in cats) Object.DestroyImmediate(cat.gameObject);
            foreach (var kv in chunks)
                PrefabUtility.SaveAsPrefabAssetAndConnect(kv.Value.gameObject, $"{ChunkFolder}/Chunk_{kv.Key}.prefab", InteractionMode.AutomatedAction);
            return chunks.Count;
        }

        /// <summary>Prefabı, AABB'sinin XZ merkezi verilen noktaya gelecek şekilde yerleştirir.</summary>
        static GameObject PlaceCentered(GameObject prefab, Vector3 center, float yaw, Transform parent, Vector3? scale3 = null, bool keepY = false)
        {
            if (prefab == null) return null;
            var s3 = scale3 ?? Vector3.one;
            var fp = Footprint(prefab, yaw, s3);
            var pos = new Vector3(center.x - fp.center.x, keepY ? center.y : center.y, center.z - fp.center.z);
            return Spawn(prefab, pos, yaw, parent, s3);
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); return t;
        }

        static Random BlockRng(int i, int j, int salt) => new Random(Seed ^ ((i + 7) * 73856093) ^ ((j + 7) * 19349663) ^ (salt * 83492791));

        /// <summary>
        /// Bilinçli olarak static batching KULLANILMIYOR: 60 bin objelik bir şehirde build sırasında dev birleşik
        /// meshler üretip mobil belleği şişirir ve GPU Resident Drawer ile çakışır. Aynı prefablar GPU Resident
        /// Drawer / SRP Batcher ile toplu çizilir (ServisMap/Mobile/Configure URP). Sadece grup objeleri işaretlenir.
        /// </summary>
        static void MarkStatic(Transform t)
        {
            foreach (Transform c in t) GameObjectUtility.SetStaticEditorFlags(c.gameObject, 0);
        }

        static int CountChildren(Transform t) => t.GetComponentsInChildren<Transform>(true).Length;

        static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            string cur = parts[0];
            for (int k = 1; k < parts.Length; k++)
            {
                string next = cur + "/" + parts[k];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[k]);
                cur = next;
            }
        }
    }
}
