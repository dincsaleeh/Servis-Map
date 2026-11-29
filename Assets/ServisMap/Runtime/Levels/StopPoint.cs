using System;
using UnityEngine;
using UnityEngine.Events;

namespace ServisMap.Levels
{
    /// <summary>
    /// Rota noktası: başlangıç, yolcu durağı veya varış. <see cref="LevelLoader"/> LevelData'dan oluşturur.
    /// Trigger collider taşır; araç (varsayılan "Player" tag'li collider/rigidbody) girince olay yayınlar.
    /// Yolcu sayacı, bekleme süresi, UI vb. oyun mantığı ekip arkadaşlarının kodundadır — bu sınıf
    /// yalnızca "araç durağa girdi/çıktı" bilgisini verir.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class StopPoint : MonoBehaviour
    {
        public enum Role { Start, Stop, Destination }

        [Serializable] public class StopEvent : UnityEvent<StopPoint, Collider> { }

        public Role role = Role.Stop;
        [Tooltip("Durak sırası (0'dan başlar). Başlangıç = -1, varış = stops.Count.")]
        public int order;
        public string label;
        [Tooltip("Gidişte binecek, dönüşte inecek yolcu sayısı.")]
        public int passengers;
        public float dwellSeconds;
        [Tooltip("Bu tag'e sahip collider'lar (veya rigidbody'leri) araç sayılır. Boşsa her collider.")]
        public string vehicleTag = "Player";

        public StopEvent onVehicleEnter = new StopEvent();
        public StopEvent onVehicleExit = new StopEvent();

        /// <summary>Durak tamamlandı mı (oyun kodu işaretler; önizleme rengi için).</summary>
        public bool completed;

        public float Radius
        {
            get => GetComponent<SphereCollider>().radius;
            set { var c = GetComponent<SphereCollider>(); c.radius = value; c.isTrigger = true; }
        }

        void Reset()
        {
            var c = GetComponent<SphereCollider>(); c.isTrigger = true; c.radius = 4f;
        }

        bool IsVehicle(Collider other)
        {
            if (string.IsNullOrEmpty(vehicleTag)) return true;
            if (other.CompareTag(vehicleTag)) return true;
            return other.attachedRigidbody != null && other.attachedRigidbody.CompareTag(vehicleTag);
        }

        void OnTriggerEnter(Collider other) { if (IsVehicle(other)) onVehicleEnter.Invoke(this, other); }
        void OnTriggerExit(Collider other) { if (IsVehicle(other)) onVehicleExit.Invoke(this, other); }

        void OnDrawGizmos()
        {
            Gizmos.color = role == Role.Start ? new Color(0.2f, 0.9f, 0.3f, 0.8f)
                         : role == Role.Destination ? new Color(1f, 0.25f, 0.2f, 0.8f)
                         : completed ? new Color(0.5f, 0.5f, 0.5f, 0.6f) : new Color(0.2f, 0.6f, 1f, 0.8f);
            var c = GetComponent<SphereCollider>();
            Gizmos.DrawWireSphere(transform.position, c != null ? c.radius : 4f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 6f);
            Gizmos.DrawRay(transform.position + Vector3.up * 0.3f, transform.forward * 4f);
        }
    }
}
