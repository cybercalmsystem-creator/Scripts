using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Makes the prefab of the hexagon sphere (Assets/Asteroids/HexSphere) from hex_sphere.fbx, exported by ImportHexSphere.ms from 3ds Max, and
// its baked pictures: materials, the mesh of its glow, the prefab. Menu Tools > Space of War > Build Hex Sphere.
public static class HexSphereSetup
{
    public const string Root = "Assets/Asteroids/HexSphere/"; const string Prefab = Root + "hex_sphere.prefab";
    static readonly StringBuilder log = new StringBuilder();

    [MenuItem("Tools/Space of War/Build Hex Sphere")]
    public static void Build()
    {
        AssetDatabase.Refresh(); log.Clear();
        var mesh = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "hex_sphere.fbx").GetComponentInChildren<MeshFilter>().sharedMesh; float radius = mesh.vertices[0].magnitude;
        T Asset<T>(string path, System.Func<T> make) where T : Object { var a = AssetDatabase.LoadAssetAtPath<T>(path); if (a == null) { a = make(); AssetDatabase.CreateAsset(a, path); } return a; }
        var body = Asset(Root + "hex_sphere.mat", () => new Material(Shader.Find("SpaceOfWar/Hex Sphere"))); var glow = Asset(Root + "hex_sphere_glow.mat", () => new Material(Shader.Find("SpaceOfWar/Hex Sphere Glow")));
        Texture2D Pic(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "hex_sphere_" + n + ".png");
        body.SetTexture("_BaseMap", Pic("albedo")); body.SetTexture("_BumpMap", Pic("normal")); body.SetTexture("_MaskMap", Pic("mask")); body.SetTexture("_Sky", Sky()); body.enableInstancing = true; EditorUtility.SetDirty(body);
        var lights = Asset(Root + "hex_sphere_glow.asset", () => new Mesh { name = "hex_sphere_glow" }); int seams = Lights(mesh, lights, radius); EditorUtility.SetDirty(lights);

        // the body turns with its collider: hit marks stay on their panels
        var root = new GameObject("hex_sphere"); 
        var g = new GameObject("body"); g.transform.SetParent(root.transform, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterial = body; g.AddComponent<SlowSpin>(); g.AddComponent<HexSphereLight>(); g.AddComponent<MeshCollider>().sharedMesh = mesh; var rb = g.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
        var h = new GameObject("glow"); h.transform.SetParent(g.transform, false); h.AddComponent<MeshFilter>().sharedMesh = lights; var r = h.AddComponent<MeshRenderer>(); r.sharedMaterial = glow; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        foreach (var x in root.GetComponentsInChildren<MeshRenderer>()) { x.lightProbeUsage = LightProbeUsage.Off; x.motionVectorGenerationMode = MotionVectorGenerationMode.Camera; }
        PrefabUtility.SaveAsPrefabAsset(root, Prefab); Object.DestroyImmediate(root); AssetDatabase.SaveAssets();
        log.AppendLine($"sphere: {mesh.GetIndexCount(0) / 3} triangles, {mesh.vertexCount} points, size {mesh.bounds.size}, radius {radius}; glow: {lights.GetIndexCount(0) / 3} triangles, seams {seams}");
        foreach (var n in new[] { "albedo", "normal", "mask" }) log.AppendLine($"{n}: {Pic(n).width} {Pic(n).format}");
        Check(mesh, radius);
    }

    // only the reflection: after a change of the skybox or its light; material and prefab stay as they are
    [MenuItem("Tools/Space of War/Refresh Sky in Hex Sphere")]
    public static void RefreshSky() { log.Clear(); Sky(); AssetDatabase.SaveAssets(); Debug.Log("[HexSphere] " + log); }

