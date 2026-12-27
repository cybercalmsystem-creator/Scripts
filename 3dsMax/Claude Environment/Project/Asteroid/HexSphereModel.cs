// The hexagon sphere for 3ds Max and Unity: a Goldberg polyhedron of 92 metal cells (80 hexagons, 12 pentagons) with glowing seams.
// Makes the detailed surface (frame, groove and raised panel of every cell), the light mesh (one flat polygon a cell, 356 triangles)
// and bakes the first onto the second. All cells are turned copies of three shapes, so three shapes (and a second, differently worn
// copy of the commonest) share one picture: about 1000 pixels a cell in 2048 x 2048.
// Usage: HexSphereModel <out folder>
// Writes hex_sphere.ms (light mesh with UV and cell numbers, for ImportHexSphere.ms), hex_sphere_highpoly.obj and
// hex_sphere_albedo.png, _normal.png (OpenGL, Y+), _emission.png, _mask.png (R metal, G shade, B way to the seam, A smoothness) and _roughness.png (for 3ds Max).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;

struct V
{
    public double x, y, z; public V(double a, double b, double c) { x = a; y = b; z = c; }
    public static V operator +(V a, V b) => new V(a.x + b.x, a.y + b.y, a.z + b.z); public static V operator -(V a, V b) => new V(a.x - b.x, a.y - b.y, a.z - b.z);
    public static V operator *(V a, double k) => new V(a.x * k, a.y * k, a.z * k); public double Dot(V b) => x * b.x + y * b.y + z * b.z;
    public V Cross(V b) => new V(y * b.z - z * b.y, z * b.x - x * b.z, x * b.y - y * b.x); public double Len => Math.Sqrt(Dot(this)); public V Norm => this * (1 / Len);
}

class Shape      // one of the kinds of cells, flat: the cell seen from the middle of the sphere, corners counter-clockwise, corner 0 on the x axis
{
    public (double x, double y)[] c; public double a, r;      // a: way from the middle to the nearest side, r: to the farthest corner
    double[] nx, ny, nd;
    public Shape((double x, double y)[] p)
    {
        c = p; int n = p.Length; nx = new double[n]; ny = new double[n]; nd = new double[n]; a = 9;
        for (int i = 0; i < n; i++) { var q = p[(i + 1) % n]; double ex = q.x - p[i].x, ey = q.y - p[i].y, l = Math.Sqrt(ex * ex + ey * ey); nx[i] = -ey / l; ny[i] = ex / l; nd[i] = nx[i] * p[i].x + ny[i] * p[i].y; a = Math.Min(a, -nd[i]); r = Math.Max(r, Math.Sqrt(p[i].x * p[i].x + p[i].y * p[i].y)); }
    }
    // way to the seam in units of a, 0 in the seam .. 1 in the middle, with round corners
    public double Way(double x, double y, double round = 0.05)
    {
        double lo = 9; Span<double> d = stackalloc double[nx.Length]; for (int i = 0; i < d.Length; i++) { d[i] = (nx[i] * x + ny[i] * y - nd[i]) / a; lo = Math.Min(lo, d[i]); }
        double s = 0; for (int i = 0; i < d.Length; i++) s += Math.Exp(-(d[i] - lo) / round); return lo - round * Math.Log(s);
    }
    static double Step(double a, double b, double x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    // height over the sphere, in units of a
    public double High(double x, double y)
    {
        double w = Way(x, y), h = -0.10 + 0.10 * Step(0.028, 0.062, w);                    // seam, frame
        h -= 0.15 * Step(0.150, 0.225, w);                                                  // down into the groove
        h += 0.17 * Step(0.262, 0.292, w) + 0.022 * Step(0.300, 0.345, w);                  // panel with a bevelled edge
        if (w > 0.345) { double m = Way(x, y, 0.004); h += 0.030 * Math.Clamp((m - 0.37) / 0.63, 0, 1); }      // it rises to the middle in flat facets
        return h;
    }
    public static readonly double[] Levels = { -0.02, 0.012, 0.028, 0.036, 0.045, 0.054, 0.062, 0.105, 0.150, 0.165, 0.187, 0.210, 0.225, 0.262, 0.269, 0.277, 0.285, 0.292, 0.300, 0.315, 0.330, 0.345, 0.375, 0.60 };
}

class Cell { public V c, u, v; public int kind, first, tile; public List<int> corner = new List<int>(); }

static class HexSphereModel
{
    const int T = 2048, Gut = 10; const double Size = 1000;      // scene units: the radius of the corners
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static List<Cell> cells = new List<Cell>(); static List<V> corners = new List<V>(); static Shape[] kinds = new Shape[3];

