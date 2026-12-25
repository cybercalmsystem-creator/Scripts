// Low-poly asteroids for 3ds Max and Unity: three levels of detail each (300 / 120 / 48 triangles, the main one 800 / 300 / 100), fitted to
// the detailed surface; colour with baked shade and a normal map are baked from the detailed surface (it is computed anew, so nothing is lost).
// Usage: LowPolyAsteroids <out folder> <first> <last>   (numbers as in CrateredAsteroids: 0 = main, 1..30)   or: test <number> <out folder>
// Writes name.mesh (read by AsteroidSetup.cs in Unity), name.obj, name_LOD1.obj, name_LOD2.obj (3ds Max), name_albedo.png, name_normal.png (OpenGL, Y+).
// Needs CrateredAsteroids.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

class Simple
{
    // a closed mesh made simpler step by step; the points that stay do not move, so one picture fits every level
    public V[] Dir, P; public int[] Mask; public List<int[]> Tri = new List<int[]>(); public List<int> Side = new List<int>(); bool[] dead; List<int>[] at; double[][] Q; public int Count;
    int[] stamp;

    public Simple(Asteroid a, int N)
    {
        int M = N + 1; var map = new Dictionary<(int, int, int), int>(); var dirs = new List<V>(); var mask = new List<int>(); var id = new int[6 * M * M];
        for (int f = 0; f < 6; f++) for (int j = 0; j < M; j++) for (int i = 0; i < M; i++)
        {
            V d = Cube.Dir(f, i * 2f / N - 1, j * 2f / N - 1); var k = ((int)MathF.Round(d.x * 20000), (int)MathF.Round(d.y * 20000), (int)MathF.Round(d.z * 20000));
            if (!map.TryGetValue(k, out int v)) { v = dirs.Count; map[k] = v; dirs.Add(d); mask.Add(0); }
            mask[v] |= 1 << f; id[(f * M + j) * M + i] = v;
        }
        Dir = dirs.ToArray(); Mask = mask.ToArray(); P = new V[Dir.Length]; float cell = MathF.PI / 2 / N; Parallel.For(0, P.Length, i => P[i] = Dir[i] * a.Radius(Dir[i], cell, out _, out _));
        for (int f = 0; f < 6; f++) for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
        {
            int o = (f * M + j) * M + i, p0 = id[o], p1 = id[o + 1], p2 = id[o + 1 + M], p3 = id[o + M];
            if ((P[p0] - P[p2]).Len <= (P[p1] - P[p3]).Len) { Add(f, p0, p1, p2); Add(f, p0, p2, p3); } else { Add(f, p0, p1, p3); Add(f, p1, p2, p3); }
        }
        Count = Tri.Count; dead = new bool[Count]; at = new List<int>[P.Length]; Q = new double[P.Length][]; stamp = new int[P.Length];
        for (int i = 0; i < P.Length; i++) { at[i] = new List<int>(8); Q[i] = new double[10]; }
        for (int t = 0; t < Count; t++)
        {
            var q = Tri[t]; V n = V.Cross(P[q[1]] - P[q[0]], P[q[2]] - P[q[0]]); double w = n.Len * 0.5; n = n.Norm; double d = -V.Dot(n, P[q[0]]); var k = new[] { n.x * (double)n.x, n.x * (double)n.y, n.x * (double)n.z, n.x * d, n.y * (double)n.y, n.y * (double)n.z, n.y * d, n.z * (double)n.z, n.z * d, d * d };
            foreach (int v in q) { at[v].Add(t); for (int i = 0; i < 10; i++) Q[v][i] += k[i] * w; }
        }
        for (int v = 0; v < P.Length; v++) Offer(v);
    }
    void Add(int f, int a, int b, int c) { Tri.Add(new[] { a, b, c }); Side.Add(f); }

    readonly PriorityQueue<(int u, int v, int su), double> queue = new PriorityQueue<(int, int, int), double>();

    IEnumerable<int> Around(int u) { var s = new HashSet<int>(); foreach (int t in at[u]) foreach (int v in Tri[t]) if (v != u && s.Add(v)) yield return v; }