    // the skybox of the open scene as one cube picture for the chrome; made anew by Build, so run it after the skybox has changed
    static Cubemap Sky()
    {
        const int N = 1024; string path = Root + "hex_sphere_sky.asset"; var old = AssetDatabase.LoadAssetAtPath<Cubemap>(path); if (RenderSettings.skybox == null) { log.AppendLine("no skybox in the open scene"); return old; }
        var g = new GameObject("sky camera") { hideFlags = HideFlags.HideAndDontSave }; var cam = g.AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.Skybox; cam.cullingMask = 0; cam.fieldOfView = 90; cam.aspect = 1; cam.allowHDR = false; g.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = false;
        var rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); cam.targetTexture = rt; var pic = new Texture2D(N, N, TextureFormat.RGB24, false); var cube = new Cubemap(N, TextureFormat.RGB24, true) { name = "hex_sphere_sky", filterMode = FilterMode.Trilinear };
        var look = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back }; var up = new[] { Vector3.up, Vector3.up, Vector3.back, Vector3.forward, Vector3.up, Vector3.up };
        for (int i = 0; i < 6; i++)
        {
            g.transform.rotation = Quaternion.LookRotation(look[i], up[i]); cam.Render(); RenderTexture.active = rt; pic.ReadPixels(new Rect(0, 0, N, N), 0, 0); RenderTexture.active = null;
            var from = pic.GetPixels(); var to = new Color[from.Length]; for (int y = 0; y < N; y++) System.Array.Copy(from, y * N, to, (N - 1 - y) * N, N); cube.SetPixels(to, (CubemapFace)i);      // the faces of a cube start at the top
        }
        cube.Apply(true); cube.SmoothEdges(1); EditorUtility.CompressCubemapTexture(cube, TextureFormat.DXT1, TextureCompressionQuality.Best); cam.targetTexture = null; Object.DestroyImmediate(g); Object.DestroyImmediate(rt); Object.DestroyImmediate(pic);
        if (old == null) { AssetDatabase.CreateAsset(cube, path); old = cube; } else { EditorUtility.CopySerialized(cube, old); Object.DestroyImmediate(cube); EditorUtility.SetDirty(old); }
        log.AppendLine($"sky: {RenderSettings.skybox.name}, {N}, {old.format}"); return old;
    }

    // the sphere in the middle of the portal's hole. Rocks of the field whose way round the portal leads through it are moved outwards, off the
    // way of the portal and the stone ring too. The scene is NOT saved here; Ctrl+Z takes it all back.
    [MenuItem("Tools/Space of War/Place Hex Sphere in the Portal")]
    static void InPortal()
    {
        Build(); const float RockAir = 8f, Gap = 3f; var portal = GameObject.Find("portal"); var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab); if (portal == null) { Debug.LogWarning("[HexSphere] No portal"); return; }
        Vector3 c = portal.transform.position; var ring = GameObject.Find("asteroid_ring"); float pin = 1e9f, sweep = 0f, radius = prefab.GetComponentInChildren<MeshFilter>().sharedMesh.vertices[0].magnitude;
        foreach (var root in new[] { portal, ring }) if (root != null) foreach (var mf in root.GetComponentsInChildren<MeshFilter>()) foreach (var v in mf.sharedMesh.vertices) { float d = (mf.transform.TransformPoint(v) - c).magnitude; pin = Mathf.Min(pin, d); sweep = Mathf.Max(sweep, d); }
        Undo.IncrementCurrentGroup(); foreach (var o in EditorSceneManager.GetActiveScene().GetRootGameObjects()) if (o.name == "hex_sphere") Undo.DestroyObjectImmediate(o);
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, portal.scene); g.name = "hex_sphere"; Undo.RegisterCreatedObjectUndo(g, "Hex sphere in the portal"); g.transform.position = c;
        var field = GameObject.Find("Asteroid field"); int moved = 0, left = 0; float near = 1e9f, was = 1e9f; string who = "";
        if (field != null)
        {
            var ts = new List<Transform>(); foreach (Transform t in field.transform) ts.Add(t); var orbit = AsteroidOrbit.Create(ts);
            float Way(AsteroidOrbit o, int i) { float m = 1e9f; for (float a = 0f; a < 360f; a += 0.5f) m = Mathf.Min(m, (o.Place(i, a) - c).magnitude); return m - o.Radius(i) - radius; }
            for (int i = 0; i < ts.Count; i++)
            {
                float w = Way(orbit, i); was = Mathf.Min(was, w); if (w >= RockAir) continue; Vector3 from = ts[i].position, dir = (from - c).sqrMagnitude > 1f ? (from - c).normalized : Vector3.up; float r = orbit.Radius(i); bool ok = false; Undo.RecordObject(ts[i], "Hex sphere in the portal");
                Vector3 s0 = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized, s1 = Vector3.Cross(dir, s0); float free = radius + r + RockAir + 2f; if (free + r + 10f > pin) free = sweep + r + 10f;
                for (int t = 0; t < 600 && !ok; t++)
                {
                    float ang = t * 2.39996f, wide = 0.06f * Mathf.Sqrt(t), d = free + t * 0.05f; if (d + r + 10f > pin && d < sweep + r + 10f) d = sweep + r + 10f; Vector3 at = c + (dir + (s0 * Mathf.Cos(ang) + s1 * Mathf.Sin(ang)) * wide).normalized * d; ok = true;
                    for (int j = 0; j < ts.Count && ok; j++) if (j != i && (ts[j].position - at).magnitude < orbit.Radius(j) + r + Gap) ok = false;
                    if (ok) { ts[i].position = at; moved++; who += $" {ts[i].name} {(from - c).magnitude:F0} to {(at - c).magnitude:F0} m;"; }
                }
                if (!ok) left++;
            }
            if (moved > 0) orbit = AsteroidOrbit.Create(ts); for (int i = 0; i < ts.Count; i++) near = Mathf.Min(near, Way(orbit, i));
        }
        EditorSceneManager.MarkSceneDirty(g.scene); Selection.activeGameObject = g;
        Debug.Log($"[HexSphere] in the middle of the portal at {c}, radius {radius:F1} m, hole of the portal {pin:F0} m; rocks moved {moved}, left {left}, nearest rock in a whole turn {near:F1} m (before {was:F1} m).{who}");
    }

    static int Lights(Mesh from, Mesh to, float radius)
    {
        var p = from.vertices; var cell = from.uv2; var pos = new List<Vector3>(); var nor = new List<Vector3>(); var uv = new List<Vector4>(); var id = new List<Vector2>(); var tri = new List<int>();
        void Add(Vector3 at, Vector3 n, float size, float kind, Vector2 c) { int k = pos.Count; for (int i = 0; i < 4; i++) { pos.Add(at); nor.Add(n); uv.Add(new Vector4((i & 1) * 2 - 1, (i & 2) - 1, size, kind)); id.Add(c); } tri.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 }); }
        var cells = new Dictionary<int, List<int>>(); for (int i = 0; i < p.Length; i++) { int c = Mathf.FloorToInt(cell[i].x * 92); if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<int>(); l.Add(i); }
        var edges = new HashSet<(Vector3Int, Vector3Int)>(); Vector3Int Key(Vector3 v) => Vector3Int.RoundToInt(v / radius * 2000);
        Add(Vector3.zero, Vector3.up, radius * 1.55f, 2, new Vector2(0, radius));
        foreach (var kv in cells)
        {
            Vector3 mid = Vector3.zero; foreach (int i in kv.Value) mid += p[i]; mid = mid.normalized * radius; Vector3 x = (p[kv.Value[0]] - mid).normalized, y = Vector3.Cross(mid.normalized, x);
            Add(mid, mid.normalized, radius * 0.46f, 0, cell[kv.Value[0]]); kv.Value.Sort((a, b) => Mathf.Atan2(Vector3.Dot(p[a] - mid, y), Vector3.Dot(p[a] - mid, x)).CompareTo(Mathf.Atan2(Vector3.Dot(p[b] - mid, y), Vector3.Dot(p[b] - mid, x))));
            for (int i = 0; i < kv.Value.Count; i++)
            {
                Vector3 a = p[kv.Value[i]], b = p[kv.Value[(i + 1) % kv.Value.Count]]; var (ka, kb) = (Key(a), Key(b)); if (edges.Contains((kb, ka)) || !edges.Add((ka, kb))) continue;
                Vector3 m = (a + b).normalized; Add(m * radius, m, radius * 0.24f, 1, Vector2.zero);
            }
        }
        to.Clear(); to.SetVertices(pos); to.SetNormals(nor); to.SetUVs(0, uv); to.SetUVs(1, id); to.SetTriangles(tri, 0); to.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 3.1f); log.AppendLine($"cells {cells.Count}"); return edges.Count;
    }

    // the mesh is closed and faces outwards; pictures of the prefab in the light of the game scene, which is not saved
    static void Check(Mesh mesh, float radius)
    {
        var v = mesh.vertices; var t = mesh.triangles; var use = new Dictionary<(Vector3Int, Vector3Int), int>(); int inward = 0; Vector3Int Key(Vector3 a) => Vector3Int.RoundToInt(a / radius * 2000);
        for (int i = 0; i < t.Length; i += 3) { if (Vector3.Dot(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]), v[t[i]]) <= 0) inward++; for (int k = 0; k < 3; k++) { var e = (Key(v[t[i + k]]), Key(v[t[i + (k + 1) % 3]])); use[e] = use.TryGetValue(e, out int n) ? n + 1 : 1; } }
        int open = 0; foreach (var e in use) if (e.Value != 1 || !use.ContainsKey((e.Key.Item2, e.Key.Item1))) open++; log.AppendLine($"triangles facing inwards {inward}, open or doubled edges {open} of {use.Count / 2}");
        foreach (var n in new[] { "SpaceOfWar/Hex Sphere", "SpaceOfWar/Hex Sphere Glow" }) foreach (var m in ShaderUtil.GetShaderMessages(Shader.Find(n))) log.AppendLine($"{n}: {m.severity} {m.message} line {m.line}");
        Directory.CreateDirectory("Logs"); File.WriteAllText("Logs/hex_sphere.txt", log.ToString()); if (!Application.isBatchMode) return;
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        // the sphere that stands in the scene is solid
        var placed = GameObject.Find("hex_sphere"); Physics.SyncTransforms(); int hit = 0; float lo = 1e9f, hi = 0f; if (placed != null) for (int i = 0; i < 500; i++) { Vector3 d = Random.onUnitSphere, c = placed.transform.position; if (Physics.Raycast(c + d * radius * 1.3f, -d, out var h, radius * 1.3f) && h.collider.transform.IsChildOf(placed.transform)) { hit++; float q = (h.point - c).magnitude; lo = Mathf.Min(lo, q); hi = Mathf.Max(hi, q); } }
        File.AppendAllText("Logs/hex_sphere.txt", $"in the scene: rays stopped by the sphere {hit} of 500, {lo:F1} to {hi:F1} m from its middle\n");
        Vector3 at = new Vector3(0, 3000, 0);
        var g = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)); g.transform.position = at;
        Shader.SetGlobalFloat("_HexPower", 1f);      // the pictures show the sphere as in the game
        var cam = new GameObject("cam").AddComponent<Camera>(); cam.fieldOfView = 32; cam.nearClipPlane = 0.3f; cam.farClipPlane = 5000; cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
        void Look(string n, Vector3 dir, float far, float moment, int size)
        {
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>()) { var b = new MaterialPropertyBlock(); b.SetFloat("_Moment", moment); r.SetPropertyBlock(b); }
            cam.transform.position = at + dir.normalized * radius * far; cam.transform.LookAt(at); var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render(); cam.Render();
            RenderTexture.active = rt; var p = new Texture2D(size, size, TextureFormat.RGB24, false); p.ReadPixels(new Rect(0, 0, size, size), 0, 0); File.WriteAllBytes("Logs/hex_" + n + ".png", p.EncodeToPNG()); RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(p); Object.DestroyImmediate(rt);
        }
        Vector3 sun = -RenderSettings.sun.transform.forward; Vector3 side = Vector3.Cross(sun, Vector3.up).normalized; Vector3 front = sun * 0.6f + side; Look("main", front, 5.2f, 20, 1000); Look("dark", side - sun * 0.7f, 5.2f, 20, 1000); Look("near", front, 2.0f, 20, 1000); Look("far", front, 40f, 20, 1000);
        for (int i = 0; i < 8; i++) Look("t" + i, front, 5.2f, 20 + i * 1.0f, 480);
        g.GetComponentInChildren<SlowSpin>().transform.Rotate(0, 20, 0, Space.World); Look("turned", front, 5.2f, 20, 480); Shader.SetGlobalFloat("_HexPower", 0f);
    }
}