    static void Build()
    {
        double f = (1 + Math.Sqrt(5)) / 2; var ico = new List<V>(); foreach (int s in new[] { 1, -1 }) foreach (int t in new[] { 1, -1 }) { ico.Add(new V(0, s, t * f).Norm); ico.Add(new V(s, t * f, 0).Norm); ico.Add(new V(t * f, 0, s).Norm); }
        var c = new List<V>(); var tri = new List<int[]>(); int Id(V p) { p = p.Norm; for (int i = 0; i < c.Count; i++) if ((c[i] - p).Len < 1e-6) return i; c.Add(p); return c.Count - 1; }
        double edge = 9; for (int i = 1; i < 12; i++) edge = Math.Min(edge, (ico[0] - ico[i]).Len); bool Near(int i, int j) => Math.Abs((ico[i] - ico[j]).Len - edge) < 1e-6; foreach (var p in ico) Id(p);
        for (int i = 0; i < 12; i++) for (int j = i + 1; j < 12; j++) for (int k = j + 1; k < 12; k++) if (Near(i, j) && Near(j, k) && Near(i, k))
        {
            V a = ico[i], b = ico[j], d = ico[k]; if ((b - a).Cross(d - a).Dot(a) < 0) (b, d) = (d, b); int At(int x, int y) => Id(a * (3 - x - y) + b * x + d * y);
            for (int x = 0; x < 3; x++) for (int y = 0; y < 3 - x; y++) { tri.Add(new[] { At(x, y), At(x + 1, y), At(x, y + 1) }); if (x + y < 2) tri.Add(new[] { At(x + 1, y), At(x + 1, y + 1), At(x, y + 1) }); }
        }
        var ring = new List<int>[c.Count]; for (int i = 0; i < c.Count; i++) ring[i] = new List<int>(); for (int t = 0; t < tri.Count; t++) foreach (int i in tri[t]) ring[i].Add(t);
        var q = new V[tri.Count];
        for (int pass = 0; pass < 60; pass++) { for (int t = 0; t < q.Length; t++) q[t] = (c[tri[t][0]] + c[tri[t][1]] + c[tri[t][2]]).Norm; for (int i = 0; i < c.Count; i++) { V s = default; foreach (int t in ring[i]) s += q[t]; c[i] = s.Norm; } }      // cells of even size
        for (int t = 0; t < q.Length; t++) q[t] = (c[tri[t][0]] + c[tri[t][1]] + c[tri[t][2]]).Norm; corners.AddRange(q);
        int used = 0;
        for (int i = 0; i < c.Count; i++)
        {
            var e = new Cell { c = c[i] }; V x = (Math.Abs(e.c.z) < 0.9 ? new V(0, 0, 1) : new V(1, 0, 0)).Cross(e.c).Norm, y = e.c.Cross(x);
            ring[i].Sort((m, n) => Math.Atan2(q[m].Dot(y), q[m].Dot(x)).CompareTo(Math.Atan2(q[n].Dot(y), q[n].Dot(x)))); int n5 = ring[i].Count;
            bool face = true; if (n5 == 6) for (int k = 0; k < 12; k++) if ((c[i] - ico[k]).Len < 0.55) face = false; e.kind = n5 == 5 ? 0 : face ? 2 : 1;      // pentagon, beside one, in the middle of three
            (double, double)[] Flat(int s, out V u, out V v) { V o = q[ring[i][s]]; u = (o - e.c * o.Dot(e.c)).Norm; v = e.c.Cross(u); var r = new (double, double)[n5]; for (int k = 0; k < n5; k++) { V w = q[ring[i][(s + k) % n5]]; double z = w.Dot(e.c); r[k] = (w.Dot(u) / z, w.Dot(v) / z); } return r; }
            int best = 0; if (kinds[e.kind] == null) kinds[e.kind] = new Shape(Flat(0, out e.u, out e.v));
            else { double least = 9; for (int s = 0; s < n5; s++) { var r = Flat(s, out _, out _); double m = 0; for (int k = 0; k < n5; k++) m = Math.Max(m, Math.Abs(r[k].Item1 - kinds[e.kind].c[k].x) + Math.Abs(r[k].Item2 - kinds[e.kind].c[k].y)); if (m < least) { least = m; best = s; } } Flat(best, out e.u, out e.v); if (least > 1e-3) throw new Exception($"cell {i} of kind {e.kind} is off by {least}"); }
            for (int k = 0; k < n5; k++) e.corner.Add(ring[i][(best + k) % n5]); e.tile = e.kind == 0 ? 0 : e.kind == 2 ? 2 : used++ % 2 == 0 ? 1 : 3; cells.Add(e);
        }
        int[] num = new int[3]; foreach (var e in cells) num[e.kind]++; Console.WriteLine($"cells {cells.Count}: {num[0]} pentagons, {num[1]} + {num[2]} hexagons, corners {corners.Count}");
        for (int k = 0; k < 3; k++) Console.WriteLine($"  kind {k}: to the side {kinds[k].a:F4}, to the corner {kinds[k].r:F4}");
    }

