using System.IO;
using UnityEditor;
using UnityEngine;

namespace ServisMap.EditorTools
{
    /// <summary>
    /// Sahneden PNG ekran görüntüsü alan yardımcı (önizleme ve dokümantasyon için).
    /// Geçici bir kamera oluşturur, RenderTexture'a çizer ve dosyaya yazar.
    /// </summary>
    public static class CityCapture
    {
        /// <summary>City.unity açıkken proje kökündeki Screenshots/ klasörüne önizleme görüntüleri kaydeder.</summary>
        [MenuItem("ServisMap/Capture Screenshots", priority = 40)]
        public static void CaptureSet()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
            if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            try
            {
                Capture(Path.Combine(dir, "01_sehir_ustten.png"), new Vector3(0, 2000, -40), new Vector3(0, 0, -40), 60, true, 700, 2000, 2000);
            }
            finally { RenderSettings.fog = fog; }
            Capture(Path.Combine(dir, "02_sehir_perspektif.png"), new Vector3(-250, 620, -1250), new Vector3(0, 0, -80), 50, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "03_merkez_gokdelenler.png"), new Vector3(-60, 70, -170), new Vector3(20, 10, 0), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "04_mahalle.png"), new Vector3(-520, 45, -300), new Vector3(-440, 0, -220), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "05_sokak_seviyesi.png"), new Vector3(81.25f, 2.2f, -60f), new Vector3(81.25f, 2f, 0f), 60, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "06_kavsak.png"), new Vector3(66, 7, 62), new Vector3(80, 1.5f, 80), 60, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "07_nehir_kopruler.png"), new Vector3(-180, 75, -110), new Vector3(-280, 0, 20), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "08_kopru_sokak.png"), new Vector3(-335f, 3f, 81.25f), new Vector3(-220f, 1.5f, 81.25f), 60, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "09_sahil_deniz.png"), new Vector3(120, 45, -560), new Vector3(-60, 0, -700), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "10_gol_bati.png"), new Vector3(-640, 90, 40), new Vector3(-840, 0, 160), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "11_goletli_park.png"), new Vector3(40, 95, -75), new Vector3(40, 0, -40), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "12_sanayi_kuzeydogu.png"), new Vector3(200, 170, 160), new Vector3(400, 0, 400), 55, false, 0, 1920, 1080);
            Capture(Path.Combine(dir, "13_etkinlik_alanlari_sahil.png"), new Vector3(-100, 130, -360), new Vector3(-60, 0, -560), 55, false, 0, 1920, 1080);
            int k = 14;
            foreach (var name in new[] { "Okul 1", "Stadyum", "Hastane" })
            {
                var go = GameObject.Find(name);
                var cp = go != null ? go.GetComponent<ServisMap.City.CityPlace>() : null;
                if (cp == null || cp.curb == null) continue;
                var walk = go.transform.position; var curb = cp.curb.position;
                var dir2 = curb - walk; dir2.y = 0; dir2.Normalize();
                Capture(Path.Combine(dir, $"{k++:00}_{name.Replace(" ", "_").ToLowerInvariant()}.png"),
                    curb + dir2 * 8f + Vector3.up * 4f - Vector3.Cross(dir2, Vector3.up) * 6f, walk + Vector3.up * 2.5f - dir2 * 6f, 60, false, 0, 1920, 1080);
            }
            Debug.Log("[ServisMap] Ekran görüntüleri: " + dir);
        }

        public static string Capture(string path, Vector3 position, Vector3 lookAt,
            float fov = 60f, bool ortho = false, float orthoSize = 100f,
            int width = 1920, int height = 1080, float farClip = 2600f)
        {
            var go = new GameObject("__CaptureCam") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                // Oyundaki gibi katman bazlı gizleme: tek karede tüm şehri çizip GPU'yu zaman aşımına sokmasın
                var perf = Object.FindAnyObjectByType<ServisMap.City.CityPerformance>();
                var d = new float[32];
                int detail = LayerMask.NameToLayer("CityDetail"), veg = LayerMask.NameToLayer("CityVegetation");
                if (detail >= 0) d[detail] = perf != null ? perf.detailCullDistance * 1.5f : 270f;
                if (veg >= 0) d[veg] = perf != null ? perf.vegetationCullDistance * 1.5f : 650f;
                cam.layerCullDistances = d; cam.layerCullSpherical = true;
                cam.transform.position = position;
                cam.transform.LookAt(lookAt, Vector3.up);
                if (Mathf.Abs(Vector3.Dot((lookAt - position).normalized, Vector3.up)) > 0.99f)
                    cam.transform.rotation = Quaternion.LookRotation(lookAt - position, Vector3.forward);
                cam.fieldOfView = fov;
                cam.orthographic = ortho;
                cam.orthographicSize = orthoSize;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = farClip;
                cam.clearFlags = CameraClearFlags.Skybox;

                var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
                return path;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
