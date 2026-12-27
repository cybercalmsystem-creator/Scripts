// The light mesh of the stone ring for 3ds Max and Unity: three levels of detail fitted to the detailed surface (RingRock.cs),
// one picture for all of them: colour with baked shade and a normal map (OpenGL, Y+). The picture holds the ring as three strips, each a third.
// Usage: RingLowPoly <ring picture.bgr> <out folder> <seamless rock.bgr> [triangles of the levels, 720 300 150]
// Writes asteroid_ring.mesh (read by AsteroidSetup.cs in Unity), asteroid_ring.obj, _LOD1.obj, _LOD2.obj, asteroid_ring_highpoly.obj, _albedo.png, _normal.png.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

class RingLow
{
    public const int A = 384, B = 48, Strips = 3, K = A / Strips, T = 2048, Gut = 8; const string Name = "asteroid_ring"; const float Size = 8000;     // points of the first mesh; scene units in one unit of the rock (outer radius about 1.0)
    readonly RingRock r; public V[] P, H, N; int[] mask; List<int>[] at; bool[] dead; double[][] Q; int[] stamp; int count;
    public class Tri { public int[] q = new int[3]; public (float s, float t)[] f = new (float, float)[3]; public int strip; public Tri Copy() { var c = new Tri { strip = strip }; q.CopyTo(c.q, 0); f.CopyTo(c.f, 0); return c; } }
    List<Tri> tri = new List<Tri>(); readonly PriorityQueue<(int u, int v, int su), double> queue = new PriorityQueue<(int, int, int), double>();

    // place in the ring of corner coordinates
    static float Gi(int strip, float s) => (strip * K + s) * (RingRock.NT / (float)A); static float Gj(float t) => (t - B / 4f) * (RingRock.NP / (float)B);     // the seam runs along the back
    V Pos(int strip, float s, float t) => r.At(Gi(strip, s), Gj(t), k => r.P[k], (a, b, x) => a * (1 - x) + b * x);
    V Nor(int strip, float s, float t) => r.At(Gi(strip, s), Gj(t), k => r.N[k], (a, b, x) => a * (1 - x) + b * x);