public class HexSphereImport : AssetPostprocessor
{
    bool Mine => assetPath.StartsWith(HexSphereSetup.Root);
    void OnPreprocessModel()
    {
        if (!Mine) return; var m = (ModelImporter)assetImporter; m.materialImportMode = ModelImporterMaterialImportMode.None; m.importAnimation = false; m.animationType = ModelImporterAnimationType.None; m.importCameras = m.importLights = false;
        m.bakeAxisConversion = true; m.isReadable = false; m.importNormals = ModelImporterNormals.Import; m.meshCompression = ModelImporterMeshCompression.Off; m.weldVertices = true;
    }
    // the pictures are baked for normals that point straight away from the middle of the sphere: so the light mesh is round to the light
    void OnPostprocessModel(GameObject g)
    {
        if (!Mine) return; foreach (var f in g.GetComponentsInChildren<MeshFilter>()) { var m = f.sharedMesh; var n = m.vertices; for (int i = 0; i < n.Length; i++) n[i] = n[i].normalized; m.normals = n; m.RecalculateTangents(); }
    }
    void OnPreprocessTexture()
    {
        if (!Mine || !assetImporter.importSettingsMissing) return; var t = (TextureImporter)assetImporter; bool normal = assetPath.EndsWith("_normal.png"), mask = assetPath.EndsWith("_mask.png");
        t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; t.sRGBTexture = !normal && !mask; t.alphaIsTransparency = false; t.mipmapEnabled = true; t.streamingMipmaps = true; t.anisoLevel = 4; t.wrapMode = TextureWrapMode.Clamp;
        t.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, maxTextureSize = 2048, format = normal ? TextureImporterFormat.BC5 : mask ? TextureImporterFormat.BC7 : TextureImporterFormat.DXT1 });
    }
}