    double Cost(int u, int v)
    {
        V p = P[v]; double[] a = Q[u], b = Q[v]; double E(int i) => a[i] + b[i];
        double e = E(0) * p.x * p.x + 2 * E(1) * p.x * p.y + 2 * E(2) * p.x * p.z + 2 * E(3) * p.x + E(4) * p.y * p.y + 2 * E(5) * p.y * p.z + 2 * E(6) * p.y + E(7) * p.z * p.z + 2 * E(8) * p.z + E(9);
        double l = (P[u] - p).Len; return Math.Max(0, e) + 2e-7 * l * l;
    }
    void Offer(int u)
    {
        // the best place this point can go to
        int best = -1; double c = double.MaxValue;
        foreach (int v in Around(u)) { if ((Mask[u] & Mask[v]) != Mask[u]) continue; double k = Cost(u, v); if (k < c && Allowed(u, v)) { c = k; best = v; } }
        if (best >= 0) queue.Enqueue((u, best, stamp[u]), c);
    }
    public static void Flat(V d, int f, out float s, out float t) { V n = Cube.Dir(f, 0, 0), a = (Cube.Dir(f, 1, 0) * 1.41421356f - n), b = (Cube.Dir(f, 0, 1) * 1.41421356f - n); float k = 1 / V.Dot(d, n); s = MathF.Atan(V.Dot(d, a) * k) * 4 / MathF.PI; t = MathF.Atan(V.Dot(d, b) * k) * 4 / MathF.PI; }

    bool Allowed(int u, int v)
    {
        if ((Mask[u] & Mask[v]) != Mask[u]) return false;
        int shared = 0; var nu = new HashSet<int>(Around(u)); foreach (int w in Around(v)) if (nu.Contains(w)) shared++; if (shared != 2) return false;
        foreach (int t in at[u])
        {
            var q = Tri[t]; if (q[0] == v || q[1] == v || q[2] == v) continue;
            int a = q[0] == u ? v : q[0], b = q[1] == u ? v : q[1], c = q[2] == u ? v : q[2]; int f = Side[t];
            Flat(Dir[a], f, out float ax, out float ay); Flat(Dir[b], f, out float bx, out float by); Flat(Dir[c], f, out float cx, out float cy);
            float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), l = MathF.Max((bx - ax) * (bx - ax) + (by - ay) * (by - ay), MathF.Max((cx - ax) * (cx - ax) + (cy - ay) * (cy - ay), (cx - bx) * (cx - bx) + (cy - by) * (cy - by)));
            if (area < 0.10f * l) return false;                                               // no thin or turned triangles in the picture
            V n = V.Cross(P[b] - P[a], P[c] - P[a]).Norm, o = V.Cross(P[q[1]] - P[q[0]], P[q[2]] - P[q[0]]).Norm;
            if (V.Dot(n, o) < 0.25f || V.Dot(n, (P[a] + P[b] + P[c]).Norm) < 0.08f) return false;   // no folds
        }
        return true;
    }

    public void Down(int target)
    {
        while (Count > target && queue.TryDequeue(out var e, out double cost))
        {
            int u = e.u, v = e.v; if (stamp[u] != e.su || at[u].Count == 0) continue;
            if (at[v].Count == 0 || !Allowed(u, v)) { stamp[u]++; Offer(u); continue; }
            double now = Cost(u, v); if (now > cost * 1.05 + 1e-12) { stamp[u]++; Offer(u); continue; }
            var touched = new HashSet<int>(Around(u));
            foreach (int t in at[u])
            {
                var q = Tri[t]; if (q[0] == v || q[1] == v || q[2] == v) { dead[t] = true; Count--; foreach (int w in q) if (w != u) at[w].Remove(t); }
                else { for (int i = 0; i < 3; i++) if (q[i] == u) q[i] = v; at[v].Add(t); }
            }
            at[u].Clear(); for (int i = 0; i < 10; i++) Q[v][i] += Q[u][i]; stamp[u]++;
            foreach (int w in touched) { stamp[w]++; Offer(w); }
        }
    }
    public List<(int[] q, int f)> Now() { var l = new List<(int[], int)>(); for (int t = 0; t < Tri.Count; t++) if (!dead[t]) l.Add(((int[])Tri[t].Clone(), Side[t])); return l; }
}


// One level: the triangles that are left, and their points moved along their own direction (the picture stays right) so that
// the flat triangles run as close to the detailed surface as they can. A flat triangle is linear in 1 / radius, so the best radii
// are the answer of one linear system. Edges are turned over where the other diagonal follows the surface better.
class Lod
{
    public V[] Dir, P, N; public List<(int[] q, int f)> Tri; public Dictionary<(int, int), V> X = new Dictionary<(int, int), V>(); public float Before, Rms, Worst;
    readonly Baked hi; readonly double[] inv;      // 1 / radius of every point

    public Lod(Simple m, Baked hi, bool fit = true)
    {
        this.hi = hi; Dir = m.Dir; P = (V[])m.P.Clone(); Tri = m.Now(); inv = new double[P.Length]; for (int i = 0; i < P.Length; i++) inv[i] = 1.0 / P[i].Len;
        Off(); Before = Rms; if (fit) { for (int k = 0; k < 6; k++) { Fit(); if (Turn() == 0) break; } Fit(); for (int i = 0; i < P.Length; i++) P[i] = Dir[i] * (float)(1 / inv[i]); Off(); }
    }