    public RingLow(RingRock rock)
    {
        r = rock; P = new V[A * B]; mask = new int[A * B]; for (int i = 0; i < A; i++) for (int j = 0; j < B; j++) { P[i * B + j] = Pos(0, i, j); mask[i * B + j] = (i % K == 0 ? 1 << i / K : 0) | (j == 0 ? 8 : 0); } H = (V[])P.Clone();
        for (int i = 0; i < A; i++) for (int j = 0; j < B; j++)
        {
            int a = i * B + j, b = (i + 1) % A * B + j, c = (i + 1) % A * B + (j + 1) % B, d = i * B + (j + 1) % B, st = i / K, s = i % K; var pa = (s, j); var fa = ((float)s, (float)j); var fb = (s + 1f, (float)j); var fc = (s + 1f, j + 1f); var fd = ((float)s, j + 1f);
            void Add(int x, int y, int z, (float, float) fx, (float, float) fy, (float, float) fz) => tri.Add(new Tri { strip = st, q = new[] { x, y, z }, f = new[] { fx, fy, fz } });
            if ((P[a] - P[c]).Len <= (P[b] - P[d]).Len) { Add(a, b, c, fa, fb, fc); Add(a, c, d, fa, fc, fd); } else { Add(a, b, d, fa, fb, fd); Add(b, c, d, fb, fc, fd); }
        }
        count = tri.Count; dead = new bool[count]; at = new List<int>[P.Length]; Q = new double[P.Length][]; stamp = new int[P.Length]; for (int i = 0; i < P.Length; i++) { at[i] = new List<int>(); Q[i] = new double[10]; }
        for (int t = 0; t < count; t++) { var q = tri[t].q; V n = V.Cross(P[q[1]] - P[q[0]], P[q[2]] - P[q[0]]); double w = n.Len * 0.5; n = n.Norm; double d = -V.Dot(n, P[q[0]]); double[] k = { n.x * n.x, n.x * n.y, n.x * n.z, n.x * d, n.y * n.y, n.y * n.z, n.y * d, n.z * n.z, n.z * d, d * d }; foreach (int v in q) { at[v].Add(t); for (int i = 0; i < 10; i++) Q[v][i] += k[i] * w; } }
        for (int v = 0; v < P.Length; v++) Offer(v);
    }
    HashSet<int> Around(int u) { var s = new HashSet<int>(); foreach (int t in at[u]) foreach (int v in tri[t].q) if (v != u) s.Add(v); return s; }
    double Cost(int u, int v) { V p = P[v]; double[] a = Q[u], b = Q[v]; double E(int i) => a[i] + b[i]; double e = E(0) * p.x * p.x + 2 * E(1) * p.x * p.y + 2 * E(2) * p.x * p.z + 2 * E(3) * p.x + E(4) * p.y * p.y + 2 * E(5) * p.y * p.z + 2 * E(6) * p.y + E(7) * p.z * p.z + 2 * E(8) * p.z + E(9); double l = (P[u] - p).Len; return Math.Max(0, e) + 3e-8 * l * l; }
    void Offer(int u) { int best = -1; double c = double.MaxValue; foreach (int v in Around(u)) { if ((mask[u] & mask[v]) != mask[u]) continue; double k = Cost(u, v); if (k < c && Allowed(u, v)) { c = k; best = v; } } if (best >= 0) queue.Enqueue((u, best, stamp[u]), c); }
    static (float s, float t) Corner(int v, Tri t, (float s, float t) near) { float s = v / B - t.strip * K; if (s < 0) s += A; float h = v % B; if (h == 0 && near.t > B / 2) h = B; return (s, h); }
    static bool Good((float s, float t) a, (float s, float t) b, (float s, float t) c, float thin = 0.07f) { const float k = 0.95f; float bx = b.s - a.s, by = (b.t - a.t) * k, x = c.s - a.s, y = (c.t - a.t) * k, area = bx * y - by * x, l = MathF.Max(bx * bx + by * by, MathF.Max(x * x + y * y, (x - bx) * (x - bx) + (y - by) * (y - by))); return area > thin * l; }
    V Out(V p) { float l = MathF.Sqrt(p.x * p.x + p.y * p.y), t = MathF.Atan2(p.y, p.x) / MathF.Tau; if (t < 0) t += 1; int i = (int)(t * RingRock.NT) % RingRock.NT; float m = r.Mid[i] / RingRock.Unit / l; return new V(p.x - p.x * m, p.y - p.y * m, p.z - r.Lift[i] / RingRock.Unit).Norm; }
    bool Allowed(int u, int v)
    {
        var nu = Around(u); int shared = 0; foreach (int w in Around(v)) if (nu.Contains(w)) shared++; if (shared != 2) return false;
        foreach (int t in at[u])
        {
            var x = tri[t]; if (Array.IndexOf(x.q, v) >= 0) continue; int k = Array.IndexOf(x.q, u); var f = ((float s, float t)[])x.f.Clone(); f[k] = Corner(v, x, f[k]); if (f[k].s > K || !Good(f[0], f[1], f[2])) return false;
            if (MathF.Abs(f[0].t - f[1].t) > B * 0.36f || MathF.Abs(f[1].t - f[2].t) > B * 0.36f || MathF.Abs(f[0].t - f[2].t) > B * 0.36f) return false;       // the body keeps its thickness
            V p0 = P[x.q[0]], p1 = P[x.q[1]], p2 = P[x.q[2]], o = V.Cross(p1 - p0, p2 - p0).Norm; if (k == 0) p0 = P[v]; else if (k == 1) p1 = P[v]; else p2 = P[v]; V n = V.Cross(p1 - p0, p2 - p0).Norm; if (V.Dot(n, o) < 0.2f || V.Dot(n, Out((p0 + p1 + p2) * (1 / 3f))) < 0.05f) return false;
        }
        return true;
    }
    public void Down(int want)
    {
        while (count > want && queue.TryDequeue(out var e, out double cost))
        {
            int u = e.u, v = e.v; if (stamp[u] != e.su || at[u].Count == 0) continue; if (at[v].Count == 0 || !Allowed(u, v) || Cost(u, v) > cost * 1.05 + 1e-13) { stamp[u]++; Offer(u); continue; }
            var touched = Around(u); foreach (int t in at[u]) { var x = tri[t]; if (Array.IndexOf(x.q, v) >= 0) { dead[t] = true; count--; foreach (int w in x.q) if (w != u) at[w].Remove(t); } else { int k = Array.IndexOf(x.q, u); x.f[k] = Corner(v, x, x.f[k]); x.q[k] = v; at[v].Add(t); } }
            at[u].Clear(); for (int i = 0; i < 10; i++) Q[v][i] += Q[u][i]; stamp[u]++; foreach (int w in touched) { stamp[w]++; Offer(w); }
        }
    }

