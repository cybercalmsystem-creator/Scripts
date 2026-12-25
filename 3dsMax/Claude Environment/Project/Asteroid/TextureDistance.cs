using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Texture quality by distance (Unity: mipmap streaming). Near objects have their textures at full size, far ones at 1/2, 1/4,
// 1/8 ... of it; Unity chooses by the distance to the camera and keeps only what is needed in the memory of the graphics card.
// Tools > Space of War > Texture Quality By Distance: switches it on for all textures of objects (new ones too: run it again).
// Pictures of the HUD, menus, effects and the sky are left alone: they have no distance.
[InitializeOnLoad]
public static class TextureDistance
{
    const string Order = "Logs/texture_order.txt";
    static readonly string[] Folders = { "Assets/Angar", "Assets/Asteroids", "Assets/Big_Ship", "Assets/Portal", "Assets/Ships" };
    const int BudgetMb = 1024, SmallestLevel = 5;       // limit for all textures, more than the game needs: near objects are never cut; far objects go down to 1/32 of the size

    // larger ones (portal, big_ship, the ship itself) stay in the memory: loading one again took 30 ms, a jerk in the fight.
    // The graphics card still draws them in a smaller size when they are far away.
    const int Largest = 1024;

    static TextureDistance() { if (!Application.isBatchMode) EditorApplication.delayCall += () => { if (!File.Exists(Order) || EditorApplication.isPlayingOrWillChangePlaymode) return; File.Delete(Order); Apply(); }; }

    [MenuItem("Tools/Space of War/Texture Quality By Distance")]
    static void Apply()
    {
        int changed = 0, all = 0; var sb = new StringBuilder();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", Folders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path); bool stream = t == null || Mathf.Max(t.width, t.height) <= Largest;
                all++; if (ti.streamingMipmaps == stream && ti.mipmapEnabled) continue;
                ti.mipmapEnabled = true; ti.streamingMipmaps = stream; ti.SaveAndReimport(); changed++;
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }

        // Unity compares the size of the texture on the surface with the distance: every mesh has to know that size
        int meshes = 0, blind = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { "Assets/Asteroids/Meshes" }).Distinct())
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                if (o is Mesh m)
                {
                    float was = m.GetUVDistributionMetric(0); m.RecalculateUVDistributionMetrics(); float now = m.GetUVDistributionMetric(0);
                    if (!Mathf.Approximately(was, now)) { EditorUtility.SetDirty(m); meshes++; }
                    if (now <= 0f) blind++;
                    if (sb.Length < 200) sb.Append($" {m.name} {was:G3}->{now:G3}");
                }

        // all quality levels
        var q = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]); var levels = q.FindProperty("m_QualitySettings");
        for (int i = 0; i < levels.arraySize; i++)
        {
            var l = levels.GetArrayElementAtIndex(i);
            l.FindPropertyRelative("streamingMipmapsActive").boolValue = true; l.FindPropertyRelative("streamingMipmapsAddAllCameras").boolValue = true;
            l.FindPropertyRelative("streamingMipmapsMemoryBudget").floatValue = BudgetMb; l.FindPropertyRelative("streamingMipmapsMaxLevelReduction").intValue = SmallestLevel;
        }
        q.ApplyModifiedProperties(); AssetDatabase.SaveAssets();
        Debug.Log($"[TextureDistance] {all} textures, {changed} changed; meshes measured {meshes}, without a size {blind}:{sb}; in play mode {EditorSettings.enableTextureStreamingInPlayMode}; active {QualitySettings.streamingMipmapsActive}, budget {QualitySettings.streamingMipmapsMemoryBudget} MB, down to level {QualitySettings.streamingMipmapsMaxLevelReduction}");
    }
}