    const int Grid = 14;
    // even places in a triangle: weights of the three directions, wanted 1 / radius, how much it counts
    IEnumerable<(double a, double b, double c, double want, double r)> Places(int[] q)
    {
        V A = Dir[q[0]], B = Dir[q[1]], C = Dir[q[2]];
        for (int i = 0; i < Grid; i++) for (int j = 0; j < Grid - i; j++) for (int up = 0; up < (j < Grid - i - 1 ? 2 : 1); up++)
        {
            float o = up == 0 ? 1 / 3f : 2 / 3f, b = (i + o) / Grid, c = (j + o) / Grid, a = 1 - b - c; V d = A * a + B * b + C * c; float l = d.Len, r = hi.Rad(d * (1 / l)); yield return (a / l, b / l, c / l, 1.0 / r, r);
        }
    }
    float Area(int[] q) => V.Cross(Dir[q[1]] - Dir[q[0]], Dir[q[2]] - Dir[q[0]]).Len / (Grid * Grid);

    void Fit()
    {
        var id = new Dictionary<int, int>(); var back = new List<int>(); foreach (var (q, _) in Tri) foreach (int v in q) if (id.TryAdd(v, back.Count)) back.Add(v); int n = back.Count; var M = new double[n][]; var y = new double[n]; for (int i = 0; i < n; i++) M[i] = new double[n];
        double all = 0; foreach (var (q, _) in Tri)
        {
            double w0 = Area(q); int[] g = { id[q[0]], id[q[1]], id[q[2]] };
            foreach (var s in Places(q)) { double w = w0 * s.r * s.r * s.r * s.r; all += w; double[] k = { s.a, s.b, s.c }; for (int i = 0; i < 3; i++) { y[g[i]] += w * k[i] * s.want; for (int j = 0; j < 3; j++) M[g[i]][g[j]] += w * k[i] * k[j]; } }
        }
        double hold = all / n * 0.003; for (int i = 0; i < n; i++) { M[i][i] += hold; y[i] += hold * inv[back[i]]; }
        // conjugate gradients
        var x = new double[n]; for (int i = 0; i < n; i++) x[i] = inv[back[i]]; double[] Mul(double[] v) { var o = new double[n]; Parallel.For(0, n, i => { double s = 0; var r = M[i]; for (int j = 0; j < n; j++) s += r[j] * v[j]; o[i] = s; }); return o; }
        var ax = Mul(x); var re = new double[n]; var p = new double[n]; double rr = 0; for (int i = 0; i < n; i++) { re[i] = p[i] = y[i] - ax[i]; rr += re[i] * re[i]; } double start = rr;
        for (int k = 0; k < 300 && rr > start * 1e-14 && rr > 0; k++) { var ap = Mul(p); double pa = 0; for (int i = 0; i < n; i++) pa += p[i] * ap[i]; double al = rr / pa, old = rr; rr = 0; for (int i = 0; i < n; i++) { x[i] += al * p[i]; re[i] -= al * ap[i]; rr += re[i] * re[i]; } for (int i = 0; i < n; i++) p[i] = re[i] + rr / old * p[i]; }
        for (int i = 0; i < n; i++) inv[back[i]] = x[i];
    }

    double Miss(int[] q) { double e = 0; foreach (var s in Places(q)) { double d = 1 / (s.a * inv[q[0]] + s.b * inv[q[1]] + s.c * inv[q[2]]) - s.r; e += d * d; } return e * Area(q); }