    // ---------------- a level of detail ----------------
    public class Lod { public V[] P, N; public List<Tri> tri = new List<Tri>(); public Dictionary<(int, int, int), V> X = new Dictionary<(int, int, int), V>(); public float Rms, Worst; }
    const int Gr = 10;
    static IEnumerable<(float a, float b, float c)> Places() { for (int i = 0; i < Gr; i++) for (int j = 0; j < Gr - i; j++) for (int up = 0; up < (j < Gr - i - 1 ? 2 : 1); up++) { float o = up == 0 ? 1 / 3f : 2 / 3f, b = (i + o) / Gr, c = (j + o) / Gr; yield return (1 - b - c, b, c); } }
    static readonly List<(float a, float b, float c)> places = new List<(float, float, float)>(Places());
    (V p, V n)[] Truth(Tri t) { var o = new (V, V)[places.Count]; for (int k = 0; k < o.Length; k++) { var (a, b, c) = places[k]; float s = t.f[0].s * a + t.f[1].s * b + t.f[2].s * c, h = t.f[0].t * a + t.f[1].t * b + t.f[2].t * c; o[k] = (Pos(t.strip, s, h), Nor(t.strip, s, h).Norm); } return o; }
    static float Area(Tri t) => MathF.Abs((t.f[1].s - t.f[0].s) * (t.f[2].t - t.f[0].t) - (t.f[1].t - t.f[0].t) * (t.f[2].s - t.f[0].s));
    const float Slide = 0.12f;        // how much a shift along the surface counts against a shift off it
    static float Miss(V[] P, int[] q, (V p, V n)[] w, float area) { float e = 0; for (int k = 0; k < w.Length; k++) { var (a, b, c) = places[k]; V d = P[q[0]] * a + P[q[1]] * b + P[q[2]] * c - w[k].p; float n = V.Dot(d, w[k].n); e += n * n + Slide * V.Dot(d, d); } return e * area; }

