using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Places the asteroid prefabs (Assets/Asteroids/Prefabs) in the open scene: a sphere around the portal, evenly on all sides, hollow inside.
// Free of rocks: the portal and the room to turn round it, the straight way between the two hangars, the stations.
// Tools > Space of War > Place Asteroids. A new run replaces the old "Asteroid field". The scene is NOT saved: press Ctrl+S.
[InitializeOnLoad]
public static class AsteroidField
{
    const string FieldName = "Asteroid field", Order = "Logs/field_order.txt";
    const int Count = 120, Seed = 2026;
    const float Radius = 400f, Depth = 60f;      // the sphere, metres from the portal; every rock up to so much nearer or farther
    const float Uneven = 5f;                     // degrees off the even pattern, so that it does not look like a grid
    const float Lane = 65f;                      // free on every side of the line between the hangars
    const float StationRoom = 70f, PortalRoom = 60f, Gap = 22f;

    static AsteroidField() { if (!Application.isBatchMode) EditorApplication.delayCall += () => { if (!File.Exists(Order) || EditorApplication.isPlayingOrWillChangePlaymode) return; string d = File.ReadAllText(Order).Trim(); File.Delete(Order); if (d == "place") Place(); if (d == "shader") AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(Shader.Find("Universal Render Pipeline/Lit")), ImportAssetOptions.ForceUpdate); bool was = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false; try { Look(); } finally { ShaderUtil.allowAsyncCompilation = was; } }; }

    [MenuItem("Tools/Space of War/Place Asteroids")]
    static void Place()
    {
        var battle = Object.FindAnyObjectByType<TeamBattle>(); var portal = GameObject.Find("portal"); if (battle == null || portal == null) { Debug.LogWarning("[AsteroidField] No TeamBattle or portal in the open scene."); return; }
        var prefabs = new List<GameObject>(); for (int i = 1; i <= 30; i++) { var p = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Asteroids/Prefabs/asteroid_{i:00}.prefab"); if (p != null) prefabs.Add(p); }
        var main = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Asteroids/Prefabs/asteroid_main.prefab"); if (prefabs.Count == 0 || main == null) { Debug.LogWarning("[AsteroidField] No asteroid prefabs."); return; }

        Vector3 c = portal.transform.position, a = battle.BlueFrame.exitPoint, b = battle.RedFrame.exitPoint; Vector3 way = (b - a).normalized; a -= way * 60; b += way * 60;
        var pr = portal.GetComponentInChildren<Renderer>().bounds; float portalR = Mathf.Max(pr.extents.x, Mathf.Max(pr.extents.y, pr.extents.z));
        var stations = new List<Bounds>(); foreach (var g in SceneManager.GetActiveScene().GetRootGameObjects()) if (g.name.StartsWith("big_ship")) stations.Add(g.GetComponentInChildren<Renderer>().bounds);

        var old = GameObject.Find(FieldName); if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject(FieldName); Undo.RegisterCreatedObjectUndo(root, "Place asteroids"); root.transform.position = c; EditorSceneManager.MarkSceneDirty(root.scene);
        var rnd = new System.Random(Seed); float F(float x, float y) => x + (y - x) * (float)rnd.NextDouble();
        // even points on a sphere (golden angle); neighbours in size lie far from each other
        Vector3 OnSphere(int i, float off) { int k = i * 47 % Count; float y = 1f - 2f * (k + 0.5f) / Count, r = Mathf.Sqrt(1f - y * y), g = k * 2.39996323f; Vector3 d = new Vector3(Mathf.Cos(g) * r, y, Mathf.Sin(g) * r); return Quaternion.AngleAxis(F(-off, off), Vector3.up) * Quaternion.AngleAxis(F(-off, off), Vector3.right) * Quaternion.AngleAxis(F(-off, off), Vector3.forward) * d * (Radius + F(-Depth, Depth)); }
        var done = new List<(Vector3 p, float r)>(); int tries = 0;

        bool Put(GameObject prefab, Vector3 at, float k)
        {
            var lg = prefab.GetComponent<LODGroup>(); float r = 0; var mb = prefab.GetComponentInChildren<MeshFilter>().sharedMesh.bounds; r = (mb.center.magnitude + mb.extents.magnitude * 0.8f) * k;
            if ((at - c).magnitude < portalR + PortalRoom + r) return false;
            Vector3 along = a + way * Mathf.Clamp(Vector3.Dot(at - a, way), 0, (b - a).magnitude); if ((at - along).magnitude < Lane + r) return false;
            foreach (var s in stations) if (Mathf.Sqrt(s.SqrDistance(at)) < StationRoom + r) return false;
            foreach (var o in done) if ((o.p - at).magnitude < o.r + r + Gap) return false;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform); g.transform.SetPositionAndRotation(at, Quaternion.Euler(F(0, 360), F(0, 360), F(0, 360))); g.transform.localScale = Vector3.one * k; done.Add((at, r)); return true;
        }

        // three giants, then the rest from large to small; a place that is taken or must stay free is moved a little further each time
        for (int i = 0; i < Count; i++)
        {
            float k = i < 3 ? new[] { 1.9f, 1.4f, 1.1f }[i] : Mathf.Lerp(1.9f, 0.35f, Mathf.Sqrt((float)i / Count)) * F(0.8f, 1.2f);
            for (int t = 0; t < 60; t++) { tries++; if (Put(i < 3 ? main : prefabs[(i - 3) % prefabs.Count], c + OnSphere(i, Uneven + t * 0.7f), k)) break; }
        }
        float near = 1e9f, far = 0f, wayNear = 1e9f; foreach (var o in done) { near = Mathf.Min(near, (o.p - c).magnitude - o.r); far = Mathf.Max(far, (o.p - c).magnitude + o.r); wayNear = Mathf.Min(wayNear, (o.p - (a + way * Mathf.Clamp(Vector3.Dot(o.p - a, way), 0, (b - a).magnitude))).magnitude - o.r); }
        Debug.Log($"[AsteroidField] {done.Count} asteroids in {tries} tries; nearest to the portal's centre {near:F0} m, farthest {far:F0} m (portal {portalR:F0} m), to the way between the hangars {wayNear:F0} m. The scene is not saved.");
    }

    // pictures: from the blue hangar's exit, from beside the portal, from above
    static void Look()
    {
        var t = Object.FindAnyObjectByType<TeamBattle>(); var g = new GameObject("tmp look") { hideFlags = HideFlags.HideAndDontSave }; var cam = g.AddComponent<Camera>(); cam.CopyFrom(Camera.main); cam.farClipPlane = 6000; Directory.CreateDirectory("Logs/shots");
        void Shot(Vector3 p, Quaternion q, float fov, string n)
        {
            g.transform.SetPositionAndRotation(p, q); cam.fieldOfView = fov; var rt = new RenderTexture(1500, 840, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render(); cam.Render(); RenderTexture.active = rt; var x = new Texture2D(1500, 840, TextureFormat.RGB24, false); x.ReadPixels(new Rect(0, 0, 1500, 840), 0, 0); File.WriteAllBytes("Logs/shots/field_" + n + ".png", x.EncodeToPNG()); RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(x);
        }
        try
        {
            Vector3 e = t.BlueFrame.exitPoint, f = t.BlueFrame.forward; Shot(e + f * 20, Quaternion.LookRotation(f), 50, "start"); Vector3 s = Vector3.Cross(Vector3.up, f);
            Shot(-f * 260 + s * 60 + Vector3.up * 40, Quaternion.LookRotation(f + s * 0.9f), 60, "side"); Shot(Vector3.up * 1900, Quaternion.LookRotation(Vector3.down, Vector3.forward), 62, "top"); Shot(s * 1500 + Vector3.up * 250, Quaternion.LookRotation(-s * 1500 - Vector3.up * 250), 45, "sphere");
        }
        finally { Object.DestroyImmediate(g); }
    }
}
