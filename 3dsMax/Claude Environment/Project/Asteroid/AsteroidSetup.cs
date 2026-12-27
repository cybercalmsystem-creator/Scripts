using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Builds the asteroid prefabs in Assets/Asteroids from the folder written by LowPolyAsteroids (see the Scripts repository):
// three levels of detail in one mesh asset with small vertices (32 bytes), 16 bit indices, one plain URP material each,
// compressed pictures (BC1 colour, BC5 normals), a collider from the first level (300 triangles, the surface that is seen).
// Tools > Space of War > Build Asteroids, or the folder's path in Logs/asteroids_build.txt. The open scene is not touched.
[InitializeOnLoad]
public static class AsteroidSetup
{
    const string Root = "Assets/Asteroids", Order = "Logs/asteroids_build.txt";
    // a level is used while the asteroid takes at least this part of the screen height; below the last one it is not drawn
    static readonly float[] Heights = { 0.16f, 0.045f, 0.004f };

    static AsteroidSetup() { if (!Application.isBatchMode) EditorApplication.delayCall += Ordered; }

    public static void Ordered() { if (!File.Exists(Order) || EditorApplication.isPlayingOrWillChangePlaymode) return; string d = File.ReadAllText(Order).Trim(); File.Delete(Order); if (d != "look") Build(d); Check(); if (File.Exists(d + "/asteroid_ring.mesh")) Ring(); else Preview(); }

    [MenuItem("Tools/Space of War/Build Asteroids")]
    static void Menu() { string d = EditorUtility.OpenFolderPanel("Folder with asteroid_XX.mesh", "", ""); if (d != "") Build(d); }

    [StructLayout(LayoutKind.Sequential)]
    struct Vert { public Vector3 p; public short nx, ny, nz, nw, tx, ty, tz, tw; public ushort u, v; }
    static short S(float x) => (short)Mathf.RoundToInt(Mathf.Clamp(x, -1, 1) * 32767);