    public Lod Level()
    {
        var l = new Lod { P = (V[])H.Clone() }; for (int t = 0; t < tri.Count; t++) if (!dead[t]) l.tri.Add(tri[t].Copy());
        for (int k = 0; k < 6; k++) { Fit(l); if (Turn(l) == 0) break; } Fit(l);
        double e = 0, w = 0; foreach (var t in l.tri) { var tr = Truth(t); float a = Area(t); for (int k = 0; k < tr.Length; k++) { var (x, y, z) = places[k]; float d = MathF.Abs(V.Dot(l.P[t.q[0]] * x + l.P[t.q[1]] * y + l.P[t.q[2]] * z - tr[k].p, tr[k].n)); e += d * d * a; w += a; l.Worst = MathF.Max(l.Worst, d); } } l.Rms = (float)Math.Sqrt(e / w); return l;
    }
    void Fit(Lod l)
    {
        var id = new Dictionary<int, int>(); var back = new List<int>(); foreach (var t in l.tri) foreach (int v in t.q) if (id.TryAdd(v, back.Count)) back.Add(v); int n = back.Count * 3; var M = new double[n, n]; var y = new double[n]; double all = 0;
        foreach (var t in l.tri)
        {
            var w = Truth(t); float ar = Area(t); all += ar * w.Length; for (int k = 0; k < w.Length; k++) { var (a, b, c) = places[k]; float[] f = { a, b, c }; V m = w[k].n; float[] g = { m.x, m.y, m.z }, p = { w[k].p.x, w[k].p.y, w[k].p.z }; for (int i = 0; i < 3; i++) for (int d = 0; d < 3; d++) for (int d2 = 0; d2 < 3; d2++) { double q = ar * f[i] * (g[d] * g[d2] + (d == d2 ? Slide : 0)); int row = id[t.q[i]] * 3 + d; y[row] += q * p[d2]; for (int j = 0; j < 3; j++) M[row, id[t.q[j]] * 3 + d2] += q * f[j]; } }
        }
        double hold = all / back.Count * 0.004; for (int i = 0; i < n; i++) { V h = H[back[i / 3]]; M[i, i] += hold; y[i] += hold * (i % 3 == 0 ? h.x : i % 3 == 1 ? h.y : h.z); }
        // Cholesky
        for (int j = 0; j < n; j++) { double s = M[j, j]; for (int k = 0; k < j; k++) s -= M[j, k] * M[j, k]; double d = Math.Sqrt(s); M[j, j] = d; int jj = j; Parallel.For(j + 1, n, i => { double q = M[i, jj]; for (int k = 0; k < jj; k++) q -= M[i, k] * M[jj, k]; M[i, jj] = q / d; }); }
        for (int i = 0; i < n; i++) { for (int k = 0; k < i; k++) y[i] -= M[i, k] * y[k]; y[i] /= M[i, i]; } for (int i = n - 1; i >= 0; i--) { for (int k = i + 1; k < n; k++) y[i] -= M[k, i] * y[k]; y[i] /= M[i, i]; }
        for (int i = 0; i < back.Count; i++) l.P[back[i]] = new V((float)y[i * 3], (float)y[i * 3 + 1], (float)y[i * 3 + 2]);
    }
    int Turn(Lod l)
    {
        var edge = new Dictionary<(int, int), int>(); for (int t = 0; t < l.tri.Count; t++) for (int i = 0; i < 3; i++) edge[(l.tri[t].q[i], l.tri[t].q[(i + 1) % 3])] = t; int done = 0; var used = new HashSet<int>();
        foreach (var kv in new List<KeyValuePair<(int, int), int>>(edge))
        {
            var (a, b) = kv.Key; if (a > b || !edge.TryGetValue((b, a), out int t2)) continue; int t1 = kv.Value; if (used.Contains(t1) || used.Contains(t2)) continue; Tri x = l.tri[t1], y = l.tri[t2]; if (x.strip != y.strip) continue; int xa = Array.IndexOf(x.q, a), xb = Array.IndexOf(x.q, b), ya = Array.IndexOf(y.q, a); if (x.f[xa] != y.f[ya]) continue; int xc = 3 - xa - xb, yd = 3 - ya - Array.IndexOf(y.q, b), c = x.q[xc], d = y.q[yd]; if (edge.ContainsKey((c, d)) || edge.ContainsKey((d, c))) continue;
            var n1 = new Tri { strip = x.strip, q = new[] { a, d, c }, f = new[] { x.f[xa], y.f[yd], x.f[xc] } }; var n2 = new Tri { strip = x.strip, q = new[] { d, b, c }, f = new[] { y.f[yd], x.f[xb], x.f[xc] } }; if (!Good(n1.f[0], n1.f[1], n1.f[2]) || !Good(n2.f[0], n2.f[1], n2.f[2])) continue;
            float Try(Tri t) => Miss(l.P, t.q, Truth(t), Area(t)); if (Try(n1) + Try(n2) < 0.97f * (Try(x) + Try(y))) { l.tri[t1] = n1; l.tri[t2] = n2; used.Add(t1); used.Add(t2); edge[(c, d)] = t1; done++; }
        }
        return done;
    }
    static (int, int, int) Key(Tri t, int i) => (t.q[i], t.strip, t.f[i].t > B - 0.5f ? 1 : 0);
    public static (float u, float v) Uv(int strip, (float s, float t) f) { float h = T / Strips; return ((Gut + f.s / K * (T - 2 * Gut)) / T, (strip * h + Gut + f.t / B * (h - 2 * Gut)) / T); }
    public void Frames(Lod l, Lod from)
    {
        if (from != null) l.N = from.N; else { l.N = new V[P.Length]; foreach (var t in l.tri) for (int i = 0; i < 3; i++) { V p = l.P[t.q[i]], a = (l.P[t.q[(i + 1) % 3]] - p).Norm, b = (l.P[t.q[(i + 2) % 3]] - p).Norm; l.N[t.q[i]] += V.Cross(a, b).Norm * MathF.Acos(Math.Clamp(V.Dot(a, b), -1, 1)); } for (int i = 0; i < l.N.Length; i++) l.N[i] = l.N[i].Norm; }
        foreach (var t in l.tri) { V e1 = l.P[t.q[1]] - l.P[t.q[0]], e2 = l.P[t.q[2]] - l.P[t.q[0]], tan = e1 * (t.f[2].t - t.f[0].t) - e2 * (t.f[1].t - t.f[0].t); for (int i = 0; i < 3; i++) { V n = l.N[t.q[i]], x = (tan - n * V.Dot(tan, n)).Norm; l.X.TryGetValue(Key(t, i), out V old); l.X[Key(t, i)] = old + x; } }
        foreach (var k in new List<(int, int, int)>(l.X.Keys)) l.X[k] = from != null && from.X.TryGetValue(k, out V same) ? same : l.X[k].Norm;
    }

