using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Places the asteroid prefabs (Assets/Asteroids/Prefabs) in the open scene: a ball around the portal, dense and large close to it,
// thinning out to single small rocks at the outer edge. Hollow inside; hard to get through.
// Free of rocks: the portal and the room to turn round it, the way out of both hangars, the stations.
// Tools > Space of War > Place Asteroids. A new run replaces the old "Asteroid field". The scene is NOT saved: press Ctrl+S.
[InitializeOnLoad]
public static class AsteroidField
{
    const string FieldName = "Asteroid field", Order = "Logs/field_order.txt";
    const int Count = 420, Seed = 2026;
    const float Inner = 185f, Outer = 1400f;     // metres from the portal
    const float Fade = 260f;                     // every so many metres outwards there are 2.7 times fewer rocks in the same space
    const float Uneven = 5f;                     // degrees off the even pattern, so that it does not look like a grid
    const float Lane = 65f, LaneLength = 450f;   // free on every side of the way out of a hangar, so far
    const float StationRoom = 70f, PortalRoom = 20f, Gap = 10f;

    static AsteroidField() { if (!Application.isBatchMode) EditorApplication.delayCall += () => { if (!File.Exists(Order) || EditorApplication.isPlayingOrWillChangePlaymode) return; string d = File.ReadAllText(Order).Trim(); File.Delete(Order); if (d == "orbit") { Orbits(); return; } if (d == "place") Place(); if (d == "ring") RoundPortal(); if (d == "shader") AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(Shader.Find("Universal Render Pipeline/Lit")), ImportAssetOptions.ForceUpdate); bool was = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false; try { Look(); } finally { ShaderUtil.allowAsyncCompilation = was; } }; }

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
        Vector3 OnSphere(int i, float off) { int k = i * 47 % Count; float y = 1f - 2f * (k + 0.5f) / Count, r = Mathf.Sqrt(1f - y * y), g = k * 2.39996323f; Vector3 d = new Vector3(Mathf.Cos(g) * r, y, Mathf.Sin(g) * r); return Quaternion.AngleAxis(F(-off, off), Vector3.up) * Quaternion.AngleAxis(F(-off, off), Vector3.right) * Quaternion.AngleAxis(F(-off, off), Vector3.forward) * d; }
        // distance for a share u (0..1) of all rocks: density falls off as exp(-distance / Fade)
        float Far(float u) { float sum = 0f, all = 0f; for (float r = Inner; r < Outer; r += 5f) all += r * r * Mathf.Exp(-(r - Inner) / Fade); for (float r = Inner; r < Outer; r += 5f) { sum += r * r * Mathf.Exp(-(r - Inner) / Fade); if (sum >= u * all) return r; } return Outer; }
        var done = new List<(Vector3 p, float r)>(); int tries = 0;

        float WayOut(Vector3 at) => Mathf.Min((at - a - way * Mathf.Clamp(Vector3.Dot(at - a, way), 0, LaneLength + 60)).magnitude, (at - b + way * Mathf.Clamp(-Vector3.Dot(at - b, way), 0, LaneLength + 60)).magnitude);
        bool Put(GameObject prefab, Vector3 at, float k)
        {
            var lg = prefab.GetComponent<LODGroup>(); float r = 0; var mb = prefab.GetComponentInChildren<MeshFilter>().sharedMesh.bounds; r = (mb.center.magnitude + mb.extents.magnitude * 0.8f) * k;
            if ((at - c).magnitude < portalR + PortalRoom + r) return false;
            if (WayOut(at) < Lane + r) return false;
            foreach (var s in stations) if (Mathf.Sqrt(s.SqrDistance(at)) < StationRoom + r) return false;
            foreach (var o in done) if ((o.p - at).magnitude < o.r + r + Gap) return false;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform); g.transform.SetPositionAndRotation(at, Quaternion.Euler(F(0, 360), F(0, 360), F(0, 360))); g.transform.localScale = Vector3.one * k; done.Add((at, r)); return true;
        }

        // three giants, then the rest from large to small; a place that is taken or must stay free is moved a little further each time
        for (int i = 0; i < Count; i++)
        {
            float k = i < 3 ? new[] { 1.9f, 1.4f, 1.1f }[i] : Mathf.Lerp(2.4f, 0.8f, Mathf.Sqrt((float)i / Count)) * F(0.8f, 1.2f);
            float dist = Far(i < 3 ? 0.2f + 0.15f * i : F(0f, 1f)); k *= i < 3 ? 1f : Mathf.Lerp(1.15f, 0.5f, (dist - Inner) / (Outer - Inner));
            for (int t = 0; t < 250; t++) { tries++; if (Put(i < 3 ? main : prefabs[(i - 3) % prefabs.Count], c + OnSphere(i, Uneven + t * 0.5f) * (dist + t * 0.4f + F(-5f, 5f)), k)) break; }
        }
        foreach (var s in stations) { int by = 0; float gap = 1e9f; foreach (var o in done) { float d = Mathf.Sqrt(s.SqrDistance(o.p)) - o.r; if (d < 300f) by++; gap = Mathf.Min(gap, d); } Debug.Log($"[AsteroidField] big_ship {Mathf.Sqrt(s.SqrDistance(c)):F0} to {(s.center - c).magnitude + s.extents.magnitude:F0} m from the portal, size {s.size}: {by} rocks within 300 m of it, the nearest {gap:F0} m"); }
        float near = 1e9f, far = 0f, wayNear = 1e9f; foreach (var o in done) { near = Mathf.Min(near, (o.p - c).magnitude - o.r); far = Mathf.Max(far, (o.p - c).magnitude + o.r); wayNear = Mathf.Min(wayNear, WayOut(o.p) - o.r); }
        Physics.SyncTransforms(); int shut = 0; for (int i = 0; i < 2000; i++) { float y = 1f - 2f * (i + 0.5f) / 2000, q = Mathf.Sqrt(1f - y * y), g = i * 2.39996323f; var d = new Vector3(Mathf.Cos(g) * q, y, Mathf.Sin(g) * q); foreach (var h in Physics.SphereCastAll(c + d * 1200f, 3f, -d, 1200f - portalR)) if (h.collider.transform.IsChildOf(root.transform)) { shut++; break; } }
        Debug.Log($"[AsteroidField] rocks bar the straight way to the centre from {shut / 20f:F0}% of all sides");
        var ring = new int[14]; foreach (var o in done) ring[Mathf.Min(13, (int)((o.p - c).magnitude / 100f) - 1)]++; Debug.Log("[AsteroidField] rocks at 100-200, 200-300 ... m: " + string.Join(", ", ring));
        Debug.Log($"[AsteroidField] {done.Count} asteroids in {tries} tries; nearest to the portal's centre {near:F0} m, farthest {far:F0} m (portal {portalR:F0} m), to the way out of a hangar {wayNear:F0} m. The scene is not saved.");
    }

    // follows all rocks through a whole turn round the portal (AsteroidOrbit)
    [MenuItem("Tools/Space of War/Check Asteroid Orbits")]
    static void Orbits()
    {
        var root = GameObject.Find(FieldName); if (root == null) return; var ts = new List<Transform>(); foreach (Transform t in root.transform) ts.Add(t);
        var clock = System.Diagnostics.Stopwatch.StartNew(); var o = AsteroidOrbit.Create(ts); if (o == null) return; long ms = clock.ElapsedMilliseconds;
        float st = 1e9f, la = 1e9f, gap = 1e9f, was = 1e9f, fast = 0f, sum = 0f, jump = 0f; int touch = 0; string who = ""; int n = o.Count; var at = new Vector3[n]; var old = new Vector3[n];
        const float Step = 0.5f; for (int i = 0; i < n; i++) { old[i] = o.Place(i, -Step); jump = Mathf.Max(jump, (o.Place(i, 0f) - ts[i].position).magnitude); }
        for (int i = 0; i < n; i++) for (int k = i + 1; k < n; k++) was = Mathf.Min(was, (ts[i].position - ts[k].position).magnitude - o.Radius(i) - o.Radius(k));
        for (float turn = 0f; turn < 360f; turn += Step)
        {
            for (int i = 0; i < n; i++) { at[i] = o.Place(i, turn); var c = o.Clear(i, at[i]); st = Mathf.Min(st, c.station); la = Mathf.Min(la, c.lane); float v = (at[i] - old[i]).magnitude / Step * Mathf.Abs(AsteroidOrbit.DegreesPerSecond); fast = Mathf.Max(fast, v); sum += v; old[i] = at[i]; }
            for (int i = 0; i < n; i++) for (int k = i + 1; k < n; k++) { float r = o.Radius(i) + o.Radius(k), q = (at[i] - at[k]).sqrMagnitude; if (q > (r + 30f) * (r + 30f)) continue; float g = Mathf.Sqrt(q) - r; if (g < 0f) { touch++; if (who.Length < 200) who += $" {i}/{k} at {turn:F0}"; } gap = Mathf.Min(gap, g); }
        }
        Debug.Log($"[AsteroidField] a whole turn of {n} rocks, {o.Bent} go round the stations (worked out in {ms} ms): nearest to a station {st:F0} m, to the way out of a hangar {la:F0} m, rock to rock {gap:F1} m (in the scene {was:F1} m), touching {touch}{who}; speed {sum / (n * 360f / Step):F1} m/s, fastest {fast:F1} m/s; largest step from the scene to the start of the game {jump:F0} m. {o.Sizes()}");
    }

    // the stone ring round the portal, in its plane; in the game it turns round it (RingSpin). Its name begins with "asteroid", so the NPCs go round it, and it is
    // not a part of the field, so it does not move with it. The whole ball through which the ring and the
    // portal inside of it tumble (PortalSpin) is kept free, only the middle of the portal's hole is not: rocks that come into it are moved outwards.
    [MenuItem("Tools/Space of War/Place Ring round the Portal")]
    static void RoundPortal()
    {
        const string Ring = "asteroid_ring"; const float Air = 6f, RockAir = 10f;      // m between the portal and the ring, between the ring and a rock
        var portal = GameObject.Find("portal"); var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Asteroids/Prefabs/" + Ring + ".prefab"); if (portal == null || prefab == null) { Debug.LogWarning("[AsteroidField] No portal or no " + Ring); return; }
        var pt = portal.transform; Vector3 c = pt.position, n = pt.forward; float pr = 0f, ball = 0f, z0 = 1e9f, z1 = -1e9f;      // the portal turns about its own Z axis
        foreach (var mf in portal.GetComponentsInChildren<MeshFilter>()) foreach (var v in mf.sharedMesh.vertices) { Vector3 q = mf.transform.TransformPoint(v) - c; float z = Vector3.Dot(q, n); pr = Mathf.Max(pr, (q - n * z).magnitude); z0 = Mathf.Min(z0, z); z1 = Mathf.Max(z1, z); ball = Mathf.Max(ball, q.magnitude); }
        float pin = 1e9f; foreach (var mf in portal.GetComponentsInChildren<MeshFilter>()) { var vs = mf.sharedMesh.vertices; var tr = mf.sharedMesh.triangles; var ws = new Vector3[vs.Length]; for (int i = 0; i < vs.Length; i++) ws[i] = Vector3.ProjectOnPlane(mf.transform.TransformPoint(vs[i]) - c, n); for (int i = 0; i < tr.Length; i++) { Vector3 a = ws[tr[i]], d = ws[tr[i % 3 == 2 ? i - 2 : i + 1]] - a; pin = Mathf.Min(pin, (a + d * Mathf.Clamp01(-Vector3.Dot(a, d) / Mathf.Max(1e-6f, d.sqrMagnitude))).magnitude); } }      // the portal's hole
        var mesh = prefab.GetComponent<MeshCollider>().sharedMesh; RingSpin.Measure(mesh, out float hole, out float outer, out float r0, out float r1);
        float k = Mathf.Max(1f, (ball + Air) / hole);

        Undo.IncrementCurrentGroup(); foreach (var g0 in SceneManager.GetActiveScene().GetRootGameObjects()) if (g0.name == Ring) Undo.DestroyObjectImmediate(g0);
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, portal.scene); g.name = Ring; Undo.RegisterCreatedObjectUndo(g, "Ring round the portal");
        g.transform.SetPositionAndRotation(c + n * ((z0 + z1) * 0.5f - (r0 + r1) * 0.5f * k), Quaternion.LookRotation(n, pt.up)); g.transform.localScale = Vector3.one * k; EditorSceneManager.MarkSceneDirty(g.scene);
        float mid = (z0 + z1) * 0.5f, half = (r1 - r0) * 0.5f * k, rin = hole * k, rout = outer * k, sweep = new Vector2(rout, half + Mathf.Abs(mid)).magnitude;
        // distance from a point to the room the turning ring and the portal take
        float Off(Vector3 p) { float r = (p - c).magnitude; return Mathf.Max(0f, Mathf.Max(pin - r, r - sweep)); }

        var field = GameObject.Find(FieldName); int moved = 0, left = 0; float most = 0f, near = 1e9f, was = 1e9f;
        if (field != null)
        {
            var ts = new List<Transform>(); foreach (Transform t in field.transform) ts.Add(t);
            float Way(AsteroidOrbit o, int i) { float m = 1e9f; for (float a = 0f; a < 360f; a += 0.5f) m = Mathf.Min(m, Off(o.Place(i, a)) - o.Radius(i)); return m; }
            var orbit = AsteroidOrbit.Create(ts); var bad = new List<int>(); for (int i = 0; i < ts.Count; i++) { float w = Way(orbit, i); was = Mathf.Min(was, w); if (w < RockAir) bad.Add(i); }
            bad.Sort((a, b) => (ts[b].position - c).sqrMagnitude.CompareTo((ts[a].position - c).sqrMagnitude));      // the outer ones make room first
            foreach (int i in bad)
            {
                Vector3 from = ts[i].position, dir = (from - c).normalized; float r = orbit.Radius(i), dist = (from - c).magnitude; bool ok = false; Undo.RecordObject(ts[i], "Ring round the portal");
                Vector3 s0 = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized, s1 = Vector3.Cross(dir, s0);
                float free = Mathf.Max(dist, sweep + r + RockAir);      // here no turn can bring it to the ring
                for (int t = 0; t < 400 && !ok; t++)
                {
                    float ang = t * 2.39996f, wide = 0.035f * Mathf.Sqrt(t); Vector3 at = c + (dir + (s0 * Mathf.Cos(ang) + s1 * Mathf.Sin(ang)) * wide).normalized * (free + t * 0.25f); ok = true;
                    for (int j = 0; j < ts.Count && ok; j++) if (j != i && (ts[j].position - at).magnitude < orbit.Radius(j) + r + Gap) ok = false;
                    if (ok) { ts[i].position = at; moved++; most = Mathf.Max(most, (at - from).magnitude); }
                }
                if (!ok) left++;
            }
            if (moved > 0) orbit = AsteroidOrbit.Create(ts); for (int i = 0; i < ts.Count; i++) near = Mathf.Min(near, Way(orbit, i));
        }
        // the gap between the portal and the ring in a whole turn of the portal, and the ways through and round
        Physics.SyncTransforms(); var col = g.GetComponent<MeshCollider>(); int open = 0, shut = 0; for (int i = 0; i < 360; i++) { Vector3 d = Quaternion.AngleAxis(i, n) * pt.up, side = n * 200f; if (!col.Raycast(new Ray(c + d * (rin - 2f) + side, -n), out _, 400f)) open++; if (col.Raycast(new Ray(c + d * (rin + rout) * 0.5f + side, -n), out _, 400f)) shut++; }
        Selection.activeGameObject = g;
        Debug.Log($"[AsteroidField] ring round the portal at {g.transform.position}, scale {k:F3}: portal radius {pr:F1} m, {ball:F1} m from its middle to the farthest point ({z0:F0} to {z1:F0} m along its axis), its hole {pin:F1} m; hole of the ring {rin:F1} m, outer {rout:F1} m, needs a ball of {sweep:F1} m to turn, half as thick {half:F0} m; hole open {open} of 360, body solid {shut} of 360. Rocks on the way through it: moved {moved}, by {most:F0} m at most, no room for {left}; the nearest rock of a whole turn {near:F1} m (before {was:F1} m). The scene is not saved.");
        Orbits();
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
