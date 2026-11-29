using ServisMap.Levels;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ServisMap.EditorTools
{
    /// <summary>LevelPreview için inspector (önceki/sonraki level, sahnede odaklan) ve menü.</summary>
    [CustomEditor(typeof(LevelPreview))]
    public class LevelPreviewEditor : Editor
    {
        [MenuItem("ServisMap/Level Preview", priority = 20)]
        public static void CreateOrSelect()
        {
            if (EditorSceneManager.GetActiveScene().path != CityBuilder.ScenePath && System.IO.File.Exists(CityBuilder.ScenePath))
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(CityBuilder.ScenePath);
            }
            var p = Object.FindAnyObjectByType<LevelPreview>();
            if (p == null)
            {
                p = new GameObject("LevelPreview").AddComponent<LevelPreview>();
                p.catalog = AssetDatabase.LoadAssetAtPath<LevelCatalog>(LevelGenerator.CatalogPath);
                p.markerScale = 1.5f;
                EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
            }
            Selection.activeObject = p;
            Frame(p);
        }

        public override void OnInspectorGUI()
        {
            var p = (LevelPreview)target;
            DrawDefaultInspector();
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("◀ Önceki")) { Undo.RecordObject(p, "Level"); p.levelNumber = Mathf.Max(1, p.levelNumber - 1); Frame(p); }
                if (GUILayout.Button("Odaklan")) Frame(p);
                if (GUILayout.Button("Sonraki ▶")) { Undo.RecordObject(p, "Level"); p.levelNumber = Mathf.Min(100, p.levelNumber + 1); Frame(p); }
            }
            var l = p.Level;
            if (l == null) { EditorGUILayout.HelpBox("Catalog yok. Önce ServisMap/Generate Levels çalıştırın.", MessageType.Warning); return; }
            EditorGUILayout.LabelField(l.displayName, EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(l.description, MessageType.None);
            EditorGUILayout.LabelField("Durak / yolcu", $"{l.stops.Count} / {l.TotalPassengers}");
            EditorGUILayout.LabelField("Rota", $"{l.routeLengthMeters:F0} m, ideal {l.idealDriveSeconds:F0} sn × {l.timeSlackFactor:F2} → limit {l.timeLimitSeconds:F0} sn");
            EditorGUILayout.LabelField("Engel", l.obstacles.Count.ToString());
            if (GUILayout.Button("LevelData'yı seç")) Selection.activeObject = l;
        }

        public static void Frame(LevelPreview p)
        {
            var l = p.Level; var sv = SceneView.lastActiveSceneView;
            if (l == null || sv == null) return;
            var b = new Bounds(l.start.position, Vector3.one);
            foreach (var v in l.routePath) b.Encapsulate(v);
            b.Encapsulate(l.destination.position);
            b.Expand(40f);
            sv.Frame(b, false);
            sv.Repaint();
        }
    }
}
