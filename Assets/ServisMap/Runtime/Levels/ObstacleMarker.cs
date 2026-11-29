using System;
using UnityEngine;
using UnityEngine.Events;

namespace ServisMap.Levels
{
    /// <summary>
    /// Yol üzerindeki engel. Yerel eksenler: Z = yol yönü (aracın gidiş yönü), X = yolun enine.
    /// <see cref="size"/>.x enine, .y boyuna uzunluktur.
    ///
    /// * Trigger BoxCollider: araç engel alanına girince <see cref="onVehicleEnter"/> çalışır
    ///   (örn. tümsekte sarsıntı, kaygan zeminde tutuş düşürme — bunlar araç kontrol koduna aittir).
    /// * Barikat ve yol çalışması ayrıca katı (trigger olmayan) bir collider ile şeridi fiziksel olarak kapatır.
    /// * Görsel: <see cref="ObstacleVisualSet"/> içindeki prefablar (yalnızca asset paketinde karşılığı olanlar).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class ObstacleMarker : MonoBehaviour
    {
        [Serializable] public class ObstacleEvent : UnityEvent<ObstacleMarker, Collider> { }

        public ObstacleType type;
        public Vector2 size = new Vector2(2, 1);
        public string vehicleTag = "Player";
        public ObstacleEvent onVehicleEnter = new ObstacleEvent();
        public ObstacleEvent onVehicleExit = new ObstacleEvent();

        /// <summary>Barikat ve yol çalışması aracı fiziksel olarak durdurur.</summary>
        public bool IsSolid => type == ObstacleType.Barricade || type == ObstacleType.RoadWork;

        public void Setup(ObstacleInfo info, ObstacleVisualSet visuals)
        {
            type = info.type; size = info.size;
            transform.SetPositionAndRotation(info.position, Quaternion.Euler(0, info.yaw, 0));
            var trigger = GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(size.x, 2f, size.y);
            trigger.center = new Vector3(0, 1f, 0);
            if (IsSolid)
            {
                var solid = new GameObject("Solid").AddComponent<BoxCollider>();
                solid.transform.SetParent(transform, false);
                solid.size = new Vector3(size.x, 1.2f, Mathf.Max(0.6f, size.y));
                solid.center = new Vector3(0, 0.6f, 0);
            }
            if (visuals != null) visuals.Build(this);
        }

        bool IsVehicle(Collider other)
        {
            if (string.IsNullOrEmpty(vehicleTag)) return true;
            if (other.CompareTag(vehicleTag)) return true;
            return other.attachedRigidbody != null && other.attachedRigidbody.CompareTag(vehicleTag);
        }

        void OnTriggerEnter(Collider other) { if (IsVehicle(other)) onVehicleEnter.Invoke(this, other); }
        void OnTriggerExit(Collider other) { if (IsVehicle(other)) onVehicleExit.Invoke(this, other); }

        public static Color GizmoColor(ObstacleType t)
        {
            switch (t)
            {
                case ObstacleType.Pothole: return new Color(0.45f, 0.25f, 0.1f);
                case ObstacleType.SpeedBump: return new Color(1f, 0.85f, 0.1f);
                case ObstacleType.Barricade: return new Color(1f, 0.2f, 0.15f);
                case ObstacleType.RumbleStrip: return new Color(1f, 0.55f, 0.1f);
                case ObstacleType.RoadWork: return new Color(1f, 0.45f, 0f);
                default: return new Color(0.3f, 0.8f, 1f);
            }
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            var c = GizmoColor(type);
            Gizmos.color = new Color(c.r, c.g, c.b, 0.35f);
            Gizmos.DrawCube(new Vector3(0, 0.15f, 0), new Vector3(size.x, 0.3f, size.y));
            Gizmos.color = c;
            Gizmos.DrawWireCube(new Vector3(0, 0.15f, 0), new Vector3(size.x, 0.3f, size.y));
        }
    }
}
