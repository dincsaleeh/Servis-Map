using System;
using System.Collections.Generic;
using UnityEngine;

namespace ServisMap.City
{
    /// <summary>Yol sınıfı. Genişlik ve referans hız buradan gelir.</summary>
    public enum RoadClass
    {
        Lane = 0,      // Ara sokak (tek şerit, 5 m)
        Road = 1,      // Cadde (2 şerit, 7.5 m)
        Boulevard = 2, // Ana bulvar (4 şerit, 12.5 m)
        Ring = 3,      // Çevre yolu / otoyol (4 şerit, 12.5 m)
    }

    public enum NodeKind
    {
        Intersection = 0,   // Dört yollu kavşak
        RingJunction = 1,   // Cadde/bulvar ile çevre yolunun T kavşağı
        LaneJunction = 2,   // Ara sokağın caddeye bağlandığı T kavşak
        RingCurve = 3,      // Çevre yolu köşe virajı ucu
    }

    /// <summary>Haritadaki önemli yer türleri (durak, okul, iş yeri, etkinlik alanı…).</summary>
    public enum PlaceKind
    {
        HomeStop = 0,       // Mahalle durağı (ev/apartman önü) — yolcu alma/bırakma
        School = 1,
        Factory = 2,
        Plaza = 3,          // İş merkezi / ofis plazası
        Hospital = 4,
        Mall = 5,           // AVM
        Stadium = 6,
        CongressCenter = 7,
        WeddingHall = 8,
        Fairground = 9,
        BusDepot = 10,      // Otobüs garajı (başlangıç/bitiş)
    }

    [Serializable]
    public struct RoadNode
    {
        public Vector3 position;
        public NodeKind kind;
        [Tooltip("Trafik ışığı olan kavşak mı?")] public bool signalized;
    }

    [Serializable]
    public struct RoadEdge
    {
        public int a, b;
        public RoadClass roadClass;
        public float length;
        [Tooltip("Düz olmayan kenarlar (viraj) için a→b ara noktaları. Boşsa düz çizgi.")]
        public List<Vector3> shape;
    }

    [Serializable]
    public struct CityPlaceInfo
    {
        public string name;
        public PlaceKind kind;
        public string district;
        [Tooltip("Aracın duracağı nokta: yolun kaldırım tarafındaki şeridin ortası.")]
        public Vector3 curbPoint;
        [Tooltip("Kaldırım sağda kalacak şekilde araç yönü (derece).")]
        public float curbYaw;
        [Tooltip("Yapının/alanın merkezi.")]
        public Vector3 center;
        public int edge;
        [Range(0, 1)] public float edgeT;
    }

    /// <summary>
    /// `ServisMap/Build City` tarafından üretilen şehir verisi: yol grafiği ve önemli yerler.
    /// Level üreticisi ve önizleme bu veriyi kullanır; oyun kodu da (ör. navigasyon oku,
    /// minimap) aynı veriyi okuyabilir. Konumlar City.unity dünya koordinatlarıdır.
    /// </summary>
    public class CityMapData : ScriptableObject
    {
        public int seed;
        public float halfExtent = 440f;
        public List<RoadNode> nodes = new List<RoadNode>();
        public List<RoadEdge> edges = new List<RoadEdge>();
        public List<CityPlaceInfo> places = new List<CityPlaceInfo>();

        public static float Width(RoadClass c)
        {
            switch (c)
            {
                case RoadClass.Lane: return 5f;
                case RoadClass.Road: return 7.5f;
                default: return 12.5f;
            }
        }

        /// <summary>Rota süresi hesabında kullanılan referans hız (m/s).</summary>
        public static float ReferenceSpeed(RoadClass c)
        {
            switch (c)
            {
                case RoadClass.Lane: return 7f;       // ~25 km/s
                case RoadClass.Road: return 10f;      // ~36 km/s
                case RoadClass.Boulevard: return 13f; // ~47 km/s
                default: return 18f;                  // ~65 km/s
            }
        }

        public IEnumerable<CityPlaceInfo> PlacesOf(PlaceKind kind)
        {
            foreach (var p in places) if (p.kind == kind) yield return p;
        }