    public static void Bary(Tri t, float s, float h, out float a, out float b, out float c) { float x1 = t.f[1].s - t.f[0].s, y1 = t.f[1].t - t.f[0].t, x2 = t.f[2].s - t.f[0].s, y2 = t.f[2].t - t.f[0].t, d = x1 * y2 - x2 * y1; s -= t.f[0].s; h -= t.f[0].t; b = (s * y2 - x2 * h) / d; c = (x1 * h - s * y1) / d; a = 1 - b - c; }
    // the detailed surface into the pictures of the light one
    public void Bake(Lod l, out byte[] alb, out byte[] nm)
    {
        int h = T / Strips; var A1 = new byte[T * T * 3]; var N1 = new byte[T * T * 3]; for (int i = 0; i < T * T; i++) { N1[i * 3] = N1[i * 3 + 1] = 128; N1[i * 3 + 2] = 255; A1[i * 3] = 105; A1[i * 3 + 1] = 101; A1[i * 3 + 2] = 97; } int holes = 0; var by = new List<Tri>[Strips]; for (int s = 0; s < Strips; s++) by[s] = l.tri.FindAll(t => t.strip == s);
        Parallel.For(0, Strips * h, row =>
        {
            int st = row / h, y = row % h, last = 0; var list = by[st];
            for (int x = 0; x < T; x++)
            {
                V sum = default, col = default;
                for (int k = 0; k < 4; k++)
                {
                    float s = Math.Clamp((x + 0.25f + 0.5f * (k & 1) - Gut) / (T - 2 * Gut), 0, 1) * K, t = Math.Clamp((y + 0.25f + 0.5f * (k >> 1) - Gut) / (h - 2 * Gut), 0, 1) * B, a = 0, b = 0, c = 0; int f = -1, near = 0; float bad = -1e9f;
                    for (int q = 0; q < list.Count; q++) { int g = (last + q) % list.Count; Bary(list[g], s, t, out a, out b, out c); float m = MathF.Min(a, MathF.Min(b, c)); if (m >= -1e-4f) { f = g; break; } if (m > bad) { bad = m; near = g; } }
                    if (f < 0) { f = near; if (bad < -0.01f) System.Threading.Interlocked.Increment(ref holes); } last = f; var tr = list[f]; Bary(tr, s, t, out a, out b, out c);
                    V n = l.N[tr.q[0]] * a + l.N[tr.q[1]] * b + l.N[tr.q[2]] * c, tx = l.X[Key(tr, 0)] * a + l.X[Key(tr, 1)] * b + l.X[Key(tr, 2)] * c, bt = V.Cross(n, tx), hi = Nor(st, s, t).Norm, r0 = V.Cross(bt, n), r1 = V.Cross(n, tx), r2 = V.Cross(tx, bt); float det = V.Dot(tx, r0); sum += (new V(V.Dot(hi, r0), V.Dot(hi, r1), V.Dot(hi, r2)) * (det < 0 ? -1 : 1)).Norm;
                    float ao = r.At(Gi(st, s), Gj(t), g => r.Ao[g], (p, q, w) => p + (q - p) * w); col += r.At(Gi(st, s), Gj(t), g => r.Col[g], (p, q, w) => p * (1 - w) + q * w) * (0.35f + 0.65f * ao);
                }
                sum.z = MathF.Max(sum.z, 0.2f); sum = sum.Norm; col = col * 0.25f; int e = ((T - 1 - row) * T + x) * 3; N1[e] = Program.B(sum.x * 0.5f + 0.5f); N1[e + 1] = Program.B(sum.y * 0.5f + 0.5f); N1[e + 2] = Program.B(sum.z * 0.5f + 0.5f); A1[e] = Program.B(Program.ToSrgb(col.x)); A1[e + 1] = Program.B(Program.ToSrgb(col.y)); A1[e + 2] = Program.B(Program.ToSrgb(col.z));
            }
        });
        if (holes > 0) Console.WriteLine($"  {holes} points of the picture found no triangle"); alb = A1; nm = N1;
    }

