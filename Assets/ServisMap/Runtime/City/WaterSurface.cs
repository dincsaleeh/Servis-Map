using UnityEngine;

namespace ServisMap.City
{
    /// <summary>
    /// Su yüzeylerinin (deniz, nehir, göller) normal dokusunu yavaşça kaydırır. Çalışma anında tek bir
    /// materyal kopyası oluşturup tüm alt su objelerine verir (asset'teki materyal değişmez). Çok ucuzdur.
    /// </summary>
    public class WaterSurface : MonoBehaviour
    {
        public Vector2 speed = new Vector2(0.012f, 0.008f);
        Material runtimeMat;

        void Start()
        {
            var renderers = GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0 || renderers[0].sharedMaterial == null) return;
            runtimeMat = new Material(renderers[0].sharedMaterial) { name = "Water (runtime)" };
            foreach (var r in renderers) r.sharedMaterial = runtimeMat;
        }

        void Update()
        {
            if (runtimeMat != null) runtimeMat.SetTextureOffset("_BaseMap", speed * Time.time);
        }

        void OnDestroy()
        {
            if (runtimeMat != null) Destroy(runtimeMat);
        }
    }
}