        public Vector3 PointOnEdge(int e, float t)
        {
            var pts = EdgePoints(e);
            float target = t * edges[e].length, acc = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                float d = Vector3.Distance(pts[i - 1], pts[i]);
                if (acc + d >= target || i == pts.Count - 1)
                    return Vector3.Lerp(pts[i - 1], pts[i], d > 0 ? Mathf.Clamp01((target - acc) / d) : 0);
                acc += d;
            }
            return pts[0];
        }

        public List<Vector3> EdgePoints(int e)
        {
            var ed = edges[e];
            var list = new List<Vector3> { nodes[ed.a].position };
            if (ed.shape != null) list.AddRange(ed.shape);
            list.Add(nodes[ed.b].position);
            return list;
        }

        /// <summary>Bir noktaya en yakın kenarı ve kenar üzerindeki t değerini bulur.</summary>
        public int NearestEdge(Vector3 p, out float t, out float distance)
        {
            int best = -1; t = 0; distance = float.MaxValue;
            for (int e = 0; e < edges.Count; e++)
            {
                var pts = EdgePoints(e);
                float acc = 0;
                for (int i = 1; i < pts.Count; i++)
                {
                    Vector3 a = pts[i - 1], b = pts[i];
                    Vector3 ab = b - a; ab.y = 0;
                    float len = ab.magnitude;
                    float u = len > 0 ? Mathf.Clamp01(Vector3.Dot(new Vector3(p.x - a.x, 0, p.z - a.z), ab) / (len * len)) : 0;
                    var q = a + ab * u;
                    float d = new Vector2(p.x - q.x, p.z - q.z).magnitude;
                    if (d < distance)
                    {
                        distance = d; best = e;
                        t = edges[e].length > 0 ? (acc + u * len) / edges[e].length : 0;
                    }
                    acc += len;
                }
            }
            return best;
        }

        /// <summary>
        /// İki nokta arasındaki en hızlı yol (referans hızlara göre). Noktalar en yakın yol kenarına
        /// oturtulur. Dönen liste yol merkez çizgisi üzerindeki noktalardır (ilk/son = oturtulmuş noktalar).
        /// </summary>
        public List<Vector3> FindPath(Vector3 from, Vector3 to, out float lengthMeters, out float driveSeconds, out int nodesPassed)
            => FindPath(from, null, to, null, out lengthMeters, out driveSeconds, out nodesPassed);