    // ---------------- files ----------------
    static List<(int v, int s, int e)> Points(Lod l, out List<int> tr, out List<(float u, float v)> uv) { var id = new Dictionary<(int, int, int), int>(); var vs = new List<(int, int, int)>(); tr = new List<int>(); uv = new List<(float, float)>(); foreach (var t in l.tri) for (int i = 0; i < 3; i++) { var k = Key(t, i); if (!id.TryGetValue(k, out int g)) { g = vs.Count; id[k] = g; vs.Add(k); uv.Add(Uv(t.strip, t.f[i])); } tr.Add(g); } return vs; }
    public static void Mesh(List<Lod> lods, string path)
    {
        using var o = new BinaryWriter(File.Create(path)); o.Write(lods.Count);
        foreach (var l in lods) { var vs = Points(l, out var tr, out var uv); o.Write(vs.Count); o.Write(tr.Count); for (int i = 0; i < vs.Count; i++) { V p = l.P[vs[i].v] * (Size * 0.0254f), n = l.N[vs[i].v], t = l.X[vs[i]]; foreach (float x in new[] { -p.x, p.y, p.z, -n.x, n.y, n.z, -t.x, t.y, t.z, uv[i].u, uv[i].v }) o.Write(x); } for (int i = 0; i < tr.Count; i += 3) { o.Write(tr[i]); o.Write(tr[i + 2]); o.Write(tr[i + 1]); } }
    }
    public static void Obj(Lod l, string dir, string n)
    {
        var sb = new StringBuilder("g " + n + "\n"); var id = new Dictionary<int, int>(); var vs = Points(l, out var tr, out var uv);
        foreach (var k in vs) if (!id.ContainsKey(k.v)) { id[k.v] = id.Count + 1; V p = l.P[k.v] * Size; sb.Append(FormattableString.Invariant($"v {p.x:F4} {p.y:F4} {p.z:F4}\n")); } foreach (var k in id) { V q = l.N[k.Key]; sb.Append(FormattableString.Invariant($"vn {q.x:F5} {q.y:F5} {q.z:F5}\n")); } foreach (var u in uv) sb.Append(FormattableString.Invariant($"vt {u.u:F6} {u.v:F6}\n"));
        sb.Append("s 1\n"); for (int i = 0; i < tr.Count; i += 3) { sb.Append('f'); for (int j = 0; j < 3; j++) { int a = tr[i + j], g = id[vs[a].v]; sb.Append($" {g}/{a + 1}/{g}"); } sb.Append('\n'); } File.WriteAllText(Path.Combine(dir, n + ".obj"), sb.ToString());
    }
    static void HighObj(RingRock r, string dir)
    {
        const int a = 1024, b = 96; var p = new StringBuilder("g " + Name + "_highpoly\n"); int si = RingRock.NT / a; for (int i = 0; i < a; i++) for (int j = 0; j < b; j++) { V q = r.At(i * si, j * (RingRock.NP / (float)b), k => r.P[k], (x, y, w) => x * (1 - w) + y * w) * Size; p.Append(FormattableString.Invariant($"v {q.x:F3} {q.y:F3} {q.z:F3}\n")); }
        // the same picture as the light one: three strips, the seam along the back
        for (int s = 0; s < Strips; s++) for (int i = 0; i <= a; i++) for (int j = 0; j <= b; j++) { float f = Math.Clamp((i - s * a / 3f) / (a / 3f), 0, 1); var u = Uv(s, (f * K, j * B / (float)b)); p.Append(FormattableString.Invariant($"vt {u.u:F6} {u.v:F6}\n")); }
        p.Append("s 1\n"); for (int i = 0; i < a; i++) { int s = Math.Min(2, (int)((i + 0.5f) / (a / 3f))); for (int j = 0; j < b; j++) { p.Append('f'); foreach (var (x, y) in new[] { (i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1) }) p.Append($" {x % a * b + (y - b / 4 + b) % b + 1}/{(s * (a + 1) + x) * (b + 1) + y + 1}"); p.Append('\n'); } }
        File.WriteAllText(Path.Combine(dir, Name + "_highpoly.obj"), p.ToString());
    }

