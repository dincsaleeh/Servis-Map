using UnityEngine;

namespace ServisMap.Levels
{
    /// <summary>
    /// Sahnede seçili level'in rotasını, duraklarını, varışını ve engellerini Gizmo olarak çizer.
    /// Sadece görselleştirme yapar (oyun sırasında hiçbir şey oluşturmaz). Menü: ServisMap/Level Preview.
    /// Gizmo renkleri: yeşil = başlangıç, mavi = durak (üstünde sıra no + yolcu), kırmızı = varış,
    /// sarı çizgi = önerilen rota, engeller türüne göre (bkz. <see cref="ObstacleMarker.GizmoColor"/>).
    /// </summary>
    [ExecuteAlways]
    public class LevelPreview : MonoBehaviour
    {
        public LevelCatalog catalog;
        [Range(1, 100)] public int levelNumber = 1;
        [Tooltip("Boş değilse catalog/levelNumber yerine bu çizilir.")]
        public LevelData levelOverride;
        public bool drawRoute = true;
        public bool drawLabels = true;
        public float markerScale = 1f;

        public LevelData Level => levelOverride != null ? levelOverride : catalog != null ? catalog.Get(levelNumber) : null;

        void OnDrawGizmos()
        {
            var l = Level;
            if (l == null) return;
            float s = markerScale;

            if (drawRoute && l.routePath != null && l.routePath.Count > 1)
            {
                Gizmos.color = new Color(1f, 0.9f, 0.1f, 1f);
                for (int i = 1; i < l.routePath.Count; i++)
                {
                    var a = l.routePath[i - 1] + Vector3.up * 0.6f; var b = l.routePath[i] + Vector3.up * 0.6f;
                    Gizmos.DrawLine(a, b);
                    Gizmos.DrawLine(a + Vector3.up * 0.15f, b + Vector3.up * 0.15f);
                }
            }

            Point(l.start.position, l.start.yaw, new Color(0.2f, 0.95f, 0.3f), 6f * s, drawLabels ? "BAŞLANGIÇ\n" + l.start.label : null);
            for (int i = 0; i < l.stops.Count; i++)
            {
                var st = l.stops[i];
                Point(st.position, st.yaw, new Color(0.2f, 0.6f, 1f), Mathf.Max(3f, st.radius) * s,
                    drawLabels ? $"{i + 1}. {st.label}\n{st.passengers} yolcu" : null);
            }
            Point(l.destination.position, l.destination.yaw, new Color(1f, 0.25f, 0.2f), 7f * s, drawLabels ? "VARIŞ\n" + l.destination.label : null);

            foreach (var o in l.obstacles)
            {
                var c = ObstacleMarker.GizmoColor(o.type);
                Gizmos.matrix = Matrix4x4.TRS(o.position, Quaternion.Euler(0, o.yaw, 0), Vector3.one);
                Gizmos.color = new Color(c.r, c.g, c.b, 0.55f);
                Gizmos.DrawCube(new Vector3(0, 0.4f, 0), new Vector3(o.size.x, 0.8f, o.size.y));
                Gizmos.color = c;
                Gizmos.DrawWireCube(new Vector3(0, 0.4f, 0), new Vector3(o.size.x, 0.8f, o.size.y));
                Gizmos.DrawLine(Vector3.zero, Vector3.up * 5f * s);
                Gizmos.matrix = Matrix4x4.identity;
                Gizmos.DrawSphere(o.position + Vector3.up * 5f * s, 1f * s);
#if UNITY_EDITOR
                if (drawLabels) Label(o.position + Vector3.up * 6.5f * s, ObstacleName(o.type), c);
#endif
            }
        }

        void Point(Vector3 p, float yaw, Color c, float r, string label)
        {
            Gizmos.color = c;
            Gizmos.DrawWireSphere(p, r);
            Gizmos.DrawLine(p, p + Vector3.up * 12f * markerScale);
            Gizmos.DrawSphere(p + Vector3.up * 12f * markerScale, 1.6f * markerScale);
            Gizmos.DrawRay(p + Vector3.up * 0.5f, Quaternion.Euler(0, yaw, 0) * Vector3.forward * r * 1.5f);
#if UNITY_EDITOR
            if (label != null) Label(p + Vector3.up * 14.5f * markerScale, label, c);
#endif
        }

        public static string ObstacleName(ObstacleType t)
        {
            switch (t)
            {
                case ObstacleType.Pothole: return "Çukur";
                case ObstacleType.SpeedBump: return "Tümsek";
                case ObstacleType.Barricade: return "Barikat";
                case ObstacleType.RumbleStrip: return "Kasis";
                case ObstacleType.RoadWork: return "Yol çalışması";
                default: return "Kaygan zemin";
            }
        }

#if UNITY_EDITOR
        static GUIStyle style;
        static void Label(Vector3 p, string text, Color c)
        {
            if (style == null) style = new GUIStyle(UnityEditor.EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
            style.normal.textColor = Color.Lerp(c, Color.white, 0.35f);
            UnityEditor.Handles.Label(p, text, style);
        }
#endif
    }
}
