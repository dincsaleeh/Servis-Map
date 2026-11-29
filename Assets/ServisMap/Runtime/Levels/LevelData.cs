using System;
using System.Collections.Generic;
using UnityEngine;

namespace ServisMap.Levels
{
    /// <summary>
    /// Tek bir level'in tüm tasarım verisi. `ServisMap/Generate Levels` menüsüyle
    /// Assets/ServisMap/Levels/Level_001..100.asset olarak üretilir.
    ///
    /// Tüm konumlar City.unity sahnesindeki dünya koordinatlarıdır (metre, Y yukarı).
    /// Rotasyonlar Y ekseni etrafında derece cinsindendir (0 = +Z / kuzey).
    ///
    /// Oyun akışı (ekip için öneri): araç <see cref="start"/> noktasında doğar,
    /// <see cref="stops"/> sırasıyla gezilir; her durakta <see cref="StopInfo.passengers"/>
    /// kadar yolcu biner (gidiş) veya iner (dönüş); sonunda <see cref="destination"/>'a
    /// ulaşılır. Toplam süre <see cref="timeLimitSeconds"/>'i aşmamalı.
    /// </summary>
    [CreateAssetMenu(menuName = "ServisMap/Level Data", fileName = "Level_000")]
    public class LevelData : ScriptableObject
    {
        [Header("Kimlik")]
        [Tooltip("1..100")] public int levelNumber = 1;
        public string displayName = "Level 1";
        [TextArea] public string description;

        [Header("Mod")]
        public LevelMode mode = LevelMode.SchoolService;
        public TripDirection direction = TripDirection.Outbound;
        [Tooltip("Sadece Organization modunda dolu.")]
        public EventKind eventKind = EventKind.None;

        [Header("Rota")]
        public RoutePoint start;
        [Tooltip("Sıralı duraklar. Gidişte yolcular biner, dönüşte iner.")]
        public List<StopInfo> stops = new List<StopInfo>();
        public RoutePoint destination;

        [Header("Süre")]
        [Tooltip("Saniye. = idealSürüşSüresi * timeSlackFactor + durak bekleme süreleri.")]
        public float timeLimitSeconds = 120f;
        [Tooltip("Referans sürüş süresi (saniye) — rota uzunluğu / referans hız.")]
        public float idealDriveSeconds = 60f;
        [Tooltip("Süre payı çarpanı (1.75 -> 1.13 arası azalır).")]
        public float timeSlackFactor = 1.75f;
        [Tooltip("Rota uzunluğu (metre, yol ağı üzerinden).")]
        public float routeLengthMeters;
        [Tooltip("Önerilen rota: yol merkez çizgisi üzerindeki noktalar (başlangıç → duraklar → varış). Navigasyon oku / minimap için.")]
        public List<Vector3> routePath = new List<Vector3>();

        [Header("Engeller")]
        public List<ObstacleInfo> obstacles = new List<ObstacleInfo>();

        [Header("Ortam")]
        public TrafficDensity traffic = TrafficDensity.Low;
        public Weather weather = Weather.Clear;
        public TimeOfDay timeOfDay = TimeOfDay.Morning;

        [Header("Ek (zorluk göstergesi)")]
        [Range(0f, 1f)] public float difficulty01;

        /// <summary>Tüm duraklardaki toplam yolcu sayısı.</summary>
        public int TotalPassengers
        {
            get { int n = 0; foreach (var s in stops) n += s.passengers; return n; }
        }

        /// <summary>Başlangıç, duraklar ve varış sırasıyla nokta listesi (rota çizimi için).</summary>
        public IEnumerable<Vector3> RoutePositions()
        {
            yield return start.position;
            foreach (var s in stops) yield return s.position;
            yield return destination.position;
        }
    }

    /// <summary>Başlangıç veya varış noktası.</summary>
    [Serializable]
    public struct RoutePoint
    {
        [Tooltip("Haritadaki yer adı, örn. 'Okul 2', 'Fabrika 1', 'Stadyum'.")]
        public string label;
        public Vector3 position;
        [Tooltip("Aracın bakması gereken yön (derece, Y).")]
        public float yaw;
    }

    /// <summary>Bir yolcu durağı.</summary>
    [Serializable]
    public struct StopInfo
    {
        public string label;
        [Tooltip("Durağın yol kenarındaki konumu (aracın durması gereken nokta).")]
        public Vector3 position;
        public float yaw;
        [Tooltip("Bu durakta binecek/inecek yolcu sayısı.")]
        public int passengers;
        [Tooltip("Durak tetik yarıçapı (m).")]
        public float radius;
        [Tooltip("Yolcu biniş/iniş için tahmini bekleme (sn). Süre limitine dahildir.")]
        public float dwellSeconds;
    }

    /// <summary>Yol üzerindeki bir engel.</summary>
    [Serializable]
    public struct ObstacleInfo
    {
        public ObstacleType type;
        public Vector3 position;
        [Tooltip("Yol yönü (derece, Y). Tümsek/kasis yola dik uzanır.")]
        public float yaw;
        [Tooltip("Engelin yol boyunca/enine boyutu (m). x = enine, y = boyuna.")]
        public Vector2 size;
    }
}
