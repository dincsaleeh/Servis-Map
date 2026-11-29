using UnityEngine;

namespace ServisMap.City
{
    /// <summary>
    /// Sahnede önemli bir yeri (okul, fabrika, stadyum, mahalle durağı…) işaretler.
    /// `ServisMap/Build City` otomatik ekler. Child "Curb" objesi aracın duracağı noktadır.
    /// </summary>
    public class CityPlace : MonoBehaviour
    {
        public string placeName;
        public PlaceKind kind;
        public string district;
        public Transform curb;

        void OnDrawGizmos()
        {
            if (curb == null) return;
            Gizmos.color = kind == PlaceKind.HomeStop ? new Color(0.2f, 0.6f, 1f, 0.6f) : new Color(1f, 0.8f, 0.1f, 0.8f);
            Gizmos.DrawWireSphere(curb.position, kind == PlaceKind.HomeStop ? 1.5f : 3f);
        }
    }
}