    static Shape Of(int tile) => kinds[tile == 0 ? 0 : tile == 2 ? 2 : 1];
    static double Scale(int tile) => (T / 2 - 2 * Gut) / (2 * Of(tile).r);                                       // pixels in one unit of the flat cell
    static (double u, double v) Uv(int tile, double x, double y) { double s = Scale(tile); return (((tile % 2) * T / 2 + T / 4 + x * s) / T, ((tile / 2) * T / 2 + T / 4 + y * s) / T); }      // v goes up
    static V Place(Cell e, double x, double y, double h) => (e.c + e.u * x + e.v * y).Norm * (1 + h);

    static void Low(string dir)
    {
        var s = new StringBuilder("-- made by HexSphereModel.cs: the light mesh, map 1 = picture, map 2 = number of the cell (u) and its kind (v)\n"); var v = new StringBuilder(); var n = new StringBuilder(); var t1 = new StringBuilder(); var t2 = new StringBuilder(); var f = new StringBuilder(); int nv = 0, nf = 0;
        string P(double a, double b, double c) => string.Format(Inv, "[{0:0.######},{1:0.######},{2:0.######}]", a, b, c);
        for (int i = 0; i < cells.Count; i++)
        {
            var e = cells[i]; int m = e.corner.Count, z = nv;
            for (int k = 0; k < m; k++) { V p = corners[e.corner[k]]; var fl = Of(e.tile).c[k]; var (a, b) = Uv(e.tile, fl.x, fl.y); string sep = nv++ == 0 ? "" : ","; v.Append(sep + P(p.x * Size * Grown, p.y * Size * Grown, p.z * Size * Grown)); n.Append(sep + P(p.x, p.y, p.z)); t1.Append(sep + P(a, b, 0)); t2.Append(sep + P((i + 0.5) / cells.Count, (e.kind + 0.5) / 3, 0)); }
            var tr = m == 6 ? new[] { 0, 1, 2, 0, 2, 3, 0, 3, 5, 3, 4, 5 } : new[] { 0, 1, 2, 0, 2, 4, 2, 3, 4 };
            for (int k = 0; k < tr.Length; k += 3) f.Append((nf++ == 0 ? "" : ",") + $"[{z + tr[k] + 1},{z + tr[k + 1] + 1},{z + tr[k + 2] + 1}]");
        }
        s.Append("global hexV = #(" + v + ")\nglobal hexN = #(" + n + ")\nglobal hexT = #(" + t1 + ")\nglobal hexC = #(" + t2 + ")\nglobal hexF = #(" + f + ")\n");
        File.WriteAllText(Path.Combine(dir, "hex_sphere.ms"), s.ToString()); Console.WriteLine($"light mesh: {nf} triangles, {nv} points");
    }

    const double Grown = 2;      // the light mesh was made twice as large later, the detailed one keeps its size

