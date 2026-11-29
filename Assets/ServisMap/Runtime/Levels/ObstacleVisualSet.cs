using UnityEngine;

namespace ServisMap.Levels
{
    /// <summary>
    /// Engel türlerinin görsel prefabları. Yalnızca kullanıcının asset paketlerinde karşılığı olanlar doludur:
    ///  * Barikat      → beton bariyer (StoneStreet) + uyarı sehpası (traffic_warning_stand)
    ///  * Yol çalışması → trafik konileri (Traffic_pot), varil (traffic_obj), uyarı sehpası, "yavaş" levhası
    /// Çukur, tümsek, kasis ve kaygan zemin için pakette model/decal yok; bu türler şimdilik yalnızca
    /// trigger + Gizmo olarak var (görsel eklemek isteyen alanları doldurabilir).
    /// `ServisMap/Generate Levels` bu asset'i Assets/ServisMap/Data/ObstacleVisuals.asset olarak oluşturur.
    /// </summary>
    [CreateAssetMenu(menuName = "ServisMap/Obstacle Visual Set")]
    public class ObstacleVisualSet : ScriptableObject
    {
        [Header("Barikat")]
        public GameObject barrier;        // StoneStreet prefab (2 m beton bariyer)
        public GameObject warningStand;   // traffic_warning_stand prefab
        [Header("Yol çalışması")]
        public GameObject cone;           // Traffic_pot prefab
        public GameObject barrel;         // traffic_obj prefab
        public GameObject slowSign;       // slow sign
        [Header("Pakette karşılığı yok (opsiyonel)")]
        public GameObject pothole;
        public GameObject speedBump;
        public GameObject rumbleStrip;
        public GameObject slipperyRoad;

        public void Build(ObstacleMarker m)
        {
            var t = m.transform;
            float w = m.size.x, l = m.size.y;
            switch (m.type)
            {
                case ObstacleType.Barricade:
                    for (float x = -w / 2 + 1f; x <= w / 2 - 0.9f; x += 2f) Add(barrier, t, new Vector3(x, 0, 0), 0f);
                    Add(warningStand, t, new Vector3(0, 0, -2.5f), 90f);
                    break;
                case ObstacleType.RoadWork:
                    // konik dizisi şeridi çaprazlamasına kapatır, sonra düz devam eder
                    for (float z = -l / 2; z <= l / 2; z += 2f)
                    {
                        float k = Mathf.Clamp01((z + l / 2) / 4f);
                        Add(cone, t, new Vector3(Mathf.Lerp(w / 2, -w / 2, k), 0, z), 0f);
                    }
                    Add(barrel, t, new Vector3(w / 4, 0, 0), 0f);
                    Add(barrel, t, new Vector3(w / 4, 0, l / 3), 0f);
                    Add(warningStand, t, new Vector3(0, 0, -l / 2 - 1.5f), 90f);
                    Add(slowSign, t, new Vector3(w / 2 + 1.2f, 0, -l / 2 - 12f), 180f);
                    break;
                case ObstacleType.Pothole: Add(pothole, t, Vector3.zero, 0); break;
                case ObstacleType.SpeedBump: Add(speedBump, t, Vector3.zero, 0); break;
                case ObstacleType.RumbleStrip: Add(rumbleStrip, t, Vector3.zero, 0); break;
                case ObstacleType.SlipperyRoad: Add(slipperyRoad, t, Vector3.zero, 0); break;
            }
        }

        static void Add(GameObject prefab, Transform parent, Vector3 local, float yaw)
        {
            if (prefab == null) return;
            var go = Instantiate(prefab, parent);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0) * prefab.transform.localRotation;
        }
    }
}