    int Turn()
    {
        var edge = new Dictionary<(int, int), int>(); for (int t = 0; t < Tri.Count; t++) for (int i = 0; i < 3; i++) edge[(Tri[t].q[i], Tri[t].q[(i + 1) % 3])] = t; int done = 0; var used = new HashSet<int>();
        foreach (var kv in new List<KeyValuePair<(int, int), int>>(edge))
        {
            var (a, b) = kv.Key; if (a > b || !edge.TryGetValue((b, a), out int t2)) continue; int t1 = kv.Value; if (Tri[t1].f != Tri[t2].f || used.Contains(t1) || used.Contains(t2)) continue;
            int c = Other(Tri[t1].q, a, b), d = Other(Tri[t2].q, a, b); if (edge.ContainsKey((c, d)) || edge.ContainsKey((d, c))) continue; int f = Tri[t1].f; int[] n1 = { a, d, c }, n2 = { d, b, c }; if (!Good(n1, f) || !Good(n2, f)) continue;
            if (Miss(n1) + Miss(n2) < 0.97 * (Miss(Tri[t1].q) + Miss(Tri[t2].q))) { Tri[t1] = (n1, f); Tri[t2] = (n2, f); used.Add(t1); used.Add(t2); edge[(c, d)] = t1; done++; }
        }
        return done;
    }
    static int Other(int[] q, int a, int b) => q[0] != a && q[0] != b ? q[0] : q[1] != a && q[1] != b ? q[1] : q[2];
    bool Good(int[] q, int f)
    {
        Simple.Flat(Dir[q[0]], f, out float ax, out float ay); Simple.Flat(Dir[q[1]], f, out float bx, out float by); Simple.Flat(Dir[q[2]], f, out float cx, out float cy);
        float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), l = MathF.Max((bx - ax) * (bx - ax) + (by - ay) * (by - ay), MathF.Max((cx - ax) * (cx - ax) + (cy - ay) * (cy - ay), (cx - bx) * (cx - bx) + (cy - by) * (cy - by))); return area > 0.10f * l;
    }

    void Off() { double e = 0, w = 0, r = 0, worst = 0; foreach (var (q, _) in Tri) { double k = Area(q); foreach (var s in Places(q)) { double d = 1 / (s.a * inv[q[0]] + s.b * inv[q[1]] + s.c * inv[q[2]]) - s.r; e += d * d * k; w += k; r += s.r * k; worst = Math.Max(worst, Math.Abs(d)); } } r /= w; Rms = (float)(Math.Sqrt(e / w) / r); Worst = (float)(worst / r); }

    // normals and tangents of the points
    public void Frames(Lod from = null)
    {
        if (from != null) N = from.N; else { N = new V[P.Length]; foreach (var (q, f) in Tri) for (int i = 0; i < 3; i++) { V p = P[q[i]], e1 = (P[q[(i + 1) % 3]] - p).Norm, e2 = (P[q[(i + 2) % 3]] - p).Norm; N[q[i]] += V.Cross(e1, e2).Norm * MathF.Acos(Math.Clamp(V.Dot(e1, e2), -1, 1)); } for (int i = 0; i < N.Length; i++) N[i] = N[i].Norm; }
        foreach (var (q, f) in Tri)
        {
            V p0 = P[q[0]], e1 = P[q[1]] - p0, e2 = P[q[2]] - p0; Simple.Flat(Dir[q[0]], f, out float s0, out float t0); Simple.Flat(Dir[q[1]], f, out float s1, out float t1); Simple.Flat(Dir[q[2]], f, out float s2, out float t2); V tan = e1 * (t2 - t0) - e2 * (t1 - t0);
            for (int i = 0; i < 3; i++) { V p = P[q[i]], nn = N[q[i]], a1 = (P[q[(i + 1) % 3]] - p).Norm, a2 = (P[q[(i + 2) % 3]] - p).Norm; V t = (tan - nn * V.Dot(tan, nn)).Norm * MathF.Acos(Math.Clamp(V.Dot(a1, a2), -1, 1)); X.TryGetValue((q[i], f), out V old); X[(q[i], f)] = old + t; }
        }
        foreach (var k in new List<(int, int)>(X.Keys)) if (from != null && from.X.TryGetValue(k, out V same)) X[k] = same; else X[k] = X[k].Norm;
    }
}

static class LowPoly
{
    const int Gut = 8;

    static readonly int[] Want = { 300, 120, 48 }, WantMain = { 800, 300, 100 };