    static void High(string dir)
    {
        const int Side = 9; int nv = 0, nq = 0; using var w = new StreamWriter(Path.Combine(dir, "hex_sphere_highpoly.obj")); w.WriteLine("o hex_sphere_highpoly"); var faces = new StringBuilder();
        var flat = new List<(double x, double y, double h)>[3];
        for (int k = 0; k < 3; k++)
        {
            var sh = kinds[k]; var l = flat[k] = new List<(double, double, double)>(); int m = sh.c.Length;
            var dirs = new List<(double x, double y)>(); for (int i = 0; i < m; i++) for (int j = 0; j < Side; j++) { double t = (double)j / Side; t = t - Math.Sin(2 * Math.PI * t) / (2 * Math.PI) * 0.75; var a = sh.c[i]; var b = sh.c[(i + 1) % m]; dirs.Add((a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t)); }
            foreach (var d in dirs) l.Add((d.x, d.y, -0.10 * sh.a));                       // the seam itself, common with the neighbours
            foreach (double lev in Shape.Levels) foreach (var d in dirs) { if (lev < 0) { l.Add((d.x * 0.994, d.y * 0.994, sh.High(d.x * 0.994, d.y * 0.994) * sh.a)); continue; } double lo = 0, hi = 0.994; for (int i = 0; i < 40; i++) { double q = (lo + hi) / 2; if (sh.Way(d.x * q, d.y * q) > lev) lo = q; else hi = q; } l.Add((d.x * lo, d.y * lo, sh.High(d.x * lo, d.y * lo) * sh.a)); }
            l.Add((0, 0, sh.High(0, 0) * sh.a));
        }
        foreach (var e in cells)
        {
            var l = flat[e.kind]; int m = kinds[e.kind].c.Length * Side, rows = l.Count / m, z = nv + 1; foreach (var (x, y, h) in l) { V p = Place(e, x, y, h) * Size; w.WriteLine(string.Format(Inv, "v {0:0.####} {1:0.####} {2:0.####}", p.x, p.y, p.z)); nv++; }
            for (int r = 0; r + 1 < rows; r++) for (int i = 0; i < m; i++) { int j = (i + 1) % m; faces.Append($"f {z + r * m + i} {z + r * m + j} {z + (r + 1) * m + j} {z + (r + 1) * m + i}\n"); nq++; }
            for (int i = 0; i < m; i++) { faces.Append($"f {z + (rows - 1) * m + i} {z + (rows - 1) * m + (i + 1) % m} {z + l.Count - 1}\n"); nq++; }
        }
        w.WriteLine("s 1"); w.Write(faces); Console.WriteLine($"detailed mesh: {nq} polygons, {nv} points");
    }