    static void Main(string[] arg)
    {
        var w = System.Diagnostics.Stopwatch.StartNew(); string dir = arg[1]; Directory.CreateDirectory(dir); var r = new RingRock(arg[0], arg[2]); Console.WriteLine($"rock {w.Elapsed.TotalSeconds:F1} s"); var m = new RingLow(r); var lods = new List<Lod>(); int[] want = arg.Length > 3 ? Array.ConvertAll(arg[3..], int.Parse) : new[] { 720, 300, 150 };
        foreach (int n in want) { m.Down(n); var l = m.Level(); m.Frames(l, lods.Count == 0 ? null : lods[0]); lods.Add(l); Console.WriteLine($"{l.tri.Count} triangles, {Points(l, out _, out _).Count} points in the picture; off the surface {l.Rms * Size * 0.0254f:F2} m, worst {l.Worst * Size * 0.0254f:F2} m; {w.Elapsed.TotalSeconds:F1} s"); }
        m.Bake(lods[0], out var alb, out var nm); Program.Png(Path.Combine(dir, Name + "_albedo.png"), T, T, alb); Program.Png(Path.Combine(dir, Name + "_normal.png"), T, T, nm); Mesh(lods, Path.Combine(dir, Name + ".mesh")); for (int i = 0; i < lods.Count; i++) Obj(lods[i], dir, Name + (i == 0 ? "" : "_LOD" + i)); HighObj(r, dir); Console.WriteLine($"baked {w.Elapsed.TotalSeconds:F1} s");
        string pv = Path.Combine(dir, "preview"); Directory.CreateDirectory(pv); View.Rock(r, pv);
        for (int i = 0; i < lods.Count; i++)
        {
            var l = lods[i]; var tr = new int[l.tri.Count * 3]; for (int t = 0; t < l.tri.Count; t++) l.tri[t].q.CopyTo(tr, t * 3); float Lin(byte v) { float g = v / 255f; return g <= 0.04045f ? g / 12.92f : MathF.Pow((g + 0.055f) / 1.055f, 2.4f); }
            foreach (var (n, rt, u0) in View.Sides) foreach (bool bare in new[] { false, true })
            {
                if (bare && n != "front") continue; V up = (u0 - rt * V.Dot(u0, rt)).Norm, light = (rt * r.Light.x + up * r.Light.y + V.Cross(rt, up) * r.Light.z).Norm;
                Program.Png(Path.Combine(pv, $"low{i}_{n}{(bare ? "_bare" : "")}.png"), 1080, 1024, View.Draw(1080, 1024, RingRock.Unit, rt, up, light, l.P, tr, (t, a, b, c) =>
                {
                    var x = l.tri[t]; if (bare) { V fn = V.Cross(l.P[x.q[1]] - l.P[x.q[0]], l.P[x.q[2]] - l.P[x.q[0]]).Norm; bool line = MathF.Min(a, MathF.Min(b, c)) < 0.02f; return (fn, line ? new V(0.02f, 0.05f, 0.1f) : new V(0.4f, 0.4f, 0.4f)); }
                    var u = Uv(x.strip, (x.f[0].s * a + x.f[1].s * b + x.f[2].s * c, x.f[0].t * a + x.f[1].t * b + x.f[2].t * c)); int e = ((T - 1 - Math.Clamp((int)(u.v * T), 0, T - 1)) * T + Math.Clamp((int)(u.u * T), 0, T - 1)) * 3; V nn = l.N[x.q[0]] * a + l.N[x.q[1]] * b + l.N[x.q[2]] * c, tx = l.X[Key(x, 0)] * a + l.X[Key(x, 1)] * b + l.X[Key(x, 2)] * c, bt = V.Cross(nn, tx);
                    return ((tx * (nm[e] / 127.5f - 1) + bt * (nm[e + 1] / 127.5f - 1) + nn * (nm[e + 2] / 127.5f - 1)).Norm, new V(Lin(alb[e]), Lin(alb[e + 1]), Lin(alb[e + 2])));
                }));
            }
        }
        Console.WriteLine($"done {w.Elapsed.TotalSeconds:F1} s");
    }
}