    static void Build(string from)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew(); var files = Directory.GetFiles(from, "asteroid_*.mesh"); System.Array.Sort(files); var log = new StringBuilder();
        foreach (var s in new[] { "Meshes", "Textures", "Materials", "Prefabs" }) Directory.CreateDirectory(Root + "/" + s);
        foreach (var f in Directory.GetFiles(from, "asteroid_*.png")) File.Copy(f, Root + "/Textures/" + Path.GetFileName(f), true);
        AssetDatabase.Refresh(); var shader = Shader.Find("Universal Render Pipeline/Lit"); long all = 0;
        foreach (var f in files)
        {
            string n = Path.GetFileNameWithoutExtension(f); var meshes = Meshes(f, n);
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Root}/Materials/{n}.mat"); if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, $"{Root}/Materials/{n}.mat"); }
            var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{n}_albedo.png"); var nor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{n}_normal.png");
            mat.shader = shader; mat.SetTexture("_BaseMap", alb); mat.SetTexture("_BumpMap", nor); mat.SetFloat("_Smoothness", 0); mat.SetFloat("_Metallic", 0); mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_SpecularHighlights", 0); mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); mat.SetFloat("_EnvironmentReflections", 0); mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); mat.enableInstancing = true; EditorUtility.SetDirty(mat);

            var root = new GameObject(n); var lods = new LOD[meshes.Length];
            for (int i = 0; i < meshes.Length; i++)
            {
                var g = new GameObject(n + "_LOD" + i); g.transform.SetParent(root.transform, false); g.AddComponent<MeshFilter>().sharedMesh = meshes[i]; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
                r.shadowCastingMode = i < 2 ? ShadowCastingMode.On : ShadowCastingMode.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.lightProbeUsage = LightProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera; r.allowOcclusionWhenDynamic = true;
                lods[i] = new LOD(Heights[i], new Renderer[] { r });
            }
            var lg = root.AddComponent<LODGroup>(); lg.SetLODs(lods); lg.fadeMode = LODFadeMode.None; lg.RecalculateBounds(); root.AddComponent<MeshCollider>().sharedMesh = meshes[0];
            PrefabUtility.SaveAsPrefabAsset(root, $"{Root}/Prefabs/{n}.prefab"); Object.DestroyImmediate(root);
            long mem = 0; foreach (var m in meshes) mem += m.vertexCount * 32L + (long)m.GetIndexCount(0) * 2; mem += Size(alb) + Size(nor); all += mem;
            log.AppendLine($"{n}: triangles {string.Join(" / ", System.Array.ConvertAll(meshes, m => (m.GetIndexCount(0) / 3).ToString()))}, points {meshes[0].vertexCount}, size {meshes[0].bounds.size}, {alb.width} {alb.format} {nor.format}, {mem / 1048576f:F2} MB");
        }
        AssetDatabase.SaveAssets(); log.AppendLine($"total {all / 1048576f:F1} MB, built in {watch.ElapsedMilliseconds / 1000f:F1} s"); Directory.CreateDirectory("Logs"); File.WriteAllText("Logs/asteroids_report.txt", log.ToString()); Debug.Log("[Asteroids] " + files.Length + " prefabs, " + (all / 1048576f).ToString("F1") + " MB");
    }
    static long Size(Texture2D t) { long s = 0; for (int i = 0; i < t.mipmapCount; i++) s += System.Math.Max(4, t.width >> i) * (long)System.Math.Max(4, t.height >> i) / (t.format == TextureFormat.DXT1 ? 2 : 1); return s; }

    static Mesh[] Meshes(string file, string name)
    {
        string path = $"{Root}/Meshes/{name}.asset"; var old = new Dictionary<string, Mesh>(); foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Mesh om) old[om.name] = om;
        using var r = new BinaryReader(File.OpenRead(file)); var list = new Mesh[r.ReadInt32()];
        for (int l = 0; l < list.Length; l++)
        {
            int nv = r.ReadInt32(), ni = r.ReadInt32(); var v = new Vert[nv]; var idx = new ushort[ni]; var b = new Bounds(); string n = name + "_LOD" + l;
            for (int i = 0; i < nv; i++)
            {
                float F() => r.ReadSingle(); var p = new Vector3(F(), F(), F()); v[i].p = p; if (i == 0) b = new Bounds(p, Vector3.zero); else b.Encapsulate(p);
                v[i].nx = S(F()); v[i].ny = S(F()); v[i].nz = S(F()); v[i].tx = S(F()); v[i].ty = S(F()); v[i].tz = S(F()); v[i].tw = -32767; v[i].u = (ushort)Mathf.RoundToInt(F() * 65535); v[i].v = (ushort)Mathf.RoundToInt(F() * 65535);
            }
            for (int i = 0; i < ni; i++) idx[i] = (ushort)r.ReadInt32();
            bool fresh = !old.TryGetValue(n, out Mesh m); if (fresh) m = new Mesh { name = n }; else m.Clear();
            m.SetVertexBufferParams(nv, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4), new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm16, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2));
            m.SetVertexBufferData(v, 0, 0, nv); m.SetIndexBufferParams(ni, IndexFormat.UInt16); m.SetIndexBufferData(idx, 0, 0, ni); m.SetSubMesh(0, new SubMeshDescriptor(0, ni)); m.bounds = b; m.Optimize(); m.RecalculateUVDistributionMetrics();
            if (fresh) { if (l == 0 && old.Count == 0) AssetDatabase.CreateAsset(m, path); else AssetDatabase.AddObjectToAsset(m, path); }
            list[l] = m;
        }
        for (int l = 0; l < list.Length; l++) { var so = new SerializedObject(list[l]); so.FindProperty("m_IsReadable").boolValue = l == 0; so.ApplyModifiedPropertiesWithoutUndo(); }   // only the collider needs the mesh in memory
        foreach (var o in old.Values) if (System.Array.IndexOf(list, o) < 0) Object.DestroyImmediate(o, true);      // levels that are no longer made
        AssetDatabase.SaveAssets(); return list;
    }

    // every material has its own pictures, every collider stops a ray from every side
    static void Check()
    {
        var log = new StringBuilder(); int bad = 0, rays = 0, hits = 0; var sc = EditorSceneManager.NewPreviewScene();
        foreach (var f in Directory.GetFiles(Root + "/Prefabs", "*.prefab"))
        {
            string n = Path.GetFileNameWithoutExtension(f); if (n == "asteroid_ring") continue; var p = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(f.Replace((char)92, (char)47)), sc); Physics.SyncTransforms();
            var m = p.GetComponentInChildren<MeshRenderer>().sharedMaterial; if (m.name != n || m.GetTexture("_BaseMap").name != n + "_albedo" || m.GetTexture("_BumpMap").name != n + "_normal" || p.GetComponent<LODGroup>().lodCount != 3) { bad++; log.AppendLine("BAD " + n); }
            var c = p.GetComponent<MeshCollider>(); for (int i = 0; i < 200; i++) { Vector3 d = Quaternion.Euler(Mathf.Asin(1 - (i + 0.5f) / 100f) * Mathf.Rad2Deg, i * 137.508f, 0) * Vector3.forward; rays++; if (c.Raycast(new Ray(d * 100, -d), out _, 100)) hits++; }
            Object.DestroyImmediate(p);
        }
        EditorSceneManager.ClosePreviewScene(sc); log.AppendLine($"prefabs with a mistake {bad}, rays that hit a collider {hits} of {rays}"); File.WriteAllText("Logs/asteroids_check.txt", log.ToString());
    }

    // pictures of the result in a scene of their own: Logs/asteroids_all.png, Logs/asteroids_lods.png
    static void Preview()
    {
        var sc = EditorSceneManager.NewPreviewScene(); var amb = RenderSettings.ambientLight;
        try
        {
            GameObject Put(string n, Vector3 at, int lod) { var g = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/{n}.prefab"), sc); g.transform.position = at; g.GetComponent<LODGroup>().ForceLOD(lod); return g; }
            var lg = new GameObject("sun"); EditorSceneManager.MoveGameObjectToScene(lg, sc); var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 3f; li.shadows = LightShadows.Soft; lg.transform.rotation = Quaternion.LookRotation(new Vector3(0.66f, -0.56f, -0.44f));
            var cg = new GameObject("cam"); EditorSceneManager.MoveGameObjectToScene(cg, sc); var cam = cg.AddComponent<Camera>(); cam.scene = sc; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.orthographic = true; cam.nearClipPlane = 1; cam.farClipPlane = 400; cg.transform.SetPositionAndRotation(new Vector3(0, 0, 100), Quaternion.Euler(0, 180, 0));
            var made = new List<GameObject>(); string[] show = { "asteroid_main", "asteroid_04", "asteroid_07", "asteroid_10" };
            for (int k = 0; k < show.Length; k++) for (int l = 0; l < 3; l++) { var g = Put(show[k], new Vector3(-(l * 34f - 34), (1.5f - k) * 34f, 0), l); g.transform.localScale = Vector3.one * (30f / Mathf.Max(g.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.size.x, g.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.size.y)); made.Add(g); }
            Shot(cam, 68, 1600, 1600, "Logs/asteroids_lods.png"); Shot(cam, 68, 1600, 1600, "Logs/asteroids_lods.png"); foreach (var g in made) Object.DestroyImmediate(g);
            for (int i = 1; i <= 30; i++) Put($"asteroid_{i:00}", new Vector3(-((i - 1) % 6 * 46 - 115), (2 - (i - 1) / 6) * 36, 0), 0); Shot(cam, 90, 1800, 1180, "Logs/asteroids_all.png");
        }
        finally { EditorSceneManager.ClosePreviewScene(sc); }
    }
    // the stone ring: the hole is open, the body is solid; pictures Logs/asteroid_ring_0..3.png (front, slanted, back, far levels)
    static void Ring()
    {
        var sc = EditorSceneManager.NewPreviewScene();
        try
        {
            GameObject Put(Vector3 at, int lod) { var g = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Prefabs/asteroid_ring.prefab"), sc); g.transform.position = at; g.GetComponent<LODGroup>().ForceLOD(lod); return g; }
            var a = Put(Vector3.zero, 0); Physics.SyncTransforms(); var c = a.GetComponent<MeshCollider>(); float m = c.bounds.size.x / 103.6f; int hole = 0, body = 0, back = 0;
            for (int i = 0; i < 360; i++) { Vector3 d = Quaternion.Euler(0, 0, i) * Vector3.right; for (float r = 2; r <= 34; r += 4) if (c.Raycast(new Ray((d * r + Vector3.forward * 90) * m, Vector3.back), out _, 180 * m)) hole++; if (c.Raycast(new Ray((d * 45 + Vector3.forward * 90) * m, Vector3.back), out _, 180 * m)) body++; if (c.Raycast(new Ray((d * 45 + Vector3.back * 90) * m, Vector3.forward), out _, 180 * m)) back++; }
            File.AppendAllText("Logs/asteroids_check.txt", $"asteroid_ring: rays stopped in the hole {hole} of 3240, by the body {body} of 360 in front, {back} of 360 behind; size {c.bounds.size}\n");
            var lg = new GameObject("sun"); EditorSceneManager.MoveGameObjectToScene(lg, sc); var li = lg.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 3f; li.shadows = LightShadows.Soft; lg.transform.rotation = Quaternion.LookRotation(new Vector3(0.49f, -0.56f, -0.67f));
            var cg = new GameObject("cam"); EditorSceneManager.MoveGameObjectToScene(cg, sc); var cam = cg.AddComponent<Camera>(); cam.scene = sc; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.orthographic = true; cam.nearClipPlane = 1; cam.farClipPlane = 600 * m; cg.transform.SetPositionAndRotation(new Vector3(0, 0, 200 * m), Quaternion.Euler(0, 180, 0));
            Shot(cam, 58 * m, 1000, 1000, "Logs/asteroid_ring_0.png"); Shot(cam, 58 * m, 1000, 1000, "Logs/asteroid_ring_0.png"); a.transform.rotation = Quaternion.Euler(-15, 50, 0); Shot(cam, 58 * m, 1000, 1000, "Logs/asteroid_ring_1.png"); a.transform.rotation = Quaternion.Euler(0, 180, 0); Shot(cam, 58 * m, 1000, 1000, "Logs/asteroid_ring_2.png");
            Object.DestroyImmediate(a); Put(new Vector3(56 * m, 0, 0), 1); Put(new Vector3(-56 * m, 0, 0), 2); Shot(cam, 58 * m, 2000, 1000, "Logs/asteroid_ring_3.png");
        }
        finally { EditorSceneManager.ClosePreviewScene(sc); }
    }
    static void Shot(Camera cam, float half, int w, int h, string path)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; cam.orthographicSize = half; cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); File.WriteAllBytes(path, t.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(t); Object.DestroyImmediate(rt);
    }
}

// the right import settings at once, so nothing is imported twice
public class AsteroidPictures : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Asteroids/Textures/asteroid_") || !assetImporter.importSettingsMissing) return;
        var ti = (TextureImporter)assetImporter; bool normal = assetPath.EndsWith("_normal.png");
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; ti.sRGBTexture = !normal; ti.alphaSource = TextureImporterAlphaSource.None; ti.mipmapEnabled = true; ti.streamingMipmaps = true; ti.isReadable = false; ti.anisoLevel = 4; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 2048;
        ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, maxTextureSize = 2048, format = normal ? TextureImporterFormat.BC5 : TextureImporterFormat.DXT1, compressionQuality = 100 });
    }
}