    // ---- baking: every pixel of the light mesh looks along its own normal at the detailed surface. The normals of the light mesh point away
    // from the middle of the sphere, so the ray meets the detailed surface exactly where the cell, seen from the middle, has the same place.
    static double Hash(int x, int y, int s) { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffffff) / 16777215.0; }
    static double Noise(double x, double y, int s) { int i = (int)Math.Floor(x), j = (int)Math.Floor(y); double u = x - i, v = y - j; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); return (Hash(i, j, s) * (1 - u) + Hash(i + 1, j, s) * u) * (1 - v) + (Hash(i, j + 1, s) * (1 - u) + Hash(i + 1, j + 1, s) * u) * v; }
    static double Fbm(double x, double y, int s) => 0.5 * Noise(x, y, s) + 0.3 * Noise(x * 2.1, y * 2.1, s + 1) + 0.2 * Noise(x * 4.3, y * 4.3, s + 2);
    static double S(double a, double b, double x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    static void Bake(string dir)
    {
        const int SS = 2; var alb = new byte[T * T * 3]; var nor = new byte[T * T * 3]; var emi = new byte[T * T * 3]; var mask = new byte[T * T * 4]; var dull = new byte[T * T * 3];
        for (int tile = 0; tile < 4; tile++)
        {
            var sh = Of(tile); var e = cells.Find(q => q.tile == tile); double sc = Scale(tile), a = sh.a; const int G = 1024; double ext = sh.r * 1.06; var grid = new float[G * G];
            Parallel.For(0, G, j => { for (int i = 0; i < G; i++) grid[j * G + i] = (float)(sh.High((i + 0.5) / G * 2 * ext - ext, (j + 0.5) / G * 2 * ext - ext) * a); });
            double Grid(double x, double y) { int i = Math.Clamp((int)((x + ext) / (2 * ext) * G), 0, G - 1), j = Math.Clamp((int)((y + ext) / (2 * ext) * G), 0, G - 1); return grid[j * G + i]; }
            var low = new V[sh.c.Length]; for (int k = 0; k < low.Length; k++) low[k] = corners[e.corner[k]]; var tr = low.Length == 6 ? new[] { 0, 1, 2, 0, 2, 3, 0, 3, 5, 3, 4, 5 } : new[] { 0, 1, 2, 0, 2, 4, 2, 3, 4 };
            var tan = new V[low.Length]; for (int k = 0; k < low.Length; k++) tan[k] = (e.u - low[k] * e.u.Dot(low[k])).Norm;      // as Unity makes them: along u, square to the normal
            int ox = tile % 2 * T / 2, oy = tile / 2 * T / 2;
            Parallel.For(0, T / 2, py =>
            {
                for (int px = 0; px < T / 2; px++)
                {
                    V nsum = default; double cr = 0, cg = 0, cb = 0, em = 0, me = 0, sm = 0, way = 0, ao = 0;
                    for (int s = 0; s < SS * SS; s++)
                    {
                        double x = (px + (s % SS + 0.5) / SS - T / 4) / sc, y = (py + (s / SS + 0.5) / SS - T / 4) / sc;
                        // the light mesh: which triangle, where on it (outside of the cell its nearest one goes on)
                        double b0 = 0, b1 = 0, b2 = 0, worst = -1e9; int t0 = 0; for (int t = 0; t < tr.Length; t += 3) { var A = sh.c[tr[t]]; var B = sh.c[tr[t + 1]]; var C = sh.c[tr[t + 2]]; double den = (B.x - A.x) * (C.y - A.y) - (B.y - A.y) * (C.x - A.x), p = ((x - A.x) * (C.y - A.y) - (y - A.y) * (C.x - A.x)) / den, r = ((B.x - A.x) * (y - A.y) - (B.y - A.y) * (x - A.x)) / den, o = 1 - p - r, m = Math.Min(p, Math.Min(r, o)); if (m > worst) { worst = m; t0 = t; b0 = o; b1 = p; b2 = r; } }
                        V P = low[tr[t0]] * b0 + low[tr[t0 + 1]] * b1 + low[tr[t0 + 2]] * b2, N = P.Norm, Tn = tan[tr[t0]] * b0 + tan[tr[t0 + 1]] * b1 + tan[tr[t0 + 2]] * b2;
                        double z = N.Dot(e.c), gx = N.Dot(e.u) / z, gy = N.Dot(e.v) / z;                      // where that ray meets the detailed surface
                        const double E = 2e-4; V nh = (Place(e, gx + E, gy, sh.High(gx + E, gy) * a) - Place(e, gx - E, gy, sh.High(gx - E, gy) * a)).Cross(Place(e, gx, gy + E, sh.High(gx, gy + E) * a) - Place(e, gx, gy - E, sh.High(gx, gy - E) * a)).Norm;
                        double w = sh.Way(gx, gy), qx = gx / a, qy = gy / a; bool seam = w < 0.045, frame = w >= 0.045 && w < 0.19, panel = w > 0.277;
                        // the frame is cast, slightly rough; the panel is polished with fine marks
                        double rough = Fbm(qx * 60 + 9 * tile, qy * 60, 11 + tile), wear = Fbm(qx * 3.1 + 17 * tile, qy * 3.1, 31 + tile), fine = Noise(qx * 190, qy * 9, 51 + tile) * 0.5 + Noise(qx * 11, qy * 170, 57 + tile) * 0.5;
                        if (frame) { double d = 0.012; nh = (nh + e.u * ((Fbm(qx * 60 + 9 * tile + 0.7, qy * 60, 11 + tile) - rough) * d) + e.v * ((Fbm(qx * 60 + 9 * tile, qy * 60 + 0.7, 11 + tile) - rough) * d)).Norm; }
                        // chrome: past its bevel a panel is a piece of one great ball, so the reflections run on from cell to cell
                        if (panel) { double round = S(0.340, 0.385, w); nh = (nh * (1 - round) + N * round).Norm; }
                        V bi = N.Cross(Tn); double det = Tn.Dot(bi.Cross(N)); nsum += new V(nh.Dot(bi.Cross(N)) / det, nh.Dot(N.Cross(Tn)) / det, nh.Dot(Tn.Cross(bi)) / det).Norm;
                        double sky = 0, h0 = sh.High(gx, gy) * a; const int D = 14; double turn = Hash(px, py, s) * 2 * Math.PI / D; for (int k = 0; k < D; k++) { double ca = Math.Cos(k * 2 * Math.PI / D + turn), sa = Math.Sin(k * 2 * Math.PI / D + turn), top = 0; for (int g = 1; g <= 9; g++) { double rr = a * 0.012 * g * (1 + 0.35 * g); top = Math.Max(top, (Grid(gx + ca * rr, gy + sa * rr) - h0) / rr); } sky += 1 - top / Math.Sqrt(1 + top * top); } sky /= D;
                        double edge = S(0.285, 0.296, w) * (1 - S(0.330, 0.352, w)), rimF = S(0.050, 0.060, w) * (1 - S(0.066, 0.085, w)), g0 = panel ? 0.86 + 0.03 * (wear - 0.5) + 0.06 * edge : frame ? 0.70 + 0.03 * (rough - 0.5) + 0.12 * rimF : seam ? 0.16 : 0.075;
                        double shade = 0.35 + 0.65 * sky; cr += g0 * shade; cg += g0 * shade * 1.005; cb += g0 * shade * 1.02; ao += sky; me += panel || frame ? 1 : 0.6; way += Math.Clamp(w, 0, 1);
                        sm += panel ? 0.96 - 0.03 * Math.Max(0, wear - 0.45) : frame ? 0.88 - 0.05 * (rough - 0.5) : 0.30; em += Math.Exp(-Math.Pow(Math.Max(0, w + 0.004) / 0.034, 2)) + 0.13 * Math.Exp(-Math.Max(0, w) / 0.055);
                    }
                    double kk = 1.0 / (SS * SS); int at = (T - 1 - (oy + py)) * T + ox + px; byte B8(double q) => (byte)Math.Clamp(q * 255 + 0.5, 0, 255); double Srgb(double q) => q <= 0.0031308 ? q * 12.92 : 1.055 * Math.Pow(q, 1 / 2.4) - 0.055;
                    alb[at * 3] = B8(Srgb(cr * kk)); alb[at * 3 + 1] = B8(Srgb(cg * kk)); alb[at * 3 + 2] = B8(Srgb(cb * kk)); V n = nsum.Norm; nor[at * 3] = B8(n.x * 0.5 + 0.5); nor[at * 3 + 1] = B8(n.y * 0.5 + 0.5); nor[at * 3 + 2] = B8(n.z * 0.5 + 0.5);
                    em *= kk; emi[at * 3] = B8(Srgb(Math.Min(1, em * 1.15))); emi[at * 3 + 1] = B8(Srgb(Math.Min(1, 0.16 * em + 0.30 * em * em))); emi[at * 3 + 2] = B8(Srgb(Math.Min(1, 0.012 * em + 0.03 * em * em)));
                    mask[at * 4] = B8(me * kk); mask[at * 4 + 1] = B8(ao * kk); mask[at * 4 + 2] = B8(way * kk); mask[at * 4 + 3] = B8(sm * kk); dull[at * 3] = dull[at * 3 + 1] = dull[at * 3 + 2] = B8(1 - sm * kk);
                }
            });
        }
        Png(Path.Combine(dir, "hex_sphere_albedo.png"), alb, 3); Png(Path.Combine(dir, "hex_sphere_normal.png"), nor, 3); Png(Path.Combine(dir, "hex_sphere_emission.png"), emi, 3); Png(Path.Combine(dir, "hex_sphere_mask.png"), mask, 4); Png(Path.Combine(dir, "hex_sphere_roughness.png"), dull, 3);
    }

    static void Png(string path, byte[] d, int ch)
    {
        using var f = File.Create(path); f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); uint[] tab = new uint[256]; for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; tab[i] = c; }
        void Be(byte[] b, int o, uint x) { b[o] = (byte)(x >> 24); b[o + 1] = (byte)(x >> 16); b[o + 2] = (byte)(x >> 8); b[o + 3] = (byte)x; }
        void Chunk(string n, byte[] b) { var o = new byte[b.Length + 12]; Be(o, 0, (uint)b.Length); Encoding.ASCII.GetBytes(n).CopyTo(o, 4); b.CopyTo(o, 8); uint c = 0xFFFFFFFF; for (int i = 4; i < b.Length + 8; i++) c = tab[(c ^ o[i]) & 255] ^ (c >> 8); Be(o, b.Length + 8, c ^ 0xFFFFFFFF); f.Write(o); }
        var h = new byte[13]; Be(h, 0, T); Be(h, 4, T); h[8] = 8; h[9] = (byte)(ch == 4 ? 6 : 2); Chunk("IHDR", h); var ms = new MemoryStream(); using (var z = new ZLibStream(ms, CompressionLevel.Optimal)) { var row = new byte[T * ch + 1]; for (int y = 0; y < T; y++) { row[0] = 1; for (int i = 0; i < T * ch; i++) row[i + 1] = (byte)(d[y * T * ch + i] - (i >= ch ? d[y * T * ch + i - ch] : 0)); z.Write(row); } }
        Chunk("IDAT", ms.ToArray()); Chunk("IEND", new byte[0]);
    }

    static void Main(string[] a) { var w = System.Diagnostics.Stopwatch.StartNew(); Directory.CreateDirectory(a[0]); Build(); Low(a[0]); High(a[0]); Bake(a[0]); Console.WriteLine($"done in {w.Elapsed.TotalSeconds:F1} s"); }
}