        /// <summary>
        /// Yönlü en hızlı yol: fromYaw verilirse araç o yöne bakarak yola çıkar, toYaw verilirse hedefe o yönde
        /// varır (sağdan trafik → durak/kapı önüne doğru şeritten yanaşma). Gerekirse blok etrafından dolaşır
        /// ya da kavşakta U dönüşü yapar.
        /// </summary>
        public List<Vector3> FindPath(Vector3 from, float? fromYaw, Vector3 to, float? toYaw, out float lengthMeters, out float driveSeconds, out int nodesPassed)
        {
            int ea = NearestEdge(from, out float ta, out _);
            int eb = NearestEdge(to, out float tb, out _);
            lengthMeters = 0; driveSeconds = 0; nodesPassed = 0;
            var result = new List<Vector3>();
            if (ea < 0 || eb < 0) return result;

            // yön → kenar boyunca ileri (a→b) mi geri mi?
            int startDir = fromYaw.HasValue ? (AlongEdge(ea, ta, fromYaw.Value) ? 1 : -1) : 0;
            int endDir = toYaw.HasValue ? (AlongEdge(eb, tb, toYaw.Value) ? 1 : -1) : 0;

            Vector3 pa = PointOnEdge(ea, ta), pb = PointOnEdge(eb, tb);
            int moveDir = tb >= ta ? 1 : -1;
            bool directOk = ea == eb && (startDir == 0 || startDir == moveDir) && (endDir == 0 || endDir == moveDir);
            if (directOk)
            {
                result.AddRange(SubEdge(ea, ta, tb));
                lengthMeters = Mathf.Abs(tb - ta) * edges[ea].length;
                driveSeconds = lengthMeters / ReferenceSpeed(edges[ea].roadClass);
                return result;
            }

            int n = nodes.Count;
            int S = n, T = n + 1; // sanal başlangıç/bitiş düğümleri
            var adj = new List<(int to, int edge, bool forward, float cost)>[n + 2];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<(int, int, bool, float)>();
            for (int e = 0; e < edges.Count; e++)
            {
                var ed = edges[e];
                float c = ed.length / ReferenceSpeed(ed.roadClass);
                adj[ed.a].Add((ed.b, e, true, c));
                adj[ed.b].Add((ed.a, e, false, c));
            }
            var eA = edges[ea]; var eB = edges[eb];
            float vA = ReferenceSpeed(eA.roadClass), vB = ReferenceSpeed(eB.roadClass);
            if (startDir <= 0) adj[S].Add((eA.a, ea, false, ta * eA.length / vA));
            if (startDir >= 0) adj[S].Add((eA.b, ea, true, (1 - ta) * eA.length / vA));
            if (endDir >= 0) adj[eB.a].Add((T, eb, true, tb * eB.length / vB));
            if (endDir <= 0) adj[eB.b].Add((T, eb, false, (1 - tb) * eB.length / vB));

            const float nodePenalty = 1.5f; // kavşak başına yavaşlama payı (sn)
            var dist = new float[n + 2]; var prev = new int[n + 2]; var prevEdge = new int[n + 2];
            for (int i = 0; i < dist.Length; i++) { dist[i] = float.MaxValue; prev[i] = -1; prevEdge[i] = -1; }
            dist[S] = 0;
            var done = new bool[n + 2];
            for (int iter = 0; iter < n + 2; iter++)
            {
                int u = -1; float bd = float.MaxValue;
                for (int i = 0; i < dist.Length; i++) if (!done[i] && dist[i] < bd) { bd = dist[i]; u = i; }
                if (u < 0 || u == T) break;
                done[u] = true;
                foreach (var (to2, edge, _, cost) in adj[u])
                {
                    float nd = dist[u] + cost + (to2 < n ? nodePenalty : 0);
                    if (nd < dist[to2]) { dist[to2] = nd; prev[to2] = u; prevEdge[to2] = edge; }
                }
            }
            if (prev[T] < 0) return result;

            var chain = new List<int>();
            for (int v = T; v != -1; v = prev[v]) chain.Add(v);
            chain.Reverse(); // S, n1, n2, ..., T
            driveSeconds = dist[T];
            nodesPassed = chain.Count - 2;

            result.Add(pa);
            for (int i = 1; i < chain.Count; i++)
            {
                int u = chain[i - 1], v = chain[i], e = prevEdge[v];
                List<Vector3> seg;
                if (u == S) seg = SubEdge(e, ta, v == edges[e].b ? 1f : 0f);
                else if (v == T) seg = SubEdge(e, u == edges[e].a ? 0f : 1f, tb);
                else seg = SubEdge(e, u == edges[e].a ? 0f : 1f, u == edges[e].a ? 1f : 0f);
                for (int k = 1; k < seg.Count; k++) result.Add(seg[k]);
            }
            for (int i = 1; i < result.Count; i++) lengthMeters += Vector3.Distance(result[i - 1], result[i]);
            return result;
        }

        /// <summary>yaw yönü, kenarın t noktasındaki a→b yönüyle aynı tarafa mı bakıyor?</summary>
        public bool AlongEdge(int e, float t, float yaw)
        {
            var tan = PointOnEdge(e, Mathf.Min(1f, t + 0.02f)) - PointOnEdge(e, Mathf.Max(0f, t - 0.02f));
            var f = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            return tan.x * f.x + tan.z * f.z >= 0f;
        }

        List<Vector3> SubEdge(int e, float t0, float t1)
        {
            var pts = EdgePoints(e);
            var cum = new List<float> { 0 };
            for (int i = 1; i < pts.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(pts[i - 1], pts[i]));
            float L = cum[cum.Count - 1];
            var res = new List<Vector3> { PointOnEdge(e, t0) };
            if (t1 >= t0)
            {
                for (int i = 1; i < pts.Count - 1; i++) { float tt = cum[i] / L; if (tt > t0 && tt < t1) res.Add(pts[i]); }
            }
            else
            {
                for (int i = pts.Count - 2; i >= 1; i--) { float tt = cum[i] / L; if (tt < t0 && tt > t1) res.Add(pts[i]); }
            }
            res.Add(PointOnEdge(e, t1));
            return res;
        }
    }
}
