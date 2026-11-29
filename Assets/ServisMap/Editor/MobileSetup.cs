using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ServisMap.EditorTools
{
    /// <summary>
    /// Mobil için tek seferlik proje ayarları. İkisi de geri alınabilir ve yalnızca ayar/.meta dosyalarını değiştirir.
    /// </summary>
    public static class MobileSetup
    {
        static readonly string[] RpAssets = { "Assets/Settings/Mobile_RPAsset.asset", "Assets/Settings/PC_RPAsset.asset" };
        static readonly string[] TextureFolders = { "Assets/Idyllic Fantasy Nature", "Assets/POLYGON city pack", "Assets/BrokenVector" };

        /// <summary>
        /// DENEYSEL — varsayılan olarak KAPALI. GPU Resident Drawer aynı prefabın binlerce kopyasını GPU'da toplu çizer
        /// (Forward+ ve BatchRendererGroup varyantları gerekir). Bu projede (Unity 6000.6.10f1, DX12 Editor) açıldığında
        /// Editor'da kameradan görüntü alma sırasında uzun süreli donma gözlendi; bu yüzden kapalı bırakıldı.
        /// Mobil cihazda denemek isteyen önce ayrı bir dalda açıp Vulkan/Metal cihazda profil almalı.
        /// </summary>
        [MenuItem("ServisMap/Mobile/Experimental - Enable GPU Resident Drawer", priority = 62)]
        public static void ConfigureUrp()
        {
            foreach (var path in RpAssets)
            {
                var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (a == null) continue;
                a.gpuResidentDrawerMode = GPUResidentDrawerMode.InstancedDrawing;
                a.useSRPBatcher = true;
                var so = new SerializedObject(a);
                var list = so.FindProperty("m_RendererDataList");
                for (int i = 0; i < list.arraySize; i++)
                {
                    var rd = list.GetArrayElementAtIndex(i).objectReferenceValue as UniversalRendererData;
                    if (rd == null) continue;
                    rd.renderingMode = RenderingMode.ForwardPlus;
                    EditorUtility.SetDirty(rd);
                }
                EditorUtility.SetDirty(a);
            }
            var gs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var brg = gs.FindProperty("m_BrgStripping");
            if (brg != null) { brg.intValue = 2; gs.ApplyModifiedPropertiesWithoutUndo(); } // Keep All
            // GPU Resident Drawer statik birleştirilmiş meshleri desteklemez
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.Android, false);
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.iOS, false);
            AssetDatabase.SaveAssets();
            Debug.Log("[ServisMap] URP: GPU Resident Drawer açık, Forward+, BRG varyantları korunuyor, mobilde static batching kapalı.");
        }

        /// <summary>
        /// Android ve iOS için doku boyutu sınırı (1024). PC/Editor görüntüsü değişmez; yalnızca mobil build'de
        /// bellek ve indirme boyutu ciddi şekilde düşer (Idyllic paketindeki 4K dokular).
        /// </summary>
        [MenuItem("ServisMap/Mobile/Limit Textures (Android+iOS 1024)", priority = 61)]
        public static void LimitTextures()
        {
            int changed = 0;
            var paths = new List<string>();
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", TextureFolders)) paths.Add(AssetDatabase.GUIDToAssetPath(g));
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in paths)
                {
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                    bool dirty = false;
                    foreach (var platform in new[] { "Android", "iPhone" })
                    {
                        var s = ti.GetPlatformTextureSettings(platform);
                        if (s.overridden && s.maxTextureSize <= 1024) continue;
                        s.overridden = true;
                        s.maxTextureSize = Mathf.Min(1024, ti.maxTextureSize);
                        s.format = TextureImporterFormat.Automatic;
                        s.textureCompression = TextureImporterCompression.Compressed;
                        ti.SetPlatformTextureSettings(s);
                        dirty = true;
                    }
                    if (dirty) { ti.SaveAndReimport(); changed++; }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            Debug.Log($"[ServisMap] Mobil doku sınırı uygulandı: {changed} doku (Android/iOS en fazla 1024).");
        }
    }
}
