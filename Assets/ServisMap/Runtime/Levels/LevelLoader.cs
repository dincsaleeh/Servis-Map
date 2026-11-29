using System.Collections.Generic;
using UnityEngine;

namespace ServisMap.Levels
{
    /// <summary>
    /// LevelData'yı City sahnesine yerleştirir: başlangıç/durak/varış <see cref="StopPoint"/>'leri ve
    /// <see cref="ObstacleMarker"/>'ları oluşturur, ortamı (<see cref="LevelEnvironment"/>) uygular.
    ///
    /// Ekip için bağlantı noktaları:
    ///  * <see cref="Load"/> / <see cref="Unload"/> — level değiştirme
    ///  * <see cref="StartPoint"/> — aracı burada doğurun (konum + yön)
    ///  * <see cref="Stops"/> (sıralı), <see cref="Destination"/> — onVehicleEnter olaylarına abone olun
    ///  * <see cref="Obstacles"/> — engel tetiklerine abone olun
    ///  * <see cref="Current"/>.timeLimitSeconds, .traffic, .weather … — HUD / trafik / araç fiziği için
    /// Bu sınıf skor, süre sayacı, yolcu sayımı gibi oyun mantığı içermez.
    /// </summary>
    public class LevelLoader : MonoBehaviour
    {
        public LevelCatalog catalog;
        [Tooltip("Boş değilse Start'ta bu level yüklenir; boşsa catalog'dan startLevelNumber.")]
        public LevelData level;
        public int startLevelNumber = 1;
        public bool loadOnStart = true;
        public bool applyEnvironment = true;
        public ObstacleVisualSet obstacleVisuals;
        [Tooltip("Araç collider'ının tag'i (StopPoint/ObstacleMarker filtreler).")]
        public string vehicleTag = "Player";

        public LevelData Current { get; private set; }
        public StopPoint StartPoint { get; private set; }
        public List<StopPoint> Stops { get; } = new List<StopPoint>();
        public StopPoint Destination { get; private set; }
        public List<ObstacleMarker> Obstacles { get; } = new List<ObstacleMarker>();

        public event System.Action<LevelData> LevelLoaded;

        Transform root;

        void Start()
        {
            if (!loadOnStart) return;
            var l = level != null ? level : catalog != null ? catalog.Get(startLevelNumber) : null;
            if (l != null) Load(l);
        }

        public void Load(int levelNumber)
        {
            if (catalog != null) Load(catalog.Get(levelNumber));
        }

        public void Load(LevelData data)
        {
            Unload();
            if (data == null) return;
            Current = data;
            root = new GameObject($"Level_{data.levelNumber:000}").transform;
            root.SetParent(transform, false);

            StartPoint = MakePoint(StopPoint.Role.Start, -1, data.start.label, data.start.position, data.start.yaw, 0, 6f, 0);
            for (int i = 0; i < data.stops.Count; i++)
            {
                var s = data.stops[i];
                Stops.Add(MakePoint(StopPoint.Role.Stop, i, s.label, s.position, s.yaw, s.passengers, s.radius, s.dwellSeconds));
            }
            Destination = MakePoint(StopPoint.Role.Destination, data.stops.Count, data.destination.label, data.destination.position, data.destination.yaw, 0, 7f, 0);

            var obsRoot = new GameObject("Obstacles").transform; obsRoot.SetParent(root, false);
            foreach (var o in data.obstacles)
            {
                var go = new GameObject(o.type.ToString(), typeof(BoxCollider));
                go.transform.SetParent(obsRoot, false);
                var m = go.AddComponent<ObstacleMarker>();
                m.vehicleTag = vehicleTag;
                m.Setup(o, obstacleVisuals);
                Obstacles.Add(m);
            }
            if (applyEnvironment) LevelEnvironment.Apply(data);
            LevelLoaded?.Invoke(data);
        }

        public void Unload()
        {
            Stops.Clear(); Obstacles.Clear(); StartPoint = null; Destination = null; Current = null;
            if (root != null) { if (Application.isPlaying) Destroy(root.gameObject); else DestroyImmediate(root.gameObject); }
            root = null;
        }

        StopPoint MakePoint(StopPoint.Role role, int order, string label, Vector3 pos, float yaw, int passengers, float radius, float dwell)
        {
            var go = new GameObject($"{role} {order + 1} {label}", typeof(SphereCollider));
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var sp = go.AddComponent<StopPoint>();
            sp.role = role; sp.order = order; sp.label = label; sp.passengers = passengers; sp.dwellSeconds = dwell;
            sp.vehicleTag = vehicleTag;
            sp.Radius = radius > 0 ? radius : 4f;
            return sp;
        }
    }
}
