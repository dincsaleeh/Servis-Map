using UnityEngine;

namespace ServisMap.City
{
    /// <summary>
    /// Mobil performans ayarları (City kök objesinde). Oyun başında ana kameraya uygulanır:
    ///  * "CityDetail" katmanı (sokak eşyaları, park etmiş arabalar, levhalar) <see cref="detailCullDistance"/> m'den sonra çizilmez
    ///  * "CityVegetation" katmanı (ağaçlar, çiçekler) <see cref="vegetationCullDistance"/> m'den sonra çizilmez
    ///  * Kamera uzak düzlemi <see cref="farClip"/> ile sınırlanır, sis bu mesafeden önce kapanacak şekilde ayarlanır
    /// Kamera başka bir ekip arkadaşının kodundaysa <see cref="applyToMainCamera"/> kapatılıp
    /// <see cref="Apply(Camera)"/> elle çağrılabilir.
    /// </summary>
    public class CityPerformance : MonoBehaviour
    {
        public bool applyToMainCamera = true;
        [Tooltip("Küçük sokak eşyaları için görünme mesafesi (m). Düşük cihazlarda 120-150.")]
        public float detailCullDistance = 180f;
        [Tooltip("Ağaçlar ve bitkiler için görünme mesafesi (m).")]
        public float vegetationCullDistance = 450f;
        [Tooltip("Kamera uzak düzlemi (m). 0 = dokunma.")]
        public float farClip = 1400f;
        [Tooltip("Sis, uzak düzlemden önce tamamen kapansın (pop-in gizlenir).")]
        public bool clampFogToFarClip = true;

        void Start()
        {
            if (applyToMainCamera && Camera.main != null) Apply(Camera.main);
        }

        public void Apply(Camera cam)
        {
            if (cam == null) return;
            var d = cam.layerCullDistances;
            if (d == null || d.Length != 32) d = new float[32];
            int detail = LayerMask.NameToLayer("CityDetail"), veg = LayerMask.NameToLayer("CityVegetation");
            if (detail >= 0) d[detail] = detailCullDistance;
            if (veg >= 0) d[veg] = vegetationCullDistance;
            cam.layerCullDistances = d;
            cam.layerCullSpherical = true;
            if (farClip > 0f) cam.farClipPlane = farClip;
            if (clampFogToFarClip && RenderSettings.fog && RenderSettings.fogEndDistance > cam.farClipPlane * 0.95f)
            {
                RenderSettings.fogEndDistance = cam.farClipPlane * 0.95f;
                RenderSettings.fogStartDistance = Mathf.Min(RenderSettings.fogStartDistance, RenderSettings.fogEndDistance * 0.4f);
            }
        }
    }
}