    static void Main(string[] arg)
    {
        if (arg[0] == "test") { Test(int.Parse(arg[1]), arg[2]); return; }
        string dir = arg[0]; int first = int.Parse(arg[1]), last = int.Parse(arg[2]); Directory.CreateDirectory(dir);
        for (int n = first; n <= last; n++)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); var look = Program.Variation(n); string name = n == 0 ? "asteroid_main" : $"asteroid_{n:00}";
            var a = new Asteroid(look, n + 1, n == 0 ? Program.Reference() : null); int T = n == 0 ? 2048 : 1024; var hi = new Baked(a, T * 2);
            var m = new Simple(a, n == 0 ? 96 : 64); var lods = new List<Lod>(); foreach (int k in n == 0 ? WantMain : Want) { m.Down(k); lods.Add(new Lod(m, hi)); }
            var l0 = lods[0]; l0.Frames(); for (int i = 1; i < lods.Count; i++) lods[i].Frames(l0);      // the normals of the first level serve all levels: one picture fits every one
            Pictures(l0, hi, T, Path.Combine(dir, name));
            WriteMesh(lods, look.size * 0.0254f, T, Path.Combine(dir, name + ".mesh")); WriteObj(lods, look.size, T, dir, name);
            Console.WriteLine($"{name}: triangles {string.Join(" / ", lods.ConvertAll(l => l.Tri.Count))}, off the surface {string.Join(" / ", lods.ConvertAll(l => $"{l.Rms * 100:F2}%"))} of the radius, {w.ElapsedMilliseconds / 1000f:F1} s");
        }
    }

    static List<(int v, int f)> Points(Lod l, out List<int> tr)
    {
        var idx = new Dictionary<(int, int), int>(); var vs = new List<(int v, int f)>(); tr = new List<int>();
        foreach (var (q, f) in l.Tri) foreach (int v in q) { if (!idx.TryGetValue((v, f), out int i)) { i = vs.Count; idx[(v, f)] = i; vs.Add((v, f)); } tr.Add(i); }
        return vs;
    }
    static (float u, float v) Place(Lod l, int v, int f, int T) { int CW = T / 3, CH = T / 2; Simple.Flat(l.Dir[v], f, out float s, out float t); return (((f % 3) * CW + Gut + (s + 1) * 0.5f * (CW - 2 * Gut)) / T, ((f / 3) * CH + Gut + (t + 1) * 0.5f * (CH - 2 * Gut)) / T); }

    static void WriteMesh(List<Lod> lods, float size, int T, string path)
    {
        using var o = new BinaryWriter(File.Create(path)); o.Write(lods.Count);
        foreach (var l in lods)
        {
            var vs = Points(l, out var tr); o.Write(vs.Count); o.Write(tr.Count);
            foreach (var (v, f) in vs)
            {
                V p = l.P[v] * size, nn = l.N[v], t = l.X[(v, f)]; var uv = Place(l, v, f, T);
                // Unity is left-handed: x turns over, and with it the order of the corners and the sign of the tangent frame
                foreach (float x in new[] { -p.x, p.y, p.z, -nn.x, nn.y, nn.z, -t.x, t.y, t.z, uv.u, uv.v }) o.Write(x);
            }
            for (int i = 0; i < tr.Count; i += 3) { o.Write(tr[i]); o.Write(tr[i + 2]); o.Write(tr[i + 1]); }
        }
    }

    // for 3ds Max: name.obj, name_LOD1.obj, name_LOD2.obj
    static void WriteObj(List<Lod> lods, float size, int T, string dir, string name)
    {
        for (int k = 0; k < lods.Count; k++)
        {
            var l = lods[k]; string n = k == 0 ? name : name + "_LOD" + k; var c = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder(); var id = new Dictionary<int, int>(); var vs = Points(l, out var tr);
            sb.Append("g ").Append(n).Append('\n'); foreach (var (v, f) in vs) if (!id.ContainsKey(v)) { id[v] = id.Count + 1; V p = l.P[v] * size; sb.Append(FormattableString.Invariant($"v {p.x:F4} {p.y:F4} {p.z:F4}\n")); }
            foreach (var kv in id) { V q = l.N[kv.Key]; sb.Append(FormattableString.Invariant($"vn {q.x:F5} {q.y:F5} {q.z:F5}\n")); }
            foreach (var (v, f) in vs) { var uv = Place(l, v, f, T); sb.Append(FormattableString.Invariant($"vt {uv.u:F6} {uv.v:F6}\n")); }
            sb.Append("s 1\n"); for (int i = 0; i < tr.Count; i += 3) { sb.Append('f'); for (int j = 0; j < 3; j++) { int a = tr[i + j], g = id[vs[a].v]; sb.Append($" {g}/{a + 1}/{g}"); } sb.Append('\n'); }
            File.WriteAllText(Path.Combine(dir, n + ".obj"), sb.ToString());
        }
    }

    // how many triangles are enough: errors and a picture, detailed surface on the left, fewer and fewer triangles to the right
    static void Test(int n, string dir)
    {
        var look = Program.Variation(n); var a = new Asteroid(look, n + 1, n == 0 ? Program.Reference() : null); int T = n == 0 ? 2048 : 1024; var hi = new Baked(a, T * 2); var m = new Simple(a, n == 0 ? 96 : 64);
        int[] want = n == 0 ? new[] { 9000, 2000, 1200, 800, 360, 100 } : new[] { 4000, 800, 500, 300, 160, 56 }; const int Z = 420; var img = new byte[Z * (want.Length + 1) * Z * 2 * 3]; int W = Z * (want.Length + 1);
        float top = 0; foreach (var r in hi.R) top = MathF.Max(top, r); V light = new V(-0.62f, 0.55f, 0.56f).Norm; var full = new bool[2][]; Lod first = null;
        // the detailed surface as a fine mesh
        int G = 260; var gp = new List<V>(); var gt = new List<(int[] q, int f)>(); for (int f = 0; f < 6; f++) { int o = gp.Count; for (int j = 0; j <= G; j++) for (int i = 0; i <= G; i++) { V d = Cube.Dir(f, i * 2f / G - 1, j * 2f / G - 1); gp.Add(d * hi.Rad(d)); } for (int j = 0; j < G; j++) for (int i = 0; i < G; i++) { int k = o + j * (G + 1) + i; gt.Add((new[] { k, k + 1, k + G + 2 }, f)); gt.Add((new[] { k, k + G + 2, k + G + 1 }, f)); } }
        var ga = gp.ToArray();
        for (int c = 0; c <= want.Length; c++)
        {
            Lod l = null; byte[] alb = null, nm = null;
            if (c > 0)
            {
                m.Down(want[c - 1]); l = new Lod(m, hi, c > 1); if (c <= 5 - 1 || first == null) { l.Frames(); first = l; Pictures(l, hi, T, null, out alb, out nm); lastA = alb; lastN = nm; } else { l.Frames(first); alb = lastA; nm = lastN; }
            }
            string iou = "";
            for (int s = 0; s < 2; s++)
            {
                V look2(V p) => s == 0 ? p : new V(-p.z, p.y, p.x); V back(V p) => s == 0 ? p : new V(p.z, p.y, -p.x);
                var on = new bool[Z * Z];
                Raster(c == 0 ? ga : l.P, c == 0 ? gt : l.Tri, look2, Z, top * 1.03f, (t, b0, b1, b2, px, py) =>
                {
                    V nor, col;
                    if (c == 0) { var q = gt[t].q; V d = (ga[q[0]] * b0 + ga[q[1]] * b1 + ga[q[2]] * b2).Norm; col = hi.Colour(d); Cube.Face(d, out int hf, out float hs, out float ht); int xi = Math.Clamp((int)((hs + 1) * 0.5f * (hi.CW - 2 * Baked.Gut) + Baked.Gut), 0, hi.CW - 1), yi = Math.Clamp((int)((ht + 1) * 0.5f * (hi.CH - 2 * Baked.Gut) + Baked.Gut), 0, hi.CH - 1); nor = hi.NormalAt(hf, xi, yi); }
                    else
                    {
                        var (q, f) = l.Tri[t]; var u0 = Place(l, q[0], f, T); var u1 = Place(l, q[1], f, T); var u2 = Place(l, q[2], f, T); int x = Math.Clamp((int)((u0.u * b0 + u1.u * b1 + u2.u * b2) * T), 0, T - 1), y = T - 1 - Math.Clamp((int)((u0.v * b0 + u1.v * b1 + u2.v * b2) * T), 0, T - 1), e = (y * T + x) * 3;
                        float Lin(byte v) { float g = v / 255f; return g <= 0.04045f ? g / 12.92f : MathF.Pow((g + 0.055f) / 1.055f, 2.4f); } col = new V(Lin(alb[e]), Lin(alb[e + 1]), Lin(alb[e + 2]));
                        V nn = l.N[q[0]] * b0 + l.N[q[1]] * b1 + l.N[q[2]] * b2, tx = l.X[(q[0], f)] * b0 + l.X[(q[1], f)] * b1 + l.X[(q[2], f)] * b2, bt = V.Cross(nn, tx); nor = (tx * (nm[e] / 127.5f - 1) + bt * (nm[e + 1] / 127.5f - 1) + nn * (nm[e + 2] / 127.5f - 1)).Norm;
                    }
                    float lit = MathF.Max(0, V.Dot(look2(nor), light)) * 2.6f + 0.05f; int oo = ((s * Z + py) * W + c * Z + px) * 3; img[oo] = Program.B(Program.ToSrgb(col.x * lit)); img[oo + 1] = Program.B(Program.ToSrgb(col.y * lit)); img[oo + 2] = Program.B(Program.ToSrgb(col.z * lit)); on[py * Z + px] = true;
                });
                if (c == 0) full[s] = on; else { int both = 0, any = 0; for (int i = 0; i < on.Length; i++) { if (on[i] && full[s][i]) both++; if (on[i] || full[s][i]) any++; } iou += $" {100f * both / any:F1}%"; }
            }
            if (c > 0) Console.WriteLine($"{n}: {l.Tri.Count} triangles, {Points(l, out _).Count} points, off the surface {l.Before * 100:F2}% -> {l.Rms * 100:F2}% of the radius (worst {l.Worst * 100:F1}%), outline same{iou}");
        }
        Program.Png(Path.Combine(dir, $"test_{n:00}.png"), W, Z * 2, img);
    }
    static byte[] lastA, lastN;
    static void Raster(V[] P, List<(int[] q, int f)> tri, Func<V, V> look, int Z, float half, Action<int, float, float, float, int, int> put)
    {
        var depth = new float[Z * Z]; Array.Fill(depth, -1e9f); var who = new (int t, float a, float b, float c)[Z * Z];
        for (int t = 0; t < tri.Count; t++)
        {
            V S(int i) { V p = look(P[tri[t].q[i]]); return new V((p.x / half + 1) * 0.5f * Z, (1 - p.y / half) * 0.5f * Z, p.z); } V A = S(0), B = S(1), C = S(2); float d = (B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y); if (d >= 0) continue;
            for (int y = Math.Max(0, (int)MathF.Min(A.y, MathF.Min(B.y, C.y))); y <= Math.Min(Z - 1, (int)MathF.Max(A.y, MathF.Max(B.y, C.y))); y++) for (int x = Math.Max(0, (int)MathF.Min(A.x, MathF.Min(B.x, C.x))); x <= Math.Min(Z - 1, (int)MathF.Max(A.x, MathF.Max(B.x, C.x))); x++)
            {
                float px = x + 0.5f - A.x, py = y + 0.5f - A.y, b = (px * (C.y - A.y) - (C.x - A.x) * py) / d, c = ((B.x - A.x) * py - px * (B.y - A.y)) / d, a = 1 - b - c; if (a < 0 || b < 0 || c < 0) continue;
                float z = A.z * a + B.z * b + C.z * c; if (z > depth[y * Z + x]) { depth[y * Z + x] = z; who[y * Z + x] = (t, a, b, c); }
            }
        }
        Parallel.For(0, Z, y => { for (int x = 0; x < Z; x++) { if (depth[y * Z + x] < -1e8f) continue; var w = who[y * Z + x]; put(w.t, w.a, w.b, w.c, x, y); } });
    }
    static void Pictures(Lod l, Baked hi, int T, string path) => Pictures(l, hi, T, path, out _, out _);
    static void Uv(Lod m, int v, int f, out float s, out float t) => Simple.Flat(m.Dir[v], f, out s, out t);

    static void Pictures(Lod m, Baked hi, int T, string path, out byte[] albedo, out byte[] normal)
    {
        var lod = m.Tri; var N = m.N; var X = m.X;
        int CW = T / 3, CH = T / 2; float Px(float s, int c) => Gut + (s + 1) * 0.5f * (c - 2 * Gut);
        // the detailed surface: normals, and how much of the sky each place sees
        var nor = new V[hi.R.Length]; Parallel.For(0, 6 * hi.CH, r => { for (int i = 0; i < hi.CW; i++) nor[r * hi.CW + i] = hi.NormalAt(r / hi.CH, i, r % hi.CH); });
        int step = T / 256, ow = hi.CW / step + 2, oh = hi.CH / step + 2; var sky = new float[6 * ow * oh]; var rays = new V[40];
        for (int i = 0; i < rays.Length; i++) { float r = MathF.Sqrt((i + 0.5f) / rays.Length), h = i * 2.39996f; rays[i] = new V(r * MathF.Cos(h), r * MathF.Sin(h), MathF.Sqrt(1 - r * r)); }
        Parallel.For(0, 6 * oh, row =>
        {
            int f = row / oh, j = Math.Min((row % oh) * step, hi.CH - 1);
            for (int c = 0; c < ow; c++)
            {
                int i = Math.Min(c * step, hi.CW - 1), k = (f * hi.CH + j) * hi.CW + i; V p = hi.Pos[k], d = p.Norm, n = (nor[k] + d * 0.35f).Norm, a = V.Cross(n, MathF.Abs(n.y) < 0.9f ? new V(0, 1, 0) : new V(1, 0, 0)).Norm, b = V.Cross(n, a); float open = 0;
                foreach (var y in rays) { V dir = a * y.x + b * y.y + n * y.z; bool free = true; for (float t = 0.012f; t < 0.7f; t *= 1.35f) { V q = p + n * 0.004f + dir * t; float l = q.Len; if (l < hi.Rad(q * (1 / l))) { free = false; break; } } if (free) open++; }
                sky[row * ow + c] = open / rays.Length;
            }
        });

        var owner = new int[6 * CW * CH]; Array.Fill(owner, -1);
        var flat = new (float x, float y)[lod.Count, 3];
        for (int t = 0; t < lod.Count; t++)
        {
            var (q, f) = lod[t]; for (int i = 0; i < 3; i++) { Uv(m, q[i], f, out float s, out float v); flat[t, i] = (Px(s, CW), Px(v, CH)); }
            float x0 = MathF.Min(flat[t, 0].x, MathF.Min(flat[t, 1].x, flat[t, 2].x)), x1 = MathF.Max(flat[t, 0].x, MathF.Max(flat[t, 1].x, flat[t, 2].x)), y0 = MathF.Min(flat[t, 0].y, MathF.Min(flat[t, 1].y, flat[t, 2].y)), y1 = MathF.Max(flat[t, 0].y, MathF.Max(flat[t, 1].y, flat[t, 2].y));
            for (int j = (int)y0; j <= (int)y1; j++) for (int i = (int)x0; i <= (int)x1; i++) { if (i >= CW || j >= CH) continue; Bary(flat, t, i + 0.5f, j + 0.5f, out float a, out float b, out float c); if (a >= -1e-3f && b >= -1e-3f && c >= -1e-3f) owner[(f * CH + j) * CW + i] = t; }
        }
        var alb = new byte[T * T * 3]; var nm = new byte[T * T * 3]; for (int i = 0; i < T * T; i++) { nm[i * 3] = nm[i * 3 + 1] = 128; nm[i * 3 + 2] = 255; alb[i * 3] = 110; alb[i * 3 + 1] = 104; alb[i * 3 + 2] = 95; }
        int holes = 0;
        Parallel.For(0, 6 * CH, row =>
        {
            int f = row / CH, j = row % CH;
            for (int i = 0; i < CW; i++)
            {
                int ci = Math.Clamp(i, Gut, CW - Gut - 1), cj = Math.Clamp(j, Gut, CH - Gut - 1), t = owner[(f * CH + cj) * CW + ci]; if (t < 0) { System.Threading.Interlocked.Increment(ref holes); continue; }
                var q = lod[t].q; V col = default, sum = default;
                for (int k = 0; k < 4; k++)
                {
                    Bary(flat, t, ci + 0.25f + 0.5f * (k & 1), cj + 0.25f + 0.5f * (k >> 1), out float a, out float b, out float c); a = MathF.Max(0, a); b = MathF.Max(0, b); c = MathF.Max(0, c); float l = 1 / (a + b + c); a *= l; b *= l; c *= l;
                    V n = N[q[0]] * a + N[q[1]] * b + N[q[2]] * c, tx = X[(q[0], f)] * a + X[(q[1], f)] * b + X[(q[2], f)] * c, bt = V.Cross(n, tx), d = (m.P[q[0]] * a + m.P[q[1]] * b + m.P[q[2]] * c).Norm;
                    Cube.Face(d, out int hf, out float hs, out float ht); float x = Math.Clamp((hs + 1) * 0.5f * (hi.CW - 2 * Baked.Gut) + Baked.Gut - 0.5f, 0, hi.CW - 1.001f), y = Math.Clamp((ht + 1) * 0.5f * (hi.CH - 2 * Baked.Gut) + Baked.Gut - 0.5f, 0, hi.CH - 1.001f); int xi = (int)x, yi = (int)y, o = (hf * hi.CH + yi) * hi.CW + xi; float fx = x - xi, fy = y - yi;
                    V h = ((nor[o] * (1 - fx) + nor[o + 1] * fx) * (1 - fy) + (nor[o + hi.CW] * (1 - fx) + nor[o + hi.CW + 1] * fx) * fy).Norm;
                    // the frame of the shader, turned inside out
                    V r0 = V.Cross(bt, n), r1 = V.Cross(n, tx), r2 = V.Cross(tx, bt); float det = V.Dot(tx, r0); V local = new V(V.Dot(h, r0), V.Dot(h, r1), V.Dot(h, r2)) * (det < 0 ? -1 : 1); sum += local.Norm;
                    float sx = x / step, sy = y / step; int si = (int)sx, sj = (int)sy; sx -= si; sy -= sj; int so = (hf * oh + sj) * ow + si; float ao = (sky[so] * (1 - sx) + sky[so + 1] * sx) * (1 - sy) + (sky[so + ow] * (1 - sx) + sky[so + ow + 1] * sx) * sy;
                    col += hi.Colour(d) * (0.35f + 0.65f * ao);
                }
                sum.z = MathF.Max(sum.z, 0.2f); sum = sum.Norm; col = col * 0.25f; int e = ((T - 1 - ((f / 3) * CH + j)) * T + (f % 3) * CW + i) * 3;
                nm[e] = Program.B(sum.x * 0.5f + 0.5f); nm[e + 1] = Program.B(sum.y * 0.5f + 0.5f); nm[e + 2] = Program.B(sum.z * 0.5f + 0.5f); alb[e] = Program.B(Program.ToSrgb(col.x)); alb[e + 1] = Program.B(Program.ToSrgb(col.y)); alb[e + 2] = Program.B(Program.ToSrgb(col.z));
            }
        });
        if (holes > 0) Console.WriteLine($"  {holes} points of the picture found no triangle");
        albedo = alb; normal = nm; if (path == null) return;
        Program.Png(path + "_albedo.png", T, T, alb); Program.Png(path + "_normal.png", T, T, nm);
    }
    static void Bary((float x, float y)[,] p, int t, float x, float y, out float a, out float b, out float c)
    {
        float x0 = p[t, 0].x, y0 = p[t, 0].y, x1 = p[t, 1].x - x0, y1 = p[t, 1].y - y0, x2 = p[t, 2].x - x0, y2 = p[t, 2].y - y0, d = x1 * y2 - x2 * y1; x -= x0; y -= y0; b = (x * y2 - x2 * y) / d; c = (x1 * y - x * y1) / d; a = 1 - b - c;
    }
}
