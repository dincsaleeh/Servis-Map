using UnityEngine;

namespace ServisMap.Levels
{
    /// <summary>
    /// Level'in günün saati ve hava durumunu sahneye uygular: güneş açısı/rengi/şiddeti, ortam ışığı, sis.
    /// Yağmur partikülü/ıslak yol shader'ı pakette yok; yağmurda yalnızca ışık ve sis değişir.
    /// (Yağmur efekti eklenecekse <see cref="Weather"/> değerine bakılabilir.)
    /// </summary>
    public static class LevelEnvironment
    {
        public static void Apply(LevelData level, Light sun = null)
        {
            if (level == null) return;
            if (sun == null) sun = RenderSettings.sun;
            float pitch, intensity; Color color, ambient;
            switch (level.timeOfDay)
            {
                case TimeOfDay.Morning: pitch = 25f; intensity = 1.05f; color = new Color(1f, 0.92f, 0.8f); ambient = new Color(0.62f, 0.66f, 0.72f); break;
                case TimeOfDay.Noon: pitch = 60f; intensity = 1.25f; color = new Color(1f, 0.97f, 0.92f); ambient = new Color(0.7f, 0.73f, 0.78f); break;
                case TimeOfDay.Evening: pitch = 10f; intensity = 0.85f; color = new Color(1f, 0.68f, 0.45f); ambient = new Color(0.5f, 0.45f, 0.5f); break;
                default: pitch = 35f; intensity = 0.12f; color = new Color(0.55f, 0.65f, 1f); ambient = new Color(0.08f, 0.1f, 0.16f); break;
            }
            float fogEnd = 3000f; Color fogColor = new Color(0.74f, 0.8f, 0.86f);
            if (level.weather != Weather.Clear)
            {
                bool heavy = level.weather == Weather.HeavyRain;
                intensity *= heavy ? 0.45f : 0.6f;
                ambient *= 0.8f;
                color = Color.Lerp(color, new Color(0.75f, 0.8f, 0.9f), 0.6f);
                fogEnd = heavy ? 350f : 700f;
                fogColor = new Color(0.55f, 0.58f, 0.62f);
            }
            if (level.timeOfDay == TimeOfDay.Night) fogColor *= 0.15f;
            // mobil: sis kameranın uzak düzleminden önce kapansın (CityPerformance farClip)
            var cam = Camera.main;
            if (cam != null) fogEnd = Mathf.Min(fogEnd, cam.farClipPlane * 0.95f);

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(pitch, -35f, 0f);
                sun.intensity = intensity;
                sun.color = color;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = Mathf.Min(150f, fogEnd * 0.2f);
            RenderSettings.fogEndDistance = fogEnd;
            RenderSettings.fogColor = fogColor;
        }
    }
}
