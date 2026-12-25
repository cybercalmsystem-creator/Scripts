// Light asteroids for Unity: four levels of detail each, colour with baked shade and a normal map baked from the detailed surface.
// Usage: AsteroidsForUnity <out folder> <first> <last>      (numbers as in CrateredAsteroids: 0 = main, 1..30)
// Writes name.mesh (read by AsteroidSetup.cs in Unity), name_albedo.png, name_normal.png (OpenGL, Y+).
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

static class ForUnity
{
    const int Gut = 8;

    static void Main(string[] arg)
    {
        string dir = arg[0]; int first = int.Parse(arg[1]), last = int.Parse(arg[2]); Directory.CreateDirectory(dir);
        for (int n = first; n <= last; n++)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); var look = Program.Variation(n); string name = n == 0 ? "asteroid_main" : $"asteroid_{n:00}";
            var a = new Asteroid(look, n + 1, n == 0 ? Program.Reference() : null); int T = n == 0 ? 2048 : 1024; var hi = new Baked(a, T * 2);
            var m = new Simple(a, n == 0 ? 96 : 64); int[] want = n == 0 ? new[] { 9000, 2800, 800, 200 } : new[] { 4000, 1300, 380, 110 }; var lods = new List<List<(int[] q, int f)>>();
            foreach (int k in want) { m.Down(k); lods.Add(m.Now()); }

            // normals of the first level serve all levels, so the picture lies right on every one
            var N = new V[m.P.Length]; var X = new Dictionary<(int, int), V>();
            foreach (var (q, f) in lods[0]) for (int i = 0; i < 3; i++) { V p = m.P[q[i]], e1 = (m.P[q[(i + 1) % 3]] - p).Norm, e2 = (m.P[q[(i + 2) % 3]] - p).Norm; N[q[i]] += V.Cross(e1, e2).Norm * MathF.Acos(Math.Clamp(V.Dot(e1, e2), -1, 1)); }
            for (int i = 0; i < N.Length; i++) N[i] = N[i].Norm;
            foreach (var (q, f) in lods[0])
            {
                V p0 = m.P[q[0]], e1 = m.P[q[1]] - p0, e2 = m.P[q[2]] - p0; Uv(m, q[0], f, out float s0, out float t0); Uv(m, q[1], f, out float s1, out float t1); Uv(m, q[2], f, out float s2, out float t2);
                V tan = e1 * (t2 - t0) - e2 * (t1 - t0);
                for (int i = 0; i < 3; i++) { V p = m.P[q[i]], nn = N[q[i]], a1 = (m.P[q[(i + 1) % 3]] - p).Norm, a2 = (m.P[q[(i + 2) % 3]] - p).Norm; V t = (tan - nn * V.Dot(tan, nn)).Norm * MathF.Acos(Math.Clamp(V.Dot(a1, a2), -1, 1)); X.TryGetValue((q[i], f), out V old); X[(q[i], f)] = old + t; }
            }
            foreach (var k in new List<(int, int)>(X.Keys)) X[k] = X[k].Norm;

            Pictures(m, lods[0], N, X, hi, T, Path.Combine(dir, name)); int CW = T / 3, CH = T / 2;

            using (var o = new BinaryWriter(File.Create(Path.Combine(dir, name + ".mesh"))))
            {
                float size = look.size * 0.0254f; o.Write(lods.Count);
                foreach (var lod in lods)
                {
                    var idx = new Dictionary<(int, int), int>(); var vs = new List<(int v, int f)>(); var tr = new List<int>();
                    foreach (var (q, f) in lod) foreach (int v in q) { if (!idx.TryGetValue((v, f), out int i)) { i = vs.Count; idx[(v, f)] = i; vs.Add((v, f)); } tr.Add(i); }
                    o.Write(vs.Count); o.Write(tr.Count);
                    foreach (var (v, f) in vs)
                    {
                        V p = m.P[v] * size, nn = N[v], t = X[(v, f)]; Uv(m, v, f, out float s, out float tt);
                        // Unity is left-handed: x turns over, and with it the order of the corners and the sign of the tangent frame
                        foreach (float x in new[] { -p.x, p.y, p.z, -nn.x, nn.y, nn.z, -t.x, t.y, t.z, ((f % 3) * CW + Gut + (s + 1) * 0.5f * (CW - 2 * Gut)) / T, ((f / 3) * CH + Gut + (tt + 1) * 0.5f * (CH - 2 * Gut)) / T }) o.Write(x);
                    }
                    for (int i = 0; i < tr.Count; i += 3) { o.Write(tr[i]); o.Write(tr[i + 2]); o.Write(tr[i + 1]); }
                }
            }
            Console.WriteLine($"{name}: triangles {string.Join(" / ", lods.ConvertAll(l => l.Count))}, {w.ElapsedMilliseconds / 1000f:F1} s");
        }
    }
    static void Uv(Simple m, int v, int f, out float s, out float t) => Simple.Flat(m.Dir[v], f, out s, out t);

    static void Pictures(Simple m, List<(int[] q, int f)> lod, V[] N, Dictionary<(int, int), V> X, Baked hi, int T, string path)
    {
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
        Program.Png(path + "_albedo.png", T, T, alb); Program.Png(path + "_normal.png", T, T, nm);
    }
    static void Bary((float x, float y)[,] p, int t, float x, float y, out float a, out float b, out float c)
    {
        float x0 = p[t, 0].x, y0 = p[t, 0].y, x1 = p[t, 1].x - x0, y1 = p[t, 1].y - y0, x2 = p[t, 2].x - x0, y2 = p[t, 2].y - y0, d = x1 * y2 - x2 * y1; x -= x0; y -= y0; b = (x * y2 - x2 * y) / d; c = (x1 * y - x * y1) / d; a = 1 - b - c;
    }
}
